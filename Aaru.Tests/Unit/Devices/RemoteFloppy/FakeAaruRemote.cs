// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FakeAaruRemote.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru unit testing.
//
// --[ License ] --------------------------------------------------------------
//
//     This program is free software: you can redistribute it and/or modify
//     it under the terms of the GNU General Public License as
//     published by the Free Software Foundation, either version 3 of the
//     License, or (at your option) any later version.
//
//     This program is distributed in the hope that it will be useful,
//     but WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//     GNU General Public License for more details.
//
//     You should have received a copy of the GNU General Public License
//     along with this program.  If not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Aaru.Checksums;
using Aaru.CommonTypes.Enums;
using Aaru.Devices.Greaseweazle;
using Aaru.Devices.Remote;
using Marshal = Aaru.Helpers.Marshal;
using RemoteConsts = Aaru.Devices.Remote.Consts;
using SuperCardProConnection = Aaru.Devices.SuperCardPro.Connection;
using SuperCardProProtocol = Aaru.Devices.SuperCardPro.Protocol;

namespace Aaru.Tests.Unit.Devices.RemoteFloppy;

/// <summary>A floppy board the fake server has</summary>
sealed class FakeRemoteBoard
{
    /// <summary>Path the server lists it by</summary>
    public string Path { get; set; } = "/dev/ttyACM0";

    /// <summary>USB port it is plugged into</summary>
    public string UsbPort { get; init; } = "1-1.2";

    /// <summary>Kind of board</summary>
    public AaruFloppyBoardType Type { get; init; } = AaruFloppyBoardType.Greaseweazle;

    /// <summary>What it is doing, before it is opened</summary>
    public AaruFloppyBoardState State { get; set; } = AaruFloppyBoardState.Ready;

    /// <summary>Its state at each list, as a board being reset; <c>null</c> for <see cref="State" /></summary>
    public Func<int, AaruFloppyBoardState> StateAtList { get; set; }

    /// <summary>The board behind it, as a local driver over a fake serial port</summary>
    public Func<IFloppyBoard> Create { get; init; }

    /// <summary>The board running Ma'at, once uploaded</summary>
    public Func<IFloppyBoard> AfterUpload { get; init; }

    /// <summary>Its chip ID, in its boot ROM</summary>
    public uint ChipId { get; init; } = 0x270B0941;

    /// <summary>Changes the entry the server sends, as a board with other fields would</summary>
    public Func<AaruFloppyBoardFixed, AaruFloppyBoardFixed> Fixed { get; init; }

    /// <summary>Whether a change of encoding is taken without asking the board</summary>
    public bool AcceptPacking { get; init; }

    /// <summary>Serial number it reports</summary>
    public string Serial { get; set; } = "GW0123";
}

/// <summary>
///     An aaruremote in the test process: it speaks protocol 3 on a loopback port, and drives local boards over fake
///     serial ports through Aaru's own drivers, as aaruremote drives real ones through its ports of them. It is the
///     reference server the client is checked against.
/// </summary>
sealed class FakeAaruRemote : IDisposable
{
    readonly TcpListener        _listener;
    readonly object             _lock = new();
    readonly List<AaruPacketType> _received   = [];
    readonly List<AaruFloppyOperation> _operations = [];
    readonly byte               _protocol;
    readonly Thread             _thread;
    TcpClient                   _client;
    volatile bool               _stopping;

    // The open session
    IFloppyBoard    _board;
    FakeRemoteBoard _boardInfo;
    bool            _bootRom;
    int             _lists;

    public FakeAaruRemote(byte protocol = 3)
    {
        _protocol = protocol;
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        _thread = new Thread(Serve)
        {
            IsBackground = true
        };

        _thread.Start();
    }

    /// <summary>Host and port it listens at</summary>
    public string Authority => $"127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}";

    /// <summary>Boards it has</summary>
    public List<FakeRemoteBoard> Boards { get; } = [];

