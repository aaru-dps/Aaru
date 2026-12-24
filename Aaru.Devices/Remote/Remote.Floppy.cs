// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Remote.Floppy.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru Remote.
//
// --[ Description ] ----------------------------------------------------------
//
//     Floppy board commands of the Aaru Remote protocol.
//
// --[ License ] --------------------------------------------------------------
//
//     This library is free software; you can redistribute it and/or modify
//     it under the terms of the GNU Lesser General Public License as
//     published by the Free Software Foundation; either version 2.1 of the
//     License, or (at your option) any later version.
//
//     This library is distributed in the hope that it will be useful, but
//     WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU
//     Lesser General Public License for more details.
//
//     You should have received a copy of the GNU Lesser General Public
//     License along with this library; if not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using Aaru.Checksums;
using Aaru.CommonTypes.Enums;
using Aaru.Devices.Greaseweazle;
using Aaru.Logging;
using Marshal = Aaru.Helpers.Marshal;

namespace Aaru.Devices.Remote;

public partial class Remote
{
    /// <summary>How much longer than the server waits for the board a floppy command is waited for, in ms</summary>
    const int FLOPPY_MARGIN = 5000;
    /// <summary>Server's default wait for a board's answer, in milliseconds</summary>
    const int FLOPPY_ANSWER_TIMEOUT = 2000;
    /// <summary>Server's default wait for a seek, a motor or a resynchronisation, in milliseconds</summary>
    const int FLOPPY_LONG_TIMEOUT = 10000;
    /// <summary>Longest wait for a list, for each board it asks, in milliseconds</summary>
    const int FLOPPY_LIST_TIMEOUT = 10000;
    /// <summary>Longest wait for a board to open: the server retries for 2 seconds, then asks it, in ms</summary>
    const int FLOPPY_OPEN_TIMEOUT = 20000;
    /// <summary>Longest wait for a boot ROM to be identified, in milliseconds</summary>
    const int FLOPPY_IDENTIFY_TIMEOUT = 15000;
    /// <summary>Longest wait between the packets of a flux read, in milliseconds</summary>
    const int FLOPPY_READ_TIMEOUT = 30000;
    /// <summary>Longest wait for a firmware upload, the board coming back included, in milliseconds</summary>
    const int FLOPPY_UPLOAD_TIMEOUT = 40000;
    /// <summary>Largest floppy answer taken: a whole capture with its index times</summary>
    const uint FLOPPY_MAX_PACKET = 64 * 1024 * 1024;

    /// <summary>Whether the server speaks the protocol that brings floppy boards</summary>
    public bool SupportsFloppyBoards => ServerProtocolVersion >= Consts.FLOPPY_PROTOCOL;

    /// <summary>Lists the floppy boards attached to the remote</summary>
    /// <param name="query">
    ///     <c>true</c> to have the server open and ask each board what it is; <c>false</c> for what their USB
    ///     descriptors tell, which touches no board
    /// </param>
    /// <param name="boards">The boards, empty on error</param>
    /// <returns>
    ///     Error number: <see cref="ErrorNumber.NotImplemented" /> if the server does not speak the protocol of floppy
    ///     boards
    /// </returns>
    public ErrorNumber ListFloppyBoards(bool query, out RemoteFloppyBoardEntry[] boards)
    {
        boards = [];

        int timeout = FLOPPY_LIST_TIMEOUT;

        // Asking each board takes a while: the boards are counted first, which touches none
        if(query)
        {
            ErrorNumber counted = ListFloppyBoards(false, out RemoteFloppyBoardEntry[] found);

            if(counted != ErrorNumber.NoError) return counted;

            timeout = FLOPPY_LIST_TIMEOUT * Math.Max(1, found.Length);
        }

        AaruPacketCmdListFloppyBoards cmdPkt = new()
        {
            hdr = FloppyHeader(AaruPacketType.CommandListFloppyBoards,
                               Marshal.SizeOf<AaruPacketCmdListFloppyBoards>()),
            query = query ? (byte)1 : (byte)0
        };

        ErrorNumber errno = FloppyExchange(Marshal.StructureToByteArrayLittleEndian(cmdPkt), timeout,
                                           AaruPacketType.ResponseListFloppyBoards,
                                           Marshal.SizeOf<AaruPacketResListFloppyBoards>(), out byte[] answer);

        if(errno != ErrorNumber.NoError) return errno;

        AaruPacketResListFloppyBoards res =
            Marshal.ByteArrayToStructureLittleEndian<AaruPacketResListFloppyBoards>(answer);

        List<RemoteFloppyBoardEntry> list   = new(res.boards);
        int                          offset = Marshal.SizeOf<AaruPacketResListFloppyBoards>();

        for(int i = 0; i < res.boards; i++)
        {
            errno = RemoteFloppyBoardEntry.Parse(answer.AsSpan(offset), out RemoteFloppyBoardEntry entry,
                                                 out int length);

            if(errno != ErrorNumber.NoError) return InvalidAnswer(nameof(AaruPacketType.ResponseListFloppyBoards));

            list.Add(entry);
            offset += length;
        }

        if(offset != answer.Length) return InvalidAnswer(nameof(AaruPacketType.ResponseListFloppyBoards));

        boards = list.ToArray();

        return ErrorNumber.NoError;
    }

