// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Enums.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru Remote.
//
// --[ Description ] ----------------------------------------------------------
//
//     Enumerations for the Aaru Remote protocol.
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
using System.Diagnostics.CodeAnalysis;

namespace Aaru.Devices.Remote;

/// <summary>Packet type enumeration</summary>
public enum AaruPacketType : sbyte
{
#pragma warning disable 1591
    Nop                       = -1,
    Hello                     = 1,
    CommandListDevices        = 2,
    ResponseListDevices       = 3,
    CommandOpen               = 4,
    CommandScsi               = 5,
    ResponseScsi              = 6,
    CommandAtaChs             = 7,
    ResponseAtaChs            = 8,
    CommandAtaLba28           = 9,
    ResponseAtaLba28          = 10,
    CommandAtaLba48           = 11,
    ResponseAtaLba48          = 12,
    CommandSdhci              = 13,
    ResponseSdhci             = 14,
    CommandGetType            = 15,
    ResponseGetType           = 16,
    CommandGetSdhciRegisters  = 17,
    ResponseGetSdhciRegisters = 18,
    CommandGetUsbData         = 19,
    ResponseGetUsbData        = 20,
    CommandGetFireWireData    = 21,
    ResponseGetFireWireData   = 22,
    CommandGetPcmciaData      = 23,
    ResponseGetPcmciaData     = 24,
    CommandCloseDevice        = 25,
    CommandAmIRoot            = 26,
    ResponseAmIRoot           = 27,
    MultiCommandSdhci         = 28,
    ResponseMultiSdhci        = 29,
    CommandReOpenDevice       = 30,
    CommandOsRead             = 31,
    ResponseOsRead            = 32,
#pragma warning restore 1591
    /// <summary>Lists the floppy boards attached to the remote (protocol 3)</summary>
    CommandListFloppyBoards = 33,
    /// <summary>The floppy boards attached to the remote (protocol 3)</summary>
    ResponseListFloppyBoards = 34,
    /// <summary>Opens a floppy board, answered by <see cref="ResponseFloppyInfo" /> (protocol 3)</summary>
    CommandFloppyOpen = 35,
    /// <summary>A simple operation on the open floppy board (protocol 3)</summary>
    CommandFloppy = 36,
    /// <summary>Answer to <see cref="CommandFloppy" /> (protocol 3)</summary>
    ResponseFloppy = 37,
    /// <summary>The floppy board just opened (protocol 3)</summary>
    ResponseFloppyInfo = 38,

    // 39 is reserved: it was a request for the board's information, dropped from the design

    /// <summary>Reads flux from the open floppy board (protocol 3)</summary>
    CommandFloppyReadFlux = 40,
    /// <summary>How far a flux read has come, sent before its final answer (protocol 3)</summary>
    ResponseFloppyReadFluxProgress = 41,
    /// <summary>Final answer to <see cref="CommandFloppyReadFlux" />, with the flux (protocol 3)</summary>
    ResponseFloppyReadFlux = 42,
    /// <summary>Identifies the chip of a KryoFlux board in its boot ROM, without writing to it (protocol 3)</summary>
    CommandFloppyIdentifyBootRom = 43,
    /// <summary>Answer to <see cref="CommandFloppyIdentifyBootRom" /> (protocol 3)</summary>
    ResponseFloppyIdentifyBootRom = 44,
    /// <summary>Uploads firmware into a KryoFlux board in its boot ROM and opens it (protocol 3)</summary>
    CommandFloppyUploadFirmware = 45,
    /// <summary>Answer to <see cref="CommandFloppyUploadFirmware" />, with the board now (protocol 3)</summary>
    ResponseFloppyUploadFirmware = 46
}

/// <summary>Reasons for non-data request or response</summary>
[SuppressMessage("ReSharper", "UnusedMember.Global")]
public enum AaruNopReason : byte
{
    /// <summary>Request or response has arrived unexpectedly</summary>
    OutOfOrder = 0,
    /// <summary>Packet or version of packet is not implemented</summary>
    NotImplemented = 1,
    /// <summary>Unknown or non-recognized packet</summary>
    NotRecognized = 2,
    /// <summary>Error trying to get list of devices</summary>
    ErrorListDevices = 3,
    /// <summary>Device opened correctly</summary>
    OpenOk = 4,
    /// <summary>An error occurred opening the device</summary>
    OpenError = 5,
    /// <summary>Device re-opened correctly</summary>
    ReOpenOk = 6,
    /// <summary>An error occurred closing the device</summary>
    CloseError = 7
}