    /// <summary>Operations it never answers, as a server that hangs</summary>
    public HashSet<AaruFloppyOperation> Silent { get; } = [];

    /// <summary>Packet types it answers with a non-data packet saying it does not know them</summary>
    public HashSet<AaruPacketType> Unknown { get; } = [];

    /// <summary>Changes the final answer of a flux read before it is sent</summary>
    public Action<byte[]> TamperFlux { get; set; }

    /// <summary>Packets received, in order</summary>
    public AaruPacketType[] Received
    {
        get
        {
            lock(_lock) return _received.ToArray();
        }
    }

    /// <summary>Simple operations received, in order</summary>
    public AaruFloppyOperation[] Operations
    {
        get
        {
            lock(_lock) return _operations.ToArray();
        }
    }

    /// <summary>Lists received</summary>
    public int Lists
    {
        get
        {
            lock(_lock) return _lists;
        }
    }

    /// <summary>The URI of a board path on it</summary>
    public string Uri(string path) => RemoteFloppyBoards.BoardUri(Authority, path);

    /// <inheritdoc />
    public void Dispose()
    {
        _stopping = true;
        _listener.Stop();

        lock(_lock) _client?.Close();

        _thread.Join(2000);
    }

    void Serve()
    {
        while(!_stopping)
        {
            TcpClient client;

            try
            {
                client = _listener.AcceptTcpClient();
            }
            catch(SocketException)
            {
                return;
            }
            catch(ObjectDisposedException)
            {
                return;
            }

            lock(_lock) _client = client;

            try
            {
                Session(client.GetStream());
            }
            catch(IOException) { }
            catch(ObjectDisposedException) { }
            catch(SocketException) { }
            finally
            {
                _board?.Dispose();
                _board     = null;
                _boardInfo = null;
                client.Close();
            }
        }
    }

    static AaruPacketHeader Header(AaruPacketType type, int length) => new()
    {
        remote_id  = RemoteConsts.REMOTE_ID,
        packet_id  = RemoteConsts.PACKET_ID,
        len        = (uint)length,
        version    = RemoteConsts.PACKET_VERSION,
        packetType = type
    };

    static byte[] ReadPacket(NetworkStream stream)
    {
        byte[] header = new byte[16];
        stream.ReadExactly(header);

        uint   length = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(8));
        byte[] packet = new byte[length];
        header.CopyTo(packet, 0);
        stream.ReadExactly(packet.AsSpan(16));