    /// <summary>Opens a floppy board on the remote, closing the one open before</summary>
    /// <param name="path">Path of the board on the remote, as listed</param>
    /// <param name="type">Kind of board expected, <see cref="AaruFloppyBoardType.Any" /> for any</param>
    /// <param name="entry">The board, as far as the server knows it even on error</param>
    /// <returns>Error number</returns>
    public ErrorNumber FloppyOpen(string path, AaruFloppyBoardType type, out RemoteFloppyBoardEntry entry)
    {
        entry = default(RemoteFloppyBoardEntry);

        AaruPacketCmdFloppyOpen cmdPkt = new()
        {
            hdr        = FloppyHeader(AaruPacketType.CommandFloppyOpen, Marshal.SizeOf<AaruPacketCmdFloppyOpen>()),
            path       = path,
            board_type = type
        };

        int fixedLength = Marshal.SizeOf<AaruPacketResFloppyInfo>();

        ErrorNumber errno = FloppyExchange(Marshal.StructureToByteArrayLittleEndian(cmdPkt), FLOPPY_OPEN_TIMEOUT,
                                           AaruPacketType.ResponseFloppyInfo, fixedLength + Consts.FLOPPY_ENTRY_SIZE,
                                           out byte[] answer);

        if(errno != ErrorNumber.NoError) return errno;

        AaruPacketResFloppyInfo res = Marshal.ByteArrayToStructureLittleEndian<AaruPacketResFloppyInfo>(answer);

        if(RemoteFloppyBoardEntry.Parse(answer.AsSpan(fixedLength), out entry, out int length) !=
           ErrorNumber.NoError ||
           fixedLength + length != answer.Length)
            return InvalidAnswer(nameof(AaruPacketType.ResponseFloppyInfo));

        return FromErrno(res.error_no);
    }

    /// <summary>Sends a simple operation to the floppy board open on the remote</summary>
    /// <param name="operation">Operation</param>
    /// <param name="unit">Drive, for the operations that take one</param>
    /// <param name="arg0">First argument</param>
    /// <param name="arg1">Second argument</param>
    /// <param name="arg2">Third argument</param>
    /// <param name="timeout">Longest wait for the board, in milliseconds; 0 for the server's default</param>
    /// <param name="ack">The board's answer</param>
    /// <param name="value0">First result</param>
    /// <param name="value1">Second result</param>
    /// <returns>Error number of the transfer: what the board answered is in <paramref name="ack" /></returns>
    public ErrorNumber FloppyCommand(AaruFloppyOperation operation, byte     unit,  byte arg0, byte arg1, int arg2,
                                     uint                timeout,   out Ack ack, out uint value0, out uint value1)
    {
        ack    = Ack.BadCommand;
        value0 = 0;
        value1 = 0;

        AaruPacketCmdFloppy cmdPkt = new()
        {
            hdr       = FloppyHeader(AaruPacketType.CommandFloppy, Marshal.SizeOf<AaruPacketCmdFloppy>()),
            operation = operation,
            unit      = unit,
            arg0      = arg0,
            arg1      = arg1,
            arg2      = arg2,
            timeout   = timeout
        };

        int wait = timeout != 0
                       ? (int)Math.Min(timeout, int.MaxValue - FLOPPY_MARGIN)
                       : operation is AaruFloppyOperation.Seek or AaruFloppyOperation.Motor
                                   or AaruFloppyOperation.Resynchronise
                           ? FLOPPY_LONG_TIMEOUT
                           : FLOPPY_ANSWER_TIMEOUT;

        ErrorNumber errno = FloppyExchange(Marshal.StructureToByteArrayLittleEndian(cmdPkt), wait + FLOPPY_MARGIN,
                                           AaruPacketType.ResponseFloppy, Marshal.SizeOf<AaruPacketResFloppy>(),
                                           out byte[] answer);

        if(errno != ErrorNumber.NoError) return errno;

        AaruPacketResFloppy res = Marshal.ByteArrayToStructureLittleEndian<AaruPacketResFloppy>(answer);

        // The answer to another command: the connection is out of step
        if(res.operation != operation) return OutOfStep(nameof(AaruPacketType.ResponseFloppy));

        ack    = (Ack)res.ack;
        value0 = res.value0;
        value1 = res.value1;

        return FromErrno(res.error_no);
    }

