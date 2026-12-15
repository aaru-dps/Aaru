// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : GotekDirectAccess.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : SuperCard Pro.
//
// --[ Description ] ----------------------------------------------------------
//
//     Selects images on a FlashFloppy Gotek through HxC direct access: the only write a
//     SuperCard Pro is sent.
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
using System.Text;
using System.Threading;
using Aaru.CommonTypes.Enums;
using Aaru.Devices.Greaseweazle;

namespace Aaru.Devices.SuperCardPro;

public sealed partial class Connection
{
    /// <summary>
    ///     Selects an image on a FlashFloppy Gotek connected to a SuperCard Pro, through HxC direct access: the only
    ///     write a SuperCard Pro is ever sent. Cylinder 255, which no real drive reaches, is read; nothing is written
    ///     unless it holds FlashFloppy's direct access status sector, its CRC right; then the command is put in its
    ///     place and the track is written back from the index, with the same cells, up to a few bytes past that
    ///     sector, and the status read again until FlashFloppy took it. Only that track is written. No command of Aaru
    ///     reaches it: it is for tests on the hardware.
    /// </summary>
    public sealed class GotekDirectAccess
    {
        /// <summary>Cylinder of FlashFloppy's direct access track</summary>
        public const byte CYLINDER = 255;

        /// <summary>Times the status is read again after a command</summary>
        const int POLLS = 10;

        /// <summary>Wait between status reads, in milliseconds</summary>
        const int POLL_DELAY = 200;

        /// <summary>Revolutions read of the track: the first is used</summary>
        const ushort READ_INDEXES = 3;

        readonly Connection _connection;
        readonly byte       _unit;

        /// <summary>Direct access to the Gotek on a drive select line</summary>
        /// <param name="connection">Connection to the SuperCard Pro</param>
        /// <param name="unit">Drive the Gotek is, 0 or 1</param>
        public GotekDirectAccess(Connection connection, byte unit)
        {
            _connection = connection;
            _unit       = unit;
        }

        /// <summary>Selects the Gotek and turns its motor on</summary>
        /// <returns>Error number</returns>
        public ErrorNumber Start()
        {
            ErrorNumber errno = _connection.Select(_unit, out Ack ack);

            if(errno != ErrorNumber.NoError) return errno;

            if(ack != Ack.Okay) return ErrorNumber.NoSuchDeviceOrAddress;

            errno = _connection.Motor(_unit, true, out ack);

            return errno != ErrorNumber.NoError ? errno : ack != Ack.Okay ? ErrorNumber.InOutError : errno;
        }

        /// <summary>Leaves the head at track 0, the motor off and the drive deselected</summary>
        public void Stop()
        {
            _connection.Seek(0, out _);
            _connection.Motor(_unit, false, out _);
            _connection.Deselect();
        }

        /// <summary>Reads the direct access track and its status sector</summary>
        /// <param name="track">The track</param>
        /// <param name="cell">Cell of the status sector's first data byte</param>
        /// <param name="size">The status sector's size</param>
        /// <param name="status">What it says</param>
        /// <returns>
        ///     Error number: <see cref="ErrorNumber.InvalidArgument" /> if cylinder 255 holds no direct access status
        ///     sector, as on a real drive or a Gotek not in direct access
        /// </returns>
        public ErrorNumber Read(out DirectAccessTrack track, out int cell, out int size,
                                out DirectAccessStatus status)
        {
            track  = null;
            cell   = 0;
            size   = 0;
            status = default(DirectAccessStatus);

            ErrorNumber errno = SeekDirectAccess();

            if(errno != ErrorNumber.NoError) return errno;

            errno = _connection.Head(0, out Ack ack);

            if(errno != ErrorNumber.NoError) return errno;

            if(ack != Ack.Okay) return ErrorNumber.InOutError;

            errno = _connection.ReadFlux(0, READ_INDEXES, out List<uint> flux, out List<ulong> pulses, out ack);

            if(errno != ErrorNumber.NoError) return errno;

            if(ack != Ack.Okay || pulses.Count < 2) return ErrorNumber.InvalidArgument;

            track = new DirectAccessTrack(flux, pulses[1] - pulses[0],
                                          DirectAccessTrack.CELL_SECONDS * Protocol.SAMPLE_FREQUENCY);

            return track.ReadStatus(out cell, out size, out status) ? ErrorNumber.NoError : ErrorNumber.InvalidArgument;
        }

        /// <summary>What FlashFloppy's status sector says</summary>
        /// <param name="status">The status</param>
        /// <returns>Error number, as <see cref="Read" /></returns>
        public ErrorNumber Status(out DirectAccessStatus status) => Read(out _, out _, out _, out status);

        /// <summary>Selects an image by its slot</summary>
        /// <param name="slot">Slot</param>
        /// <param name="before">Status before</param>
        /// <param name="after">Status after</param>
        /// <returns>Error number: <see cref="ErrorNumber.TryAgain" /> if FlashFloppy did not take the command</returns>
        public ErrorNumber SelectSlot(ushort slot, out DirectAccessStatus before, out DirectAccessStatus after)
        {
            byte[] parameters = new byte[2];
            BinaryPrimitives.WriteUInt16LittleEndian(parameters, slot);

            return Command(DirectAccessTrack.CMD_SELECT_IMAGE, parameters,
                           s => s.CurrentIndex == slot && s.LastStatus == 0, out before, out after);
        }

