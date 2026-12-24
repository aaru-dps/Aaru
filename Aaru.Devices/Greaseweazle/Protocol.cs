// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Protocol.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Greaseweazle protocol.
//
// --[ Description ] ----------------------------------------------------------
//
//     Commands, answers and structures of the Greaseweazle protocol, which Ma'at speaks.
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

using System.Runtime.InteropServices;

namespace Aaru.Devices.Greaseweazle;

/// <summary>Commands of the Greaseweazle protocol</summary>
public enum Command : byte
{
    /// <summary>Information about the firmware, its bandwidth or a drive</summary>
    GetInfo = 0,
    /// <summary>Moves the head to a cylinder</summary>
    Seek = 2,
    /// <summary>Selects the head</summary>
    Head = 3,
    /// <summary>Sets timing parameters</summary>
    SetParams = 4,
    /// <summary>Gets timing parameters</summary>
    GetParams = 5,
    /// <summary>Turns a drive's motor on or off</summary>
    Motor = 6,
    /// <summary>Reads flux</summary>
    ReadFlux = 7,
    /// <summary>Status of the last flux read</summary>
    GetFluxStatus = 9,
    /// <summary>Switches between the bootloader and the main firmware</summary>
    SwitchFirmwareMode = 11,
    /// <summary>Selects a drive</summary>
    Select = 12,
    /// <summary>Deselects the drive</summary>
    Deselect = 13,
    /// <summary>Sets the floppy bus type</summary>
    SetBusType = 14,
    /// <summary>Drives a pin of the floppy cable</summary>
    SetPin = 15,
    /// <summary>Returns the device to its state at power-up</summary>
    Reset = 16,
    /// <summary>Sends bytes for a bandwidth test</summary>
    SourceBytes = 18,
    /// <summary>Takes bytes for a bandwidth test</summary>
    SinkBytes = 19,
    /// <summary>Reads a pin of the floppy cable</summary>
    GetPin = 20,
    /// <summary>Steps the head without the click some drives make at cylinder 0</summary>
    NoClickStep = 22,
    /// <summary>Ma'at extension: chooses the encoding of flux on the wire</summary>
    MaatSetFluxEncoding = 0xF0
}

/// <summary>Answers of the Greaseweazle protocol</summary>
public enum Ack : byte
{
    /// <summary>Done</summary>
    Okay = 0,
    /// <summary>Unknown command or bad arguments</summary>
    BadCommand = 1,
    /// <summary>No index pulse</summary>
    NoIndex = 2,
    /// <summary>Track 0 not found</summary>
    NoTrack0 = 3,
    /// <summary>Flux came faster than it could be sent: the read must be repeated</summary>
    FluxOverflow = 4,
    /// <summary>Flux to write did not come fast enough</summary>
    FluxUnderflow = 5,
    /// <summary>Write protected, or writing refused</summary>
    WriteProtected = 6,
    /// <summary>No drive selected</summary>
    NoUnit = 7,
    /// <summary>No bus type set</summary>
    NoBus = 8,
    /// <summary>No such drive on the bus</summary>
    BadUnit = 9,
    /// <summary>No such pin</summary>
    BadPin = 10,
    /// <summary>No such cylinder</summary>
    BadCylinder = 11,
    /// <summary>Out of memory</summary>
    OutOfSram = 12,
    /// <summary>Out of flash</summary>
    OutOfFlash = 13
}

/// <summary>Floppy bus types</summary>
public enum BusType : byte
{
    /// <summary>None: every drive deselected</summary>
    None = 0,
    /// <summary>PC cable: drives 0 and 1, each with its own motor line</summary>
    IbmPc = 1,
    /// <summary>Straight cable: drives 0 to 2 by their jumpers, one shared motor line</summary>
    Shugart = 2
}

/// <summary>Pins of the floppy cable that can be read</summary>
public static class Pins
{
    /// <summary>Density select: what its level does depends on the drive</summary>
    public const byte DENSITY = 2;
    /// <summary>/INDEX, low during an index pulse</summary>
    public const byte INDEX = 8;
    /// <summary>/TRK00, low with the head at track 0</summary>
    public const byte TRACK0 = 26;
    /// <summary>/WPT, low with the disk write protected</summary>
    public const byte WRITE_PROTECT = 28;
    /// <summary>READY or disk change, depending on the drive</summary>
    public const byte READY = 34;
}

/// <summary>GET_INFO indexes</summary>
public enum InfoIndex : byte
{
    /// <summary>The firmware</summary>
    Firmware = 0,
    /// <summary>Bandwidth of the last transfer</summary>
    Bandwidth = 1,
    /// <summary>The selected drive</summary>
    CurrentDrive = 7,
    /// <summary>Drive 0</summary>
    Drive0 = 8,
    /// <summary>Drive 1</summary>
    Drive1 = 9,
    /// <summary>Ma'at's extensions</summary>
    MaatExtensions = 0xF0
}

/// <summary>What the firmware says of itself: GET_INFO index 0, 32 bytes</summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct FirmwareInfo
{
    /// <summary>Major version</summary>
    public byte Major;
    /// <summary>Minor version</summary>
    public byte Minor;
    /// <summary>1 for the main firmware, 0 for the bootloader</summary>
    public byte IsMainFirmware;
    /// <summary>Highest Greaseweazle command it knows</summary>
    public byte MaxCommand;
    /// <summary>Frequency flux is sampled at, in hertz</summary>
    public uint SampleFrequency;
    /// <summary>Hardware model: 9 is Ma'at</summary>
    public byte HardwareModel;
    /// <summary>Hardware submodel</summary>
    public byte HardwareSubmodel;
    /// <summary>USB speed: 0 full speed, 1 high speed</summary>
    public byte UsbSpeed;
    /// <summary>Microcontroller</summary>
    public byte McuId;
    /// <summary>Microcontroller clock, in megahertz</summary>
    public ushort McuMhz;
    /// <summary>Microcontroller memory, in KiB</summary>
    public ushort McuSramKb;
    /// <summary>Flux buffer, in KiB</summary>
    public ushort UsbBufferKb;
}

/// <summary>What Ma'at's extensions are: GET_INFO index 0xF0, 32 bytes</summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct MaatExtensions
{
    /// <summary>"MAAT", little-endian</summary>
    public uint Magic;
    /// <summary>Version of the extensions</summary>
    public byte Version;
    /// <summary>Reserved</summary>
    public byte Reserved0;
    /// <summary>Bit 0: the packed flux encoding</summary>
    public ushort Features;
    /// <summary>Bit n set: code width n of the packed encoding</summary>
    public byte PackedWidths;
    /// <summary>Reserved</summary>
    public byte Reserved1;
    /// <summary>Largest base of the packed encoding</summary>
    public ushort MaxBase;
    /// <summary>Encoding in use: 0 standard, 1 packed</summary>
    public byte Encoding;
    /// <summary>Code width in use</summary>
    public byte Width;
    /// <summary>Base in use</summary>
    public ushort Base;
}