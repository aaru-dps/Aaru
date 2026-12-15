// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Protocol.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : SuperCard Pro.
//
// --[ Description ] ----------------------------------------------------------
//
//     Commands, answers and packets of the SuperCard Pro, from Jim Drew's SDK.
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

namespace Aaru.Devices.SuperCardPro;

/// <summary>Commands of the SuperCard Pro, as its SDK numbers them. Aaru sends none that writes to a disk.</summary>
public enum Command : byte
{
    /// <summary>Selects drive A (0)</summary>
    SelectA = 0x80,
    /// <summary>Selects drive B (1)</summary>
    SelectB = 0x81,
    /// <summary>Deselects drive A</summary>
    DeselectA = 0x82,
    /// <summary>Deselects drive B</summary>
    DeselectB = 0x83,
    /// <summary>Turns drive A's motor on</summary>
    MotorAOn = 0x84,
    /// <summary>Turns drive B's motor on</summary>
    MotorBOn = 0x85,
    /// <summary>Turns drive A's motor off</summary>
    MotorAOff = 0x86,
    /// <summary>Turns drive B's motor off</summary>
    MotorBOff = 0x87,
    /// <summary>Steps the selected drive's head to track 0</summary>
    Seek0 = 0x88,
    /// <summary>Steps the selected drive's head to a track</summary>
    StepTo = 0x89,
    /// <summary>Steps the head one track inwards</summary>
    StepIn = 0x8A,
    /// <summary>Steps the head one track outwards</summary>
    StepOut = 0x8B,
    /// <summary>Sets the density line: 0 low density, 1 high density</summary>
    SelectDensity = 0x8C,
    /// <summary>Selects the side: 0 bottom, 1 top</summary>
    Side = 0x8D,
    /// <summary>State of the drive lines, a big-endian word after the answer</summary>
    Status = 0x8E,
    /// <summary>Timing parameters, five big-endian words after the answer</summary>
    GetParameters = 0x90,
    /// <summary>Reads flux into the board's memory: revolutions (1 to 5) and flags</summary>
    ReadFlux = 0xA0,
    /// <summary>Index time and flux count of each revolution of the last read, after the answer</summary>
    GetFluxInfo = 0xA1,
    /// <summary>
    ///     Writes flux from the board's memory to the disk: entries and flags. Only
    ///     <see cref="Connection.GotekDirectAccess" /> sends it, to FlashFloppy's direct access track
    /// </summary>
    WriteFlux = 0xA2,
    /// <summary>Sends part of the board's memory to the host: offset and length, big-endian</summary>
    SendRamUsb = 0xA9,
    /// <summary>
    ///     Loads part of the board's memory from the host: offset and length, big-endian, then the bytes. Only
    ///     <see cref="Connection.GotekDirectAccess" /> sends it
    /// </summary>
    LoadRamUsb = 0xAA,
    /// <summary>Hardware and firmware versions, two bytes after the answer</summary>
    Info = 0xD0
}

/// <summary>Response codes of the SuperCard Pro, the second byte of each answer</summary>
public enum Response : byte
{
    /// <summary>Not used</summary>
    Unused = 0x00,
    /// <summary>Bad command</summary>
    BadCommand = 0x01,
    /// <summary>Command error: bad structure</summary>
    CommandError = 0x02,
    /// <summary>Packet checksum failed</summary>
    Checksum = 0x03,
    /// <summary>The packet did not all come within 1 ms</summary>
    Timeout = 0x04,
    /// <summary>Track 0 never found: possibly no drive</summary>
    NoTrack0 = 0x05,
    /// <summary>No drive selected</summary>
    NoDriveSelected = 0x06,
    /// <summary>Motor not on: reads and writes need it</summary>
    NoMotor = 0x07,
    /// <summary>Drive not ready: disk change is high</summary>
    NotReady = 0x08,
    /// <summary>No index pulse</summary>
    NoIndex = 0x09,
    /// <summary>Zero revolutions asked for</summary>
    ZeroRevolutions = 0x0A,
    /// <summary>The flux read was more than the board's memory holds</summary>
    ReadTooLong = 0x0B,
    /// <summary>Invalid length</summary>
    BadLength = 0x0C,
    /// <summary>Bit cell time invalid (0)</summary>
    BadData = 0x0D,
    /// <summary>Location boundary is odd</summary>
    BoundaryOdd = 0x0E,
    /// <summary>Disk is write protected</summary>
    WriteProtected = 0x0F,
    /// <summary>Memory test failed</summary>
    BadRam = 0x10,
    /// <summary>No disk in the drive</summary>
    NoDisk = 0x11,
    /// <summary>Bad baud rate</summary>
    BadBaud = 0x12,
    /// <summary>Command not available on this port</summary>
    BadCommandOnPort = 0x13,
    /// <summary>Done ('O')</summary>
    Ok = 0x4F
}