/// <summary>Simple operations on a remote floppy board, sent in <see cref="AaruPacketType.CommandFloppy" /></summary>
public enum AaruFloppyOperation : byte
{
    /// <summary>Closes the board and ends the floppy session</summary>
    Close = 1,
    /// <summary>Frequency the board samples flux at, in hertz, in <c>value0</c></summary>
    GetSampleFrequency = 2,
    /// <summary>Sets the floppy bus type, in <c>arg0</c></summary>
    SetBusType = 3,
    /// <summary>Selects the drive in <c>unit</c></summary>
    Select = 4,
    /// <summary>Deselects every drive</summary>
    Deselect = 5,
    /// <summary>Turns the motor of the drive in <c>unit</c> on or off, by <c>arg0</c></summary>
    Motor = 6,
    /// <summary>Moves the head to the cylinder in <c>arg2</c></summary>
    Seek = 7,
    /// <summary>Selects the head in <c>arg0</c></summary>
    Head = 8,
    /// <summary>Drives the cable pin in <c>arg0</c> to the level in <c>arg1</c></summary>
    SetPin = 9,
    /// <summary>Reads the cable pin in <c>arg0</c>, its level in <c>value0</c></summary>
    GetPin = 10,
    /// <summary>Overruns of the last flux read, in <c>value0</c></summary>
    GetOverruns = 11,
    /// <summary>Brings the board back to waiting for a command</summary>
    Resynchronise = 12,
    /// <summary>Chooses the flux encoding: <c>arg0</c> 1 for packed, <c>arg1</c> width, <c>arg2</c> base</summary>
    SetFluxEncoding = 13,
    /// <summary>State of a drive: flags in <c>value0</c>, cylinder in <c>value1</c></summary>
    GetDriveState = 14,
    /// <summary>Sends Ma'at back to the boot ROM</summary>
    ReleaseFirmware = 15
}

/// <summary>Kinds of remote floppy board</summary>
public enum AaruFloppyBoardType : byte
{
    /// <summary>Any board, when opening; unknown otherwise</summary>
    Any = 0,
    /// <summary>A KryoFlux board</summary>
    KryoFlux = 1,
    /// <summary>A Greaseweazle</summary>
    Greaseweazle = 2,
    /// <summary>A SuperCard Pro</summary>
    SuperCardPro = 3
}

/// <summary>What a remote floppy board is doing, as the server tells it</summary>
public enum AaruFloppyBoardState : byte
{
    /// <summary>Unknown</summary>
    Unknown = 0,
    /// <summary>Ready to be used</summary>
    Ready = 1,
    /// <summary>A KryoFlux board in its SAM-BA boot ROM, Ma'at can be uploaded</summary>
    BootRom = 2,
    /// <summary>A KryoFlux board running its official firmware, it must be reset</summary>
    OfficialFirmware = 3,
    /// <summary>A KryoFlux boot ROM another driver holds</summary>
    HeldByDriver = 4,
    /// <summary>A Greaseweazle in its bootloader</summary>
    Bootloader = 5,
    /// <summary>The board could not be opened or does not answer</summary>
    NotAnswering = 6,
    /// <summary>A Greaseweazle whose firmware is too old for the server to drive</summary>
    FirmwareUnsupported = 7
}

/// <summary>What a remote floppy board can do</summary>
[Flags]
public enum AaruFloppyCapabilities : ushort
{
    /// <summary>Nothing listed</summary>
    None = 0,
    /// <summary>Ma'at's packed flux encoding</summary>
    PackedEncoding = 1 << 0,
    /// <summary>Flux reads limited by ticks</summary>
    ReadByTicks = 1 << 1,
    /// <summary>A control channel that aborts a read</summary>
    ControlChannel = 1 << 2,
    /// <summary>Counts the overruns of a read</summary>
    OverrunCount = 1 << 3,
    /// <summary>Tells the drive state itself</summary>
    DriveState = 1 << 4,
    /// <summary>The Shugart bus</summary>
    ShugartBus = 1 << 5,
    /// <summary>Firmware can be uploaded into it</summary>
    FirmwareUpload = 1 << 6,
    /// <summary>Its firmware can be released back to the boot ROM</summary>
    FirmwareRelease = 1 << 7
}

/// <summary>Encodings of flux intervals on the wire</summary>
public enum AaruFloppyFluxEncoding : byte
{
    /// <summary>Each interval as a little-endian 32-bit number</summary>
    Raw32 = 0,
    /// <summary>Each interval in 1, 2 or 5 bytes</summary>
    Var = 1
}

/// <summary>Firmware that can be uploaded into a remote floppy board</summary>
public enum AaruFloppyFirmware : byte
{
    /// <summary>Ma'at, for a KryoFlux board</summary>
    Maat = 1
}

/// <summary>Where a remote firmware upload failed</summary>
public enum AaruFloppyUploadStage : byte
{
    /// <summary>It did not fail</summary>
    None = 0,
    /// <summary>Checking the request and the chip</summary>
    Checks = 1,
    /// <summary>Starting SAM-BA</summary>
    SamBaStart = 2,
    /// <summary>Sending the image</summary>
    Send = 3,
    /// <summary>Reading the image back</summary>
    Verify = 4,
    /// <summary>Starting the image</summary>
    Go = 5,
    /// <summary>Waiting for the board to come back</summary>
    ReEnumeration = 6,
    /// <summary>Opening the board</summary>
    Open = 7,
    /// <summary>Asking the board what it is</summary>
    Query = 8
}

/// <summary>State of a drive, as <see cref="AaruFloppyOperation.GetDriveState" /> answers it</summary>
[Flags]
public enum AaruFloppyDriveState : uint
{
    /// <summary>Nothing known</summary>
    None = 0,
    /// <summary>The cylinder is known</summary>
    CylinderKnown = 1 << 0,
    /// <summary>The motor is on</summary>
    MotorOn = 1 << 1,
    /// <summary>The drive is selected</summary>
    Selected = 1 << 2
}