        /// <summary>Selects an image by its file name</summary>
        /// <param name="name">File name</param>
        /// <param name="before">Status before</param>
        /// <param name="after">Status after</param>
        /// <returns>Error number: <see cref="ErrorNumber.TryAgain" /> if FlashFloppy did not take the command</returns>
        public ErrorNumber SelectName(string name, out DirectAccessStatus before, out DirectAccessStatus after)
        {
            byte[] parameters = Encoding.ASCII.GetBytes(name + "\0");

            return Command(DirectAccessTrack.CMD_SELECT_NAME, parameters, static s => s.LastStatus == 0, out before,
                           out after);
        }

        /// <summary>Puts a command in the status sector, writes it, and waits for FlashFloppy to take it</summary>
        ErrorNumber Command(byte code, byte[] parameters, Func<DirectAccessStatus, bool> done,
                            out DirectAccessStatus before, out DirectAccessStatus after)
        {
            after = default(DirectAccessStatus);

            // The guard: nothing is written but over a status sector just read
            ErrorNumber errno = Read(out DirectAccessTrack track, out int cell, out int size, out before);

            if(errno != ErrorNumber.NoError) return errno;

            if(parameters.Length > size - DirectAccessTrack.Signature.Length - 1) return ErrorNumber.InvalidArgument;

            int cells = track.PutCommand(cell, size, code, parameters);

            errno = WriteFromIndex(track.Flux(cells));

            if(errno != ErrorNumber.NoError) return errno;

            // FlashFloppy clears its counters on every seek: the command's effect is what tells
            for(int poll = 0; poll < POLLS; poll++)
            {
                errno = Status(out after);

                if(errno == ErrorNumber.NoError && done(after)) return ErrorNumber.NoError;

                Thread.Sleep(POLL_DELAY);
            }

            return ErrorNumber.TryAgain;
        }

        /// <summary>Moves to cylinder 255: by step-to, or step by step from track 0 if the board refuses it</summary>
        ErrorNumber SeekDirectAccess()
        {
            ErrorNumber errno = _connection.Seek(CYLINDER, out Ack ack);

            if(errno != ErrorNumber.NoError || ack == Ack.Okay) return errno;

            errno = _connection.Seek(0, out ack);

            if(errno != ErrorNumber.NoError) return errno;

            if(ack != Ack.Okay) return ErrorNumber.InOutError;

            for(int step = 0; step < CYLINDER; step++)
            {
                errno = _connection.Send(SuperCardPro.Command.StepIn, [], TIMEOUT, out Response response);

                if(errno != ErrorNumber.NoError) return errno;

                if(response != Response.Ok) return ErrorNumber.InOutError;
            }

            return ErrorNumber.NoError;
        }

        /// <summary>Writes flux from the index: loaded into the board's memory, then written without erasing</summary>
        ErrorNumber WriteFromIndex(IReadOnlyList<uint> flux)
        {
            byte[] entries = Encode(flux, out uint count);

            byte[] payload = new byte[8];
            BinaryPrimitives.WriteUInt32BigEndian(payload.AsSpan(4), (uint)entries.Length);

            byte[] packet = Protocol.Packet(SuperCardPro.Command.LoadRamUsb, payload);

            ErrorNumber errno = _connection._port.Write(packet, 0, packet.Length, TIMEOUT);

            if(errno != ErrorNumber.NoError) return errno;

            errno = _connection._port.Write(entries, 0, entries.Length, TIMEOUT);

            if(errno != ErrorNumber.NoError) return errno;

            errno = _connection.ReadResponse(SuperCardPro.Command.LoadRamUsb, TIMEOUT, out Response response);

            if(errno != ErrorNumber.NoError) return errno;

            if(response != Response.Ok) return ErrorNumber.InOutError;

            byte[] write = new byte[5];
            BinaryPrimitives.WriteUInt32BigEndian(write, count);
            write[4] = (byte)FluxFlags.Index;

            errno = _connection.Send(SuperCardPro.Command.WriteFlux, write, READ_TIMEOUT, out response);

            if(errno != ErrorNumber.NoError) return errno;

            return response switch
                   {
                       Response.Ok             => ErrorNumber.NoError,
                       Response.WriteProtected => ErrorNumber.ReadOnly,
                       _                       => ErrorNumber.InOutError
                   };
        }

        /// <summary>Flux as the board's memory holds it: 16-bit big-endian entries, 0 for 65536 ticks more</summary>
        /// <param name="flux">Ticks between transitions</param>
        /// <param name="count">Entries</param>
        /// <returns>The bytes</returns>
        public static byte[] Encode(IReadOnlyList<uint> flux, out uint count)
        {
            List<byte> bytes = [];

            foreach(uint interval in flux)
            {
                uint ticks = Math.Max(1, interval);

                for(; ticks >= 0x10000; ticks -= 0x10000)
                {
                    bytes.Add(0);
                    bytes.Add(0);
                }

                // A whole multiple of 65536 would leave nothing to end the interval: one tick less
                if(ticks == 0)
                {
                    bytes[^1] = 0xFF;
                    bytes[^2] = 0xFF;

                    continue;
                }

                bytes.Add((byte)(ticks >> 8));
                bytes.Add((byte)ticks);
            }

            count = (uint)(bytes.Count / 2);

            return bytes.ToArray();
        }
    }
}