/// <summary>Flags of <see cref="Command.ReadFlux" /> and <see cref="Command.WriteFlux" /></summary>
[Flags]
public enum FluxFlags : byte
{
    /// <summary>None: a read that starts at once, 16-bit cells</summary>
    None = 0,
    /// <summary>Waits for an index pulse before starting</summary>
    Index = 0x01,
    /// <summary>8-bit cells instead of 16-bit ones</summary>
    BitCellSize8 = 0x02,
    /// <summary>Erases the track before writing</summary>
    Wipe = 0x04,
    /// <summary>The drive turns at 360 rpm</summary>
    Rpm360 = 0x08
}

/// <summary>Bits of the drive status word, <see cref="Command.Status" />: each is the level of its line</summary>
public static class StatusBits
{
    /// <summary>Density: set for high density</summary>
    public const ushort DENSITY = 1 << 8;
    /// <summary>Write protect: clear when the disk is write protected</summary>
    public const ushort WRITE_PROTECT = 1 << 7;
    /// <summary>Disk change or ready: clear when the disk changed or the drive is not ready</summary>
    public const ushort READY = 1 << 6;
    /// <summary>Track 0: clear with the head at track 0</summary>
    public const ushort TRACK0 = 1 << 5;
}

/// <summary>Packets of the SuperCard Pro protocol and facts of the board, from its SDK (v1.7)</summary>
public static class Protocol
{
    /// <summary>Frequency the board samples flux at: 40 MHz, 25 ns a tick</summary>
    public const uint SAMPLE_FREQUENCY = 40000000;

    /// <summary>Most revolutions one read captures</summary>
    public const int MAX_REVOLUTIONS = 5;

    /// <summary>The board's memory, which a read fills and the host then takes</summary>
    public const int RAM_SIZE = 512 * 1024;

    /// <summary>
    ///     Where in the board's memory a read of fast flux goes wrong: the cell stored there, at 256 KiB, is too long by
    ///     about a microsecond, seen on extra density tracks (hardware 1.1, firmware 1.2). A read of 16-bit cells longer
    ///     than one revolution can hold avoids it by fewer revolutions; one revolution that crosses it is read in 8-bit
    ///     cells.
    /// </summary>
    public const int FAULTY_OFFSET = 256 * 1024;

    /// <summary>Value the checksum starts from: 'J'</summary>
    const byte CHECKSUM_SEED = 0x4A;

    /// <summary>Checksum of a packet: its bytes added to 0x4A</summary>
    /// <param name="packet">Command, payload length and payload</param>
    /// <returns>The checksum</returns>
    public static byte Checksum(ReadOnlySpan<byte> packet)
    {
        byte sum = CHECKSUM_SEED;

        foreach(byte b in packet) sum += b;

        return sum;
    }

    /// <summary>A whole packet: command, payload length, payload and checksum</summary>
    /// <param name="command">Command</param>
    /// <param name="payload">Payload, empty for none</param>
    /// <returns>The packet</returns>
    public static byte[] Packet(Command command, ReadOnlySpan<byte> payload)
    {
        byte[] packet = new byte[payload.Length + 3];
        packet[0] = (byte)command;
        packet[1] = (byte)payload.Length;
        payload.CopyTo(packet.AsSpan(2));
        packet[^1] = Checksum(packet.AsSpan(0, packet.Length - 1));

        return packet;
    }

    /// <summary>A hardware or firmware version as the board gives it: version high nibble, revision low</summary>
    /// <param name="version">Byte as answered</param>
    /// <returns>Such as "1.3"</returns>
    public static string Version(byte version) => $"{version >> 4}.{version & 0x0F}";
}