        return packet;
    }

    void Session(NetworkStream stream)
    {
        AaruPacketHello hello = new()
        {
            hdr         = Header(AaruPacketType.Hello, Marshal.SizeOf<AaruPacketHello>()),
            application = "aaruremote",
            version     = "2.0",
            maxProtocol = _protocol,
            sysname     = "Linux",
            release     = "6.0",
            machine     = "x86_64"
        };

        stream.Write(Marshal.StructureToByteArrayLittleEndian(hello));

        ReadPacket(stream);

        while(!_stopping)
        {
            byte[]         packet = ReadPacket(stream);
            AaruPacketType type   = (AaruPacketType)(sbyte)packet[13];

            lock(_lock) _received.Add(type);

            if(Unknown.Contains(type))
            {
                Nop(stream, AaruNopReason.NotRecognized, 0);

                continue;
            }

            switch(type)
            {
                case AaruPacketType.CommandListFloppyBoards:
                    List(stream, packet[16] != 0);

                    break;
                case AaruPacketType.CommandFloppyOpen:
                    Open(stream, Marshal.ByteArrayToStructureLittleEndian<AaruPacketCmdFloppyOpen>(packet));

                    break;
                case AaruPacketType.CommandFloppy:
                    Operation(stream, Marshal.ByteArrayToStructureLittleEndian<AaruPacketCmdFloppy>(packet));

                    break;
                case AaruPacketType.CommandFloppyReadFlux:
                    ReadFlux(stream, Marshal.ByteArrayToStructureLittleEndian<AaruPacketCmdFloppyReadFlux>(packet));

                    break;
                case AaruPacketType.CommandFloppyIdentifyBootRom:
                    Identify(stream);

                    break;
                case AaruPacketType.CommandFloppyUploadFirmware:
                    Upload(stream, packet);

                    break;
                default:
                    Nop(stream, AaruNopReason.NotRecognized, 0);

                    break;
            }
        }
    }

    static void Nop(NetworkStream stream, AaruNopReason reason, int errno)
    {
        AaruPacketNop nop = new()
        {
            hdr        = Header(AaruPacketType.Nop, Marshal.SizeOf<AaruPacketNop>()),
            reasonCode = reason,
            reason     = reason.ToString(),
            errno      = errno
        };

        stream.Write(Marshal.StructureToByteArrayLittleEndian(nop));
    }

    static int Errno(ErrorNumber errno) => errno < 0 ? -(int)errno : 0;

    AaruFloppyBoardState StateOf(FakeRemoteBoard board) =>
        board.StateAtList is null ? board.State : board.StateAtList(_lists - 1);

    /// <summary>A board's entry, asking it when it can be asked, as aaruremote does</summary>
    RemoteFloppyBoardEntry Describe(FakeRemoteBoard board, AaruFloppyBoardState state, IFloppyBoard open)
    {
        AaruFloppyBoardFixed fixedPart = new()
        {
            path       = board.Path,
            usb_port   = board.UsbPort,
            board_type = board.Type,
            state      = state
        };

        List<KeyValuePair<string, string>> values =
        [
            new(RemoteFloppyBoardEntry.KEY_USB_VENDOR_ID, board.Type switch
                                                          {
                                                              AaruFloppyBoardType.SuperCardPro => "0x0403",
                                                              AaruFloppyBoardType.KryoFlux when
                                                                  state == AaruFloppyBoardState.Ready => "0xFEFA",
                                                              AaruFloppyBoardType.KryoFlux => "0x03EB",
                                                              _                            => "0x1209"
                                                          })
        ];

        if(!string.IsNullOrEmpty(board.Serial)) values.Add(new(RemoteFloppyBoardEntry.KEY_USB_SERIAL, board.Serial));

        switch(open)
        {
            case Connection connection when connection.GetFirmwareInfo(out FirmwareInfo firmware) ==
                                            ErrorNumber.NoError:
            {
                bool maat = connection.GetMaatExtensions(out MaatExtensions extensions);

                fixedPart.queried          = 1;
                fixedPart.sample_frequency = firmware.SampleFrequency;

                fixedPart.capabilities = AaruFloppyCapabilities.ReadByTicks | AaruFloppyCapabilities.DriveState |
                                         AaruFloppyCapabilities.ShugartBus  | AaruFloppyCapabilities.ControlChannel;

                if(maat)
                {
                    fixedPart.capabilities |= AaruFloppyCapabilities.OverrunCount |
                                              AaruFloppyCapabilities.FirmwareRelease;

                    if((extensions.Features & 1) != 0)
                    {
                        fixedPart.capabilities    |= AaruFloppyCapabilities.PackedEncoding;
                        fixedPart.packed_widths   =  extensions.PackedWidths;
                        fixedPart.packed_max_base =  extensions.MaxBase;
                    }
                }

                if(firmware.IsMainFirmware == 0)
                    fixedPart.state = AaruFloppyBoardState.Bootloader;
                else if(!maat && !Models.IsUsable(firmware)) fixedPart.state = AaruFloppyBoardState.FirmwareUnsupported;

                values.Add(new(RemoteFloppyBoardEntry.KEY_USB_SPEED, firmware.UsbSpeed == 1 ? "high" : "full"));

                values.Add(new(RemoteFloppyBoardEntry.KEY_FIRMWARE_NAME,
                               maat ? "Ma'at" :
                               firmware.IsMainFirmware == 0 ? "Greaseweazle bootloader" : "Greaseweazle"));

                values.Add(new(RemoteFloppyBoardEntry.KEY_FIRMWARE_VERSION, $"{firmware.Major}.{firmware.Minor}"));

                values.Add(new(RemoteFloppyBoardEntry.KEY_HARDWARE_VERSION,
                               $"{firmware.HardwareModel}.{firmware.HardwareSubmodel}"));

                values.Add(new(RemoteFloppyBoardEntry.KEY_FLUX_BUFFER_KIB, $"{firmware.UsbBufferKb}"));
                values.Add(new(RemoteFloppyBoardEntry.KEY_DRIVES_MAX, "2"));
                values.Add(new(RemoteFloppyBoardEntry.KEY_GW_HW_MODEL, $"{firmware.HardwareModel}"));
                values.Add(new(RemoteFloppyBoardEntry.KEY_GW_HW_SUBMODEL, $"{firmware.HardwareSubmodel}"));
                values.Add(new(RemoteFloppyBoardEntry.KEY_GW_MAX_COMMAND, $"{firmware.MaxCommand}"));
                values.Add(new(RemoteFloppyBoardEntry.KEY_GW_MCU_ID, $"{firmware.McuId}"));
                values.Add(new(RemoteFloppyBoardEntry.KEY_GW_MCU_MHZ, $"{firmware.McuMhz}"));
                values.Add(new(RemoteFloppyBoardEntry.KEY_GW_MCU_SRAM_KIB, $"{firmware.McuSramKb}"));

                if(maat) values.Add(new(RemoteFloppyBoardEntry.KEY_MAAT_EXTENSIONS, $"{extensions.Version}"));

                break;
            }
            case SuperCardProConnection superCardPro when superCardPro.GetInfo(out byte hardware, out byte firmware) ==
                                                         ErrorNumber.NoError:
                fixedPart.queried          = 1;
                fixedPart.sample_frequency = SuperCardProProtocol.SAMPLE_FREQUENCY;
                fixedPart.capabilities     = AaruFloppyCapabilities.DriveState;

                values.Add(new(RemoteFloppyBoardEntry.KEY_FIRMWARE_NAME, "SuperCard Pro"));
                values.Add(new(RemoteFloppyBoardEntry.KEY_FIRMWARE_VERSION, SuperCardProProtocol.Version(firmware)));
                values.Add(new(RemoteFloppyBoardEntry.KEY_HARDWARE_VERSION, SuperCardProProtocol.Version(hardware)));
                values.Add(new(RemoteFloppyBoardEntry.KEY_FLUX_BUFFER_KIB, "512"));
                values.Add(new(RemoteFloppyBoardEntry.KEY_DRIVES_MAX, "2"));
                values.Add(new(RemoteFloppyBoardEntry.KEY_SCP_MAX_REVOLUTIONS, "5"));
                values.Add(new(RemoteFloppyBoardEntry.KEY_SCP_RAM_KIB, "512"));

                break;
            default:
                if(state == AaruFloppyBoardState.BootRom)
                    values.Add(new(RemoteFloppyBoardEntry.KEY_FIRMWARE_NAME, "SAM-BA boot ROM"));
                else if(state == AaruFloppyBoardState.OfficialFirmware)
                    values.Add(new(RemoteFloppyBoardEntry.KEY_FIRMWARE_NAME, "KryoFlux official firmware"));

                break;
        }

        values.Add(new(RemoteFloppyBoardEntry.KEY_SERVER_SERIAL_PORT, board.Path));

        if(board.Fixed is not null) fixedPart = board.Fixed(fixedPart);

        return new RemoteFloppyBoardEntry(fixedPart, values);
    }

    void List(NetworkStream stream, bool query)
    {
        lock(_lock) _lists++;

        List<byte> entries = [];

        foreach(FakeRemoteBoard board in Boards)
        {
            AaruFloppyBoardState state = StateOf(board);

            // The open board is not opened again; one in its boot ROM is never touched by a list
            if(query && board != _boardInfo && state == AaruFloppyBoardState.Ready && board.Create is not null)
            {
                using IFloppyBoard asked = board.Create();
                entries.AddRange(Describe(board, state, asked).ToBytes());
            }
            else
                entries.AddRange(Describe(board, state, board == _boardInfo ? _board : null).ToBytes());
        }

        AaruPacketResListFloppyBoards res = new()
        {
            hdr    = Header(AaruPacketType.ResponseListFloppyBoards, 20 + entries.Count),
            boards = (ushort)Boards.Count
        };

        stream.Write([..Marshal.StructureToByteArrayLittleEndian(res), ..entries]);
    }

    void SendInfo(NetworkStream stream, int errno, RemoteFloppyBoardEntry entry)
    {
        byte[] bytes = entry.ToBytes();

        AaruPacketResFloppyInfo res = new()
        {
            hdr      = Header(AaruPacketType.ResponseFloppyInfo, 20 + bytes.Length),
            error_no = errno
        };

        stream.Write([..Marshal.StructureToByteArrayLittleEndian(res), ..bytes]);
    }

    void Open(NetworkStream stream, AaruPacketCmdFloppyOpen cmd)
    {
        _board?.Dispose();
        _board     = null;
        _boardInfo = null;
        _bootRom   = false;

        FakeRemoteBoard board = Boards.FirstOrDefault(b => b.Path == cmd.path);

        if(board is null)
        {
            SendInfo(stream, 2, new RemoteFloppyBoardEntry(new AaruFloppyBoardFixed
                                                           {
                                                               path = cmd.path
                                                           },
                                                           []));

            return;
        }

        AaruFloppyBoardState state = StateOf(board);

        if(cmd.board_type != AaruFloppyBoardType.Any && cmd.board_type != board.Type)
        {
            SendInfo(stream, 22, Describe(board, state, null));

            return;
        }

        switch(state)
        {
            case AaruFloppyBoardState.OfficialFirmware:
            case AaruFloppyBoardState.HeldByDriver:
                SendInfo(stream, 16, Describe(board, state, null));

                return;
            case AaruFloppyBoardState.BootRom:
                _boardInfo = board;
                _bootRom   = true;
                SendInfo(stream, 0, Describe(board, state, null));

                return;
        }

        _boardInfo = board;
        _board     = board.Create();
        SendInfo(stream, 0, Describe(board, state, _board));
    }

    void Answer(NetworkStream stream, AaruFloppyOperation operation, ErrorNumber errno, Ack ack, uint value0 = 0,
                uint          value1 = 0)
    {
        AaruPacketResFloppy res = new()
        {
            hdr       = Header(AaruPacketType.ResponseFloppy, Marshal.SizeOf<AaruPacketResFloppy>()),
            operation = operation,
            ack       = (byte)ack,
            error_no  = Errno(errno),
            value0    = value0,
            value1    = value1
        };

        stream.Write(Marshal.StructureToByteArrayLittleEndian(res));
    }

    void Operation(NetworkStream stream, AaruPacketCmdFloppy cmd)
    {
        lock(_lock) _operations.Add(cmd.operation);

        if(Silent.Contains(cmd.operation)) return;

        if(_board is null)
        {
            // No session, or a boot ROM, where only closing works
            if(cmd.operation == AaruFloppyOperation.Close)
            {
                _boardInfo = null;
                _bootRom   = false;
                Answer(stream, cmd.operation, ErrorNumber.NoError, Ack.Okay);

                return;
            }

            Answer(stream, cmd.operation, ErrorNumber.BadFileNumber, Ack.BadCommand);

            return;
        }

        ErrorNumber errno;
        Ack         ack    = Ack.Okay;
        uint        value0 = 0;

        switch(cmd.operation)
        {
            case AaruFloppyOperation.Close:
                _board.Dispose();
                _board     = null;
                _boardInfo = null;
                errno      = ErrorNumber.NoError;

                break;
            case AaruFloppyOperation.GetSampleFrequency:
                errno = _board.GetSampleFrequency(out value0);

                break;
            case AaruFloppyOperation.SetBusType:
                errno = _board.SetBusType((BusType)cmd.arg0, out ack);

                break;
            case AaruFloppyOperation.Select:
                errno = _board.Select(cmd.unit, out ack);

                break;
            case AaruFloppyOperation.Deselect:
                errno = _board.Deselect();

                break;
            case AaruFloppyOperation.Motor:
                errno = _board.Motor(cmd.unit, cmd.arg0 != 0, out ack);

                break;
            case AaruFloppyOperation.Seek:
                if(cmd.arg2 is < 0 or > 255)
                {
                    errno = ErrorNumber.NoError;
                    ack   = Ack.BadCylinder;

                    break;
                }

                errno = _board.Seek((byte)cmd.arg2, out ack);

                break;
            case AaruFloppyOperation.Head:
                errno = _board.Head(cmd.arg0, out ack);

                break;
            case AaruFloppyOperation.SetPin:
                errno = _board.SetPin(cmd.arg0, cmd.arg1 != 0, out ack);

                break;
            case AaruFloppyOperation.GetPin:
                errno  = _board.GetPin(cmd.arg0, out bool high, out ack);
                value0 = high ? 1u : 0u;

                break;
            case AaruFloppyOperation.GetOverruns:
                errno = _board.GetOverruns(out value0);

                break;
            case AaruFloppyOperation.Resynchronise:
                errno = _board.Resynchronise();

                break;
            case AaruFloppyOperation.SetFluxEncoding when _boardInfo.AcceptPacking:
                errno = ErrorNumber.NoError;

                break;
            case AaruFloppyOperation.SetFluxEncoding:
                errno = _board.SetFluxEncoding(cmd.arg0 == 0 ? null : (cmd.arg1, (ushort)cmd.arg2), out ack);

                break;
            case AaruFloppyOperation.ReleaseFirmware when _board is Connection maat:
                errno = maat.Send(Command.SwitchFirmwareMode, [0], 0, out ack, out _);

                break;
            default:
                errno = ErrorNumber.NoError;
                ack   = Ack.BadCommand;

                break;
        }

        Answer(stream, cmd.operation, errno, ack, value0);
    }

    void ReadFlux(NetworkStream stream, AaruPacketCmdFloppyReadFlux cmd)
    {
        if(_board is null)
        {
            SendFlux(stream, ErrorNumber.BadFileNumber, Ack.BadCommand, cmd.encoding, [], [], 0);

            return;
        }

        _board.GetSampleFrequency(out uint frequency);

        ErrorNumber errno = _board.ReadFlux(cmd.ticks, cmd.indexes, out List<uint> flux, out List<ulong> pulses,
                                            out Ack status, indexes =>
                                            {
                                                if((cmd.flags & 1) == 0) return;

                                                AaruPacketResFloppyReadFluxProgress progress = new()
                                                {
                                                    hdr = Header(AaruPacketType.ResponseFloppyReadFluxProgress,
                                                                 Marshal
                                                                    .SizeOf<AaruPacketResFloppyReadFluxProgress>()),
                                                    indexes = (uint)indexes
                                                };

                                                stream.Write(Marshal.StructureToByteArrayLittleEndian(progress));
                                            });

        SendFlux(stream, errno, status, cmd.encoding, flux, pulses, frequency);
    }

    void SendFlux(NetworkStream stream, ErrorNumber errno, Ack status, AaruFloppyFluxEncoding encoding,
                  List<uint>    flux,   List<ulong> pulses, uint frequency)
    {
        byte[] data = FluxWire.Encode(flux, encoding);

        AaruPacketResFloppyReadFlux res = new()
        {
            hdr              = Header(AaruPacketType.ResponseFloppyReadFlux, 48 + 8 * pulses.Count + data.Length),
            ack              = (byte)status,
            encoding         = encoding,
            error_no         = Errno(errno),
            interval_count   = (uint)flux.Count,
            index_count      = (uint)pulses.Count,
            data_len         = (uint)data.Length,
            sample_frequency = frequency
        };

        List<byte> packet = [..Marshal.StructureToByteArrayLittleEndian(res)];

        foreach(ulong pulse in pulses)
        {
            byte[] time = new byte[8];
            BinaryPrimitives.WriteUInt64LittleEndian(time, pulse);
            packet.AddRange(time);
        }

        packet.AddRange(data);

        byte[] bytes = packet.ToArray();
        TamperFlux?.Invoke(bytes);
        stream.Write(bytes);
    }

    void Identify(NetworkStream stream)
    {
        AaruPacketResFloppyIdentifyBootRom res = new()
        {
            hdr = Header(AaruPacketType.ResponseFloppyIdentifyBootRom,
                         Marshal.SizeOf<AaruPacketResFloppyIdentifyBootRom>()),
            boot_rom_version = "v2.2 Jun 05 2007 10:59:13"
        };

        if(!_bootRom)
            res.error_no = 9;
        else
        {
            res.chip_id          = _boardInfo.ChipId;
            res.is_kryoflux_chip = (_boardInfo.ChipId & ~0x1Fu) == 0x270B0940 ? (byte)1 : (byte)0;
        }

        stream.Write(Marshal.StructureToByteArrayLittleEndian(res));
    }

    void Upload(NetworkStream stream, byte[] packet)
    {
        AaruPacketCmdFloppyUploadFirmware cmd =
            Marshal.ByteArrayToStructureLittleEndian<AaruPacketCmdFloppyUploadFirmware>(packet);

        byte[] image = packet.AsSpan(32).ToArray();
        Crc32Context.Data(image, out byte[] crc);

        AaruPacketResFloppyUploadFirmware res = new()
        {
            boot_rom_version = "v2.2 Jun 05 2007 10:59:13",
            attempts         = 1
        };

        RemoteFloppyBoardEntry entry;

        if(!_bootRom || (_boardInfo.ChipId & ~0x1Fu) != 0x270B0940)
        {
            res.error_no = _bootRom ? 19 : 9;
            res.stage    = AaruFloppyUploadStage.Checks;
            entry = _boardInfo is null
                        ? new RemoteFloppyBoardEntry(default(AaruFloppyBoardFixed), [])
                        : Describe(_boardInfo, AaruFloppyBoardState.BootRom, null);
        }
        else if(cmd.firmware != AaruFloppyFirmware.Maat || cmd.image_len != image.Length ||
                BinaryPrimitives.ReadUInt32BigEndian(crc) != cmd.crc32)
        {
            res.error_no = 22;
            res.stage    = AaruFloppyUploadStage.Checks;
            entry        = Describe(_boardInfo, AaruFloppyBoardState.BootRom, null);
        }
        else
        {
            // Ma'at runs, with the serial number Aaru wrote into its image, on a new serial port
            _boardInfo.State       = AaruFloppyBoardState.Ready;
            _boardInfo.StateAtList = null;
            _boardInfo.Path        = "/dev/ttyACM1";
            _boardInfo.Serial      = Encoding.ASCII.GetString(image, 0x10, 32).TrimEnd('\0');
            _bootRom               = false;
            _board                 = _boardInfo.AfterUpload();
            entry                  = Describe(_boardInfo, AaruFloppyBoardState.Ready, _board);
        }

        byte[] bytes = entry.ToBytes();
        res.hdr = Header(AaruPacketType.ResponseFloppyUploadFirmware, 88 + bytes.Length);

        stream.Write([..Marshal.StructureToByteArrayLittleEndian(res), ..bytes]);
    }
}