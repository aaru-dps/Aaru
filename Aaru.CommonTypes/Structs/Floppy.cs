// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Floppy.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Defines structures of the physical layout of floppy tracks.
//
// --[ License ] --------------------------------------------------------------
//
//     Permission is hereby granted, free of charge, to any person obtaining a
//     copy of this software and associated documentation files (the
//     "Software"), to deal in the Software without restriction, including
//     without limitation the rights to use, copy, modify, merge, publish,
//     distribute, sublicense, and/or sell copies of the Software, and to
//     permit persons to whom the Software is furnished to do so, subject to
//     the following conditions:
//
//     The above copyright notice and this permission notice shall be included
//     in all copies or substantial portions of the Software.
//
//     THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS
//     OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF
//     MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT.
//     IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY
//     CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT,
//     TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE
//     SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using Aaru.CommonTypes.Enums;

namespace Aaru.CommonTypes.Structs;

/// <summary>
///     An address mapping: gives the sectors of a range of tracks and heads fixed addresses, among the user sectors or
///     in the overflow area. Laid out as libaaruformat's TrackLayoutMapping (32 bytes), so it is passed to it as is.
/// </summary>
/// <remarks>
///     <para>
///         ordinal = Interleaved: (track - FirstCylinder) * heads + (head - FirstHead); SidesSequential:
///         (head - FirstHead) * cylinders + (track - FirstCylinder); SidesSerpentine: as SidesSequential, but odd heads
///         count from LastCylinder down.
///     </para>
///     <para>address = FirstLba + ordinal * SectorsPerTrack + position(sector ID - FirstSectorId)</para>
///     <para>position(n) is n, or entry n of the mapping's <see cref="SkewTable" />.</para>
///     <para>In the overflow region the address is relative to the overflow area, after the user sectors.</para>
/// </remarks>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
[SuppressMessage("ReSharper", "PrivateFieldCanBeConvertedToLocalVariable")]
public struct FloppyMapping
{
    /// <summary>First address, relative to the region</summary>
    public ulong FirstLba;
    /// <summary>Bytes of user data of each sector</summary>
    public uint SectorSize;
    /// <summary>First physical track covered</summary>
    public ushort FirstCylinder;
    /// <summary>Last physical track covered</summary>
    public ushort LastCylinder;
    /// <summary>First head covered</summary>
    public byte FirstHead;
    /// <summary>Last head covered</summary>
    public byte LastHead;
    /// <summary>Sector IDs per track</summary>
    public ushort SectorsPerTrack;
    /// <summary>Sector ID of the first sector: 1 for IBM, 0 for Apple and Amiga, or any other</summary>
    public ushort FirstSectorId;
    /// <summary>Region of the addresses</summary>
    public FloppyMappingRegion Region;
    /// <summary>Order in which the tracks are numbered</summary>
    public FloppyTrackOrder Order;
    /// <summary>Expected size code (N) of the sectors</summary>
    public byte SizeCode;
    /// <summary>
    ///     Sector skew table (from 1) giving each sector ID its position in the track, for soft-interleaved formats; 0
    ///     for none
    /// </summary>
    public byte SkewTable;
    /// <summary>ID fields of the sectors the mapping does not check</summary>
    public FloppyMappingFlags Flags;
    byte _reserved2;
    byte _reserved3;
    byte _reserved4;
    byte _reserved5;
    byte _reserved6;
}

/// <summary>A physical floppy track. Laid out as libaaruformat's FloppyTrackInfo (24 bytes).</summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
[SuppressMessage("ReSharper", "PrivateFieldCanBeConvertedToLocalVariable")]
public struct FloppyTrackInfo
{
    /// <summary>Physical head</summary>
    public uint Head;
    /// <summary>Physical track (cylinder, or whole step)</summary>
    public ushort Track;
    /// <summary>Quarter or half step, 0 normally</summary>
    public byte SubTrack;
    byte _reserved0;
    /// <summary>Encoding of the track</summary>
    public FloppyEncoding Encoding;
    /// <summary>Flags of the track</summary>
    public FloppyTrackFlags Flags;
    /// <summary>Number of sectors; ignored when writing</summary>
    public ushort SectorCount;
    /// <summary>Controller data rate in kbit/s (FM single density 125, MFM double density 250…), 0 if unknown</summary>
    public ushort DataRateKbps;
    /// <summary>Rotation speed, 0 if unknown</summary>
    public ushort Rpm;
    ushort _reserved1;
    uint   _reserved2;
}

/// <summary>
///     A physical sector of a floppy track: its ID field as recorded, flags, address and data. Laid out as
///     libaaruformat's FloppySectorInfo (48 bytes).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
[SuppressMessage("ReSharper", "PrivateFieldCanBeConvertedToLocalVariable")]
public struct FloppySectorInfo
{
    /// <summary>Address to read the sector by (overflow ones after the user sectors); set when reading</summary>
    public ulong SectorAddress;
    /// <summary>Bytes of data (long length for long reads and writes), 0 if none</summary>
    public uint Length;
    /// <summary>Offset of the sector's data in a whole track's buffer</summary>
    public uint Offset;
    /// <summary>ID field, in cells from the index of the track's bitstream, 0 if unknown</summary>
    public uint BitOffset;
    /// <summary>Data field, in cells from the index of the track's bitstream, 0 if unknown</summary>
    public uint DataBitOffset;
    /// <summary>0 for the sector itself, n for twin #n of its address; set when reading</summary>
    public uint TwinIndex;
    /// <summary>Cylinder of the ID field, as recorded</summary>
    public ushort IdCylinder;
    /// <summary>Sector number (R) of the ID field, as recorded</summary>
    public ushort IdSector;
    /// <summary>Flags of the sector</summary>
    public FloppySectorFlags Flags;
    /// <summary>Encoding of the sector, <see cref="FloppyEncoding.Unknown" /> for the track's</summary>
    public FloppyEncoding Encoding;
    /// <summary>Head of the ID field, as recorded</summary>
    public byte IdHead;
    /// <summary>Size code (N) of the ID field, as recorded</summary>
    public byte IdSizeCode;
    /// <summary>Extra ID byte of the encoding (Apple Sony GCR format byte, Amiga format byte), else 0</summary>
    public byte IdFormat;
    /// <summary>Status of the sector's data</summary>
    public SectorStatus Status;
    /// <summary>Kind of address; set when reading</summary>
    public FloppyAddressKind AddressKind;
    byte _reserved0;
    /// <summary>
    ///     Bytes of the data, from its start, that are on the medium; 0 if all of them are. A data field longer than
    ///     the track runs past the index into the start of the track: its bytes from there on are not the sector's.
    /// </summary>
    public ushort DataOnMedium;
    byte _reserved1;
    byte _reserved2;
    byte _reserved3;
    byte _reserved4;
}