    /// <summary>
    ///     Reads flux from the selected drive of the floppy board open on the remote. Whatever the read ends with, the
    ///     flux read up to then is returned.
    /// </summary>
    /// <param name="ticks">Ticks to read, 0 for no limit</param>
    /// <param name="indexes">Index pulses to read up to, 0 for no limit</param>
    /// <param name="encoding">Encoding the intervals are sent in</param>
    /// <param name="timeout">Milliseconds of silence from the board that end the read, 0 for the server's</param>
    /// <param name="pulseCame">Called with the index pulses come so far, as told; <c>null</c> for none</param>
    /// <param name="status">How the read ended</param>
    /// <param name="flux">Ticks between consecutive flux transitions, the first from the start of the read</param>
    /// <param name="pulses">Ticks from the start of the read to each index pulse</param>
    /// <param name="sampleFrequency">Frequency the ticks are in, in hertz</param>
    /// <returns>Error number of the transfer</returns>
    public ErrorNumber FloppyReadFlux(uint            ticks, ushort indexes, AaruFloppyFluxEncoding encoding,
                                      uint            timeout, Action<int> pulseCame, out Ack status,
                                      out List<uint>  flux, out List<ulong> pulses, out uint sampleFrequency)
    {
        status          = Ack.BadCommand;
        flux            = [];
        pulses          = [];
        sampleFrequency = 0;

        if(!SupportsFloppyBoards) return ErrorNumber.NotImplemented;

        if(ConnectionLost) return ErrorNumber.InOutError;

        AaruPacketCmdFloppyReadFlux cmdPkt = new()
        {
            hdr = FloppyHeader(AaruPacketType.CommandFloppyReadFlux,
                               Marshal.SizeOf<AaruPacketCmdFloppyReadFlux>()),
            ticks    = ticks,
            indexes  = indexes,
            encoding = encoding,

            // Progress packets drive the caller's progress, and show the server is alive while the board reads
            flags   = 1,
            timeout = timeout
        };

        byte[] buf = Marshal.StructureToByteArrayLittleEndian(cmdPkt);

        // Each packet is waited for in turn: a progress packet resets the wait
        SetReceiveTimeout(FLOPPY_READ_TIMEOUT);

        try
        {
            if(Send(buf) != buf.Length)
            {
                NetworkError(Localization.Could_not_write_to_the_network);

                return ErrorNumber.InOutError;
            }

            byte[] answer;

            while(true)
            {
                ErrorNumber errno = ReceiveFloppyPacket(out AaruPacketType type, out answer);

                if(errno != ErrorNumber.NoError) return errno;

                if(type == AaruPacketType.ResponseFloppyReadFlux) break;

                if(type != AaruPacketType.ResponseFloppyReadFluxProgress ||
                   answer.Length < Marshal.SizeOf<AaruPacketResFloppyReadFluxProgress>())
                    return UnexpectedAnswer(AaruPacketType.ResponseFloppyReadFlux, type);

                AaruPacketResFloppyReadFluxProgress progress =
                    Marshal.ByteArrayToStructureLittleEndian<AaruPacketResFloppyReadFluxProgress>(answer);

                pulseCame?.Invoke((int)Math.Min(progress.indexes, int.MaxValue));
            }

            int fixedLength = Marshal.SizeOf<AaruPacketResFloppyReadFlux>();

            if(answer.Length < fixedLength) return OutOfStep(nameof(AaruPacketType.ResponseFloppyReadFlux));

            AaruPacketResFloppyReadFlux res =
                Marshal.ByteArrayToStructureLittleEndian<AaruPacketResFloppyReadFlux>(answer);

            // Anything that does not add up leaves the connection out of step: it is dropped
            if((ulong)answer.Length != (ulong)fixedLength + 8UL * res.index_count + res.data_len ||
               res.data_len         > Consts.FLOPPY_MAX_CAPTURE                                 ||
               res.encoding         != encoding)
                return OutOfStep(nameof(AaruPacketType.ResponseFloppyReadFlux));

            int dataOffset = fixedLength + (int)res.index_count * 8;

            if(!FluxWire.TryDecode(answer.AsSpan(dataOffset, (int)res.data_len), res.encoding, res.interval_count,
                                   out List<uint> intervals))
                return OutOfStep(nameof(AaruPacketType.ResponseFloppyReadFlux));

            List<ulong> times = new((int)res.index_count);
            ulong       last  = 0;

            for(int i = 0; i < res.index_count; i++)
            {
                ulong time = BinaryPrimitives.ReadUInt64LittleEndian(answer.AsSpan(fixedLength + i * 8));

                if(time < last) return OutOfStep(nameof(AaruPacketType.ResponseFloppyReadFlux));

                times.Add(time);
                last = time;
            }

            flux            = intervals;
            pulses          = times;
            status          = (Ack)res.ack;
            sampleFrequency = res.sample_frequency;

            return FromErrno(res.error_no);
        }
        finally
        {
            SetReceiveTimeout(0);
        }
    }

    /// <summary>
    ///     Identifies the chip of the KryoFlux board open on the remote in its boot ROM. Nothing is written to the
    ///     board.
    /// </summary>
    /// <param name="chipId">Its chip ID</param>
    /// <param name="isKryoFluxChip">Whether the chip is a KryoFlux's, the AT91SAM7S256</param>
    /// <param name="bootRomVersion">Version the boot ROM tells</param>
    /// <returns>Error number</returns>
    public ErrorNumber FloppyIdentifyBootRom(out uint chipId, out bool isKryoFluxChip, out string bootRomVersion)
    {
        chipId         = 0;
        isKryoFluxChip = false;
        bootRomVersion = null;

        AaruPacketCmdFloppyIdentifyBootRom cmdPkt = new()
        {
            hdr = FloppyHeader(AaruPacketType.CommandFloppyIdentifyBootRom,
                               Marshal.SizeOf<AaruPacketCmdFloppyIdentifyBootRom>())
        };

        ErrorNumber errno = FloppyExchange(Marshal.StructureToByteArrayLittleEndian(cmdPkt), FLOPPY_IDENTIFY_TIMEOUT,
                                           AaruPacketType.ResponseFloppyIdentifyBootRom,
                                           Marshal.SizeOf<AaruPacketResFloppyIdentifyBootRom>(), out byte[] answer);

        if(errno != ErrorNumber.NoError) return errno;

        AaruPacketResFloppyIdentifyBootRom res =
            Marshal.ByteArrayToStructureLittleEndian<AaruPacketResFloppyIdentifyBootRom>(answer);

        chipId         = res.chip_id;
        isKryoFluxChip = res.is_kryoflux_chip != 0;
        bootRomVersion = res.boot_rom_version;

        return FromErrno(res.error_no);
    }

    /// <summary>
    ///     Uploads firmware into the KryoFlux board open on the remote in its boot ROM; the server starts it, waits
    ///     for it to come back and opens it
    /// </summary>
    /// <param name="firmware">Firmware the image is</param>
    /// <param name="image">The complete image</param>
    /// <param name="stage">Where it failed</param>
    /// <param name="attempts">Upload tries used</param>
    /// <param name="bootRomVersion">Version the boot ROM tells</param>
    /// <param name="entry">The board now, as far as the server knows it even on error</param>
    /// <returns>Error number</returns>
    public ErrorNumber FloppyUploadFirmware(AaruFloppyFirmware             firmware, byte[] image,
                                           out AaruFloppyUploadStage stage, out byte attempts,
                                           out string bootRomVersion, out RemoteFloppyBoardEntry entry)
    {
        stage          = AaruFloppyUploadStage.Checks;
        attempts       = 0;
        bootRomVersion = null;
        entry          = default(RemoteFloppyBoardEntry);

        if(image is null || image.Length is 0 or > Consts.FLOPPY_MAX_FIRMWARE) return ErrorNumber.InvalidArgument;

        Crc32Context.Data(image, out byte[] crc);

        AaruPacketCmdFloppyUploadFirmware cmdPkt = new()
        {
            hdr = FloppyHeader(AaruPacketType.CommandFloppyUploadFirmware,
                               Marshal.SizeOf<AaruPacketCmdFloppyUploadFirmware>() + image.Length),
            firmware  = firmware,
            image_len = (uint)image.Length,
            crc32     = BinaryPrimitives.ReadUInt32BigEndian(crc)
        };

        byte[] header  = Marshal.StructureToByteArrayLittleEndian(cmdPkt);
        byte[] request = new byte[header.Length + image.Length];
        header.CopyTo(request, 0);
        image.CopyTo(request, header.Length);

        int fixedLength = Marshal.SizeOf<AaruPacketResFloppyUploadFirmware>();

        ErrorNumber errno = FloppyExchange(request, FLOPPY_UPLOAD_TIMEOUT, AaruPacketType.ResponseFloppyUploadFirmware,
                                           fixedLength + Consts.FLOPPY_ENTRY_SIZE, out byte[] answer);

        if(errno != ErrorNumber.NoError) return errno;

        AaruPacketResFloppyUploadFirmware res =
            Marshal.ByteArrayToStructureLittleEndian<AaruPacketResFloppyUploadFirmware>(answer);

        stage          = res.stage;
        attempts       = res.attempts;
        bootRomVersion = res.boot_rom_version;

        if(RemoteFloppyBoardEntry.Parse(answer.AsSpan(fixedLength), out entry, out int length) !=
           ErrorNumber.NoError ||
           fixedLength + length != answer.Length)
            return InvalidAnswer(nameof(AaruPacketType.ResponseFloppyUploadFirmware));

        return FromErrno(res.error_no);
    }

    /// <summary>The header of a floppy command</summary>
    static AaruPacketHeader FloppyHeader(AaruPacketType type, int length)
    {
        return new()
        {
            remote_id  = Consts.REMOTE_ID,
            packet_id  = Consts.PACKET_ID,
            len        = (uint)length,
            version    = Consts.PACKET_VERSION,
            packetType = type
        };
    }

    /// <summary>
    ///     An error number sent by the server, which numbers them as Linux does whatever its operating system, as
    ///     Aaru's error numbers
    /// </summary>
    /// <param name="errno">Error number, as Linux numbers it</param>
    /// <returns>Aaru's error number</returns>
    internal static ErrorNumber FromErrno(int errno)
    {
        return errno switch
        {
            0   => ErrorNumber.NoError,
            > 0 => (ErrorNumber)(-errno),
            _   => ErrorNumber.InOutError
        };
    }

    /// <summary>Sends a floppy command and receives its one answer, waiting for it up to a time</summary>
    /// <param name="request">The command</param>
    /// <param name="timeout">Longest wait for the answer, in milliseconds</param>
    /// <param name="expected">Type of the answer</param>
    /// <param name="minimum">Fewest bytes the answer takes</param>
    /// <param name="answer">The answer</param>
    /// <returns>Error number of the exchange</returns>
    ErrorNumber FloppyExchange(byte[] request, int timeout, AaruPacketType expected, int minimum, out byte[] answer)
    {
        answer = null;

        if(!SupportsFloppyBoards) return ErrorNumber.NotImplemented;

        if(ConnectionLost) return ErrorNumber.InOutError;

        SetReceiveTimeout(timeout);

        try
        {
            if(Send(request) != request.Length)
            {
                NetworkError(Localization.Could_not_write_to_the_network);

                return ErrorNumber.InOutError;
            }

            ErrorNumber errno = ReceiveFloppyPacket(out AaruPacketType type, out answer);

            if(errno != ErrorNumber.NoError) return errno;

            if(type != expected) return UnexpectedAnswer(expected, type);

            return answer.Length < minimum ? OutOfStep(expected.ToString()) : ErrorNumber.NoError;
        }
        finally
        {
            SetReceiveTimeout(0);
        }
    }

    /// <summary>Receives a whole packet in answer to a floppy command</summary>
    /// <param name="type">Its type</param>
    /// <param name="packet">The packet</param>
    /// <returns>
    ///     Error number: for a non-data answer, <see cref="ErrorNumber.NotImplemented" /> if the server does not know
    ///     the command, else the error it sent
    /// </returns>
    ErrorNumber ReceiveFloppyPacket(out AaruPacketType type, out byte[] packet)
    {
        type   = AaruPacketType.Nop;
        packet = null;

        byte[] hdrBuf = new byte[Marshal.SizeOf<AaruPacketHeader>()];

        int len = Receive(_socket, hdrBuf, hdrBuf.Length, SocketFlags.Peek);

        if(len < hdrBuf.Length)
        {
            NetworkError(Localization.Could_not_read_from_the_network);

            return ErrorNumber.InOutError;
        }

        AaruPacketHeader hdr = Marshal.ByteArrayToStructureLittleEndian<AaruPacketHeader>(hdrBuf);

        if(hdr.remote_id != Consts.REMOTE_ID || hdr.packet_id != Consts.PACKET_ID)
            return OutOfStep(Localization.Received_data_is_not_an_Aaru_Remote_Packet);

        if(hdr.version != Consts.PACKET_VERSION) return OutOfStep(Localization.Unrecognized_packet_version);

        if(hdr.len < hdrBuf.Length || hdr.len > FLOPPY_MAX_PACKET) return OutOfStep(hdr.packetType.ToString());

        packet = new byte[hdr.len];
        len    = Receive(_socket, packet, packet.Length, SocketFlags.None);

        if(len < packet.Length)
        {
            NetworkError(Localization.Could_not_read_from_the_network);

            return ErrorNumber.InOutError;
        }

        type = hdr.packetType;

        if(type != AaruPacketType.Nop) return ErrorNumber.NoError;

        if(packet.Length < Marshal.SizeOf<AaruPacketNop>()) return OutOfStep(nameof(AaruPacketType.Nop));

        AaruPacketNop nop = Marshal.ByteArrayToStructureLittleEndian<AaruPacketNop>(packet);

        AaruLogging.Error(Localization.Remote_floppy_board_answer_0, nop.reason);

        return nop.reasonCode switch
        {
            AaruNopReason.NotImplemented or AaruNopReason.NotRecognized => ErrorNumber.NotImplemented,
            _ => nop.errno != 0 ? (ErrorNumber)(-Math.Abs(nop.errno)) : ErrorNumber.InOutError
        };
    }

    /// <summary>An answer the floppy command does not expect: the connection is out of step, and dropped</summary>
    ErrorNumber UnexpectedAnswer(AaruPacketType expected, AaruPacketType type)
    {
        AaruLogging.Error(Localization.Remote_expected_floppy_answer_0_got_packet_type_1, expected, type);

        return OutOfStep(type.ToString());
    }

    /// <summary>
    ///     An answer that breaks the protocol, so that what comes next can not be trusted to answer the next command:
    ///     the connection is dropped
    /// </summary>
    /// <param name="what">What was wrong</param>
    /// <returns><see cref="ErrorNumber.InOutError" /></returns>
    ErrorNumber OutOfStep(string what)
    {
        string message = string.Format(Localization.Remote_sent_an_invalid_floppy_board_answer_0, what);

        AaruLogging.Error(message);
        LoseConnection(new InvalidDataException(message));

        return ErrorNumber.InOutError;
    }

    /// <summary>An answer whose packet was whole but whose contents are wrong: the connection stays in step</summary>
    /// <param name="what">What was wrong</param>
    /// <returns><see cref="ErrorNumber.InOutError" /></returns>
    static ErrorNumber InvalidAnswer(string what)
    {
        AaruLogging.Error(Localization.Remote_sent_an_invalid_floppy_board_answer_0, what);

        return ErrorNumber.InOutError;
    }
}