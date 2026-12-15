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
//     Defines enumerations of the physical layout of floppy tracks.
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

using System;
using System.Linq;
using System.Text.Json.Serialization;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.Localization;

namespace Aaru.CommonTypes.Enums;

/// <summary>How the bits of a floppy track are encoded. Same values as libaaruformat, stored in images.</summary>
public enum FloppyEncoding : ushort
{
    /// <summary>Not identified, or a track written from sector data only</summary>
    [LocalizedDescription(nameof(UI.FloppyEncoding_Unknown))]
    Unknown = 0,
    /// <summary>FM: IBM 3740 and every other FM format</summary>
    [LocalizedDescription(nameof(UI.FloppyEncoding_Fm))]
    Fm = 1,
    /// <summary>MFM with A1 sync marks: IBM System 34, PC, Atari ST, MSX, PC-98, CP/M…</summary>
    [LocalizedDescription(nameof(UI.FloppyEncoding_Mfm))]
    Mfm = 2,
    /// <summary>MFM cells with the Amiga odd and even sector layout</summary>
    [LocalizedDescription(nameof(UI.FloppyEncoding_AmigaMfm))]
    AmigaMfm = 3,
    /// <summary>Intel MDS M²FM</summary>
    [LocalizedDescription(nameof(UI.FloppyEncoding_M2fmIntel))]
    M2fmIntel = 4,
    /// <summary>DEC RX02: FM headers and M²FM data</summary>
    [LocalizedDescription(nameof(UI.FloppyEncoding_M2fmDec))]
    M2fmDec = 5,
    /// <summary>Apple II 5-and-3 GCR, 13 sectors</summary>
    [LocalizedDescription(nameof(UI.FloppyEncoding_AppleGcr53))]
    AppleGcr53 = 6,
    /// <summary>Apple II 6-and-2 GCR, 16 sectors</summary>
    [LocalizedDescription(nameof(UI.FloppyEncoding_AppleGcr62))]
    AppleGcr62 = 7,
    /// <summary>Apple Sony GCR: Lisa and Macintosh</summary>
    [LocalizedDescription(nameof(UI.FloppyEncoding_SonyGcr))]
    SonyGcr = 8,
    /// <summary>Commodore GCR</summary>
    [LocalizedDescription(nameof(UI.FloppyEncoding_CommodoreGcr))]
    CommodoreGcr = 9,
    /// <summary>Victor 9000 GCR</summary>
    [LocalizedDescription(nameof(UI.FloppyEncoding_VictorGcr))]
    VictorGcr = 10,
    /// <summary>Brother word processor GCR</summary>
    [LocalizedDescription(nameof(UI.FloppyEncoding_BrotherGcr))]
    BrotherGcr = 11,
    /// <summary>E-mu FM</summary>
    [LocalizedDescription(nameof(UI.FloppyEncoding_EmuFm))]
    EmuFm = 12,
    /// <summary>Arburg system tracks</summary>
    [LocalizedDescription(nameof(UI.FloppyEncoding_ArburgSys))]
    ArburgSys = 13,
    /// <summary>Arburg data tracks</summary>
    [LocalizedDescription(nameof(UI.FloppyEncoding_ArburgData))]
    ArburgData = 14,
    /// <summary>Several encodings in one track: each sector has its own</summary>
    [LocalizedDescription(nameof(UI.FloppyEncoding_Mixed))]
    Mixed = 15,
    /// <summary>AED 6200P MFM: an ID field after a C6 mark with missing clocks, data marks C0 to C3</summary>
    [LocalizedDescription(nameof(UI.FloppyEncoding_Aed6200P))]
    Aed6200P = 16,
    /// <summary>Hewlett-Packard 9885 and 9895 M²FM</summary>
    [LocalizedDescription(nameof(UI.FloppyEncoding_M2fmHp))]
    M2fmHp = 17,
    /// <summary>Atari 8-bit single density FM, its sector data recorded inverted</summary>
    [LocalizedDescription(nameof(UI.FloppyEncoding_AtariFm))]
    AtariFm = 18,
    /// <summary>Atari 8-bit double and enhanced density MFM, its sector data recorded inverted</summary>
    [LocalizedDescription(nameof(UI.FloppyEncoding_AtariMfm))]
    AtariMfm = 19
}

/// <summary>Flags of a floppy track. Same values as libaaruformat, stored in images.</summary>
[Flags]
public enum FloppyTrackFlags : ushort
{
    /// <summary>No flags</summary>
    None = 0,
    /// <summary>Every sector of the track is listed: an absent one is missing, not undumped</summary>
    Complete = 0x0001,
    /// <summary>The track has no sectors at all</summary>
    Unformatted = 0x0002,
    /// <summary>Every sector is at its canonical address: none is a twin or in loose overflow</summary>
    Mapped = 0x0004,
    /// <summary>The track is longer than the nominal one</summary>
    LongTrack = 0x0008,
    /// <summary>The sectors are sorted by ID because their physical order is unknown</summary>
    LogicalOrder = 0x0010,
    /// <summary>Sectors are located by sector holes, not by address marks</summary>
    HardSectored = 0x0020,
    /// <summary>
    ///     The sector data is recorded inverted on the medium (Atari 8-bit): the image stores it as the system reads
    ///     it, the checks were computed on the bytes as recorded, and a writer inverts the data again before recording
    ///     it
    /// </summary>
    Inverted = 0x0040
}

/// <summary>Flags of a physical floppy sector. Same values as libaaruformat, stored in images.</summary>
[Flags]
public enum FloppySectorFlags : ushort
{
    /// <summary>No flags</summary>
    None = 0,
    /// <summary>Deleted data address mark</summary>
    DeletedMark = 0x0001,
    /// <summary>The CRC of the ID field is wrong</summary>
    IdCrcError = 0x0002,
    /// <summary>The CRC of the data field is wrong</summary>
    DataCrcError = 0x0004,
    /// <summary>An ID field with no data field after it</summary>
    NoDataField = 0x0008,
    /// <summary>A data field with no ID field before it</summary>
    NoIdField = 0x0010,
    /// <summary>The contents change between reads</summary>
    Weak = 0x0020,
    /// <summary>The cylinder or head of the ID differ from the physical track</summary>
    IdMismatch = 0x0040,
    /// <summary>The encoding's ID has no size code: the one stored is derived</summary>
    NoSizeCode = 0x0080,
    /// <summary>The data field runs through the index</summary>
    DataWrapsIndex = 0x0100
}

/// <summary>Region whose addresses a floppy mapping produces</summary>
public enum FloppyMappingRegion : byte
{
    /// <summary>User sectors, the ones read by sector address</summary>
    User = 0,
    /// <summary>The overflow area after the user sectors</summary>
    Overflow = 1
}

/// <summary>Order in which a floppy mapping numbers its tracks</summary>
public enum FloppyTrackOrder : byte
{
    /// <summary>Cylinder by cylinder, every head of a cylinder before the next one</summary>
    Interleaved = 0,
    /// <summary>Every cylinder of a head before the next head</summary>
    SidesSequential = 1,
    /// <summary>As SidesSequential, but odd heads run from the last cylinder down</summary>
    SidesSerpentine = 2
}

/// <summary>
///     How a floppy mapping matches the ID fields of the sectors it covers: their ID cylinder and head must be their
///     physical track and head, unless a flag says otherwise, as some systems record the same head on both sides or
///     swap them
/// </summary>
[Flags]
public enum FloppyMappingFlags : ushort
{
    /// <summary>ID cylinder and head must be the physical ones</summary>
    None = 0x00,
    /// <summary>The ID cylinder is not checked</summary>
    AnyIdCylinder = 0x01,
    /// <summary>The ID head is not checked</summary>
    AnyIdHead = 0x02,
    /// <summary>
    ///     Every other physical track, from the first, as a 40-track disk read in an 80-track drive: the ID cylinder is
    ///     half the physical track, and the tracks in between are not covered
    /// </summary>
    DoubleStep = 0x04,
    /// <summary>
    ///     The mapping gives addresses to logical sectors that its piece table places in the physical sectors of each
    ///     cylinder: <see cref="Structs.FloppyMapping.SkewTable" /> names that piece table instead of a skew table
    /// </summary>
    Pieces = 0x08,
    /// <summary>
    ///     The mapping cuts logical sectors from a byte stream: the first
    ///     <see cref="Structs.FloppyMapping.StreamBytes" /> of the one stream sector of each track it covers, in
    ///     cylinder order, every head of a cylinder before the next. <see cref="Structs.FloppyMapping.SkewTable" /> is
    ///     the stream's number: the mappings of one number are zones of one stream
    /// </summary>
    Stream = 0x10,
    /// <summary>
    ///     The ID cylinder counts from 1: it is the physical track plus one, or half of it plus one when double stepped
    ///     (Commodore drives number their tracks from 1)
    /// </summary>
    IdCylinderFromOne = 0x20,
    /// <summary>
    ///     The ID cylinder is the logical track number, 2 × cylinder + head, the cylinder being the physical track or
    ///     half of it when double stepped (E-mu Emulator II and SP-1200 number their tracks so); one more with
    ///     <see cref="IdCylinderFromOne" />
    /// </summary>
    IdCylinderIsTrack = 0x40,
    /// <summary>
    ///     The mapping covers the sectors with no ID field of its tracks, and only them, numbered from its first sector
    ///     ID by their order among the track's sectors with no ID field and a data field; their cylinder and head are
    ///     the physical ones (Arburg disks have one block a track and no ID field). It can only be combined with
    ///     <see cref="DoubleStep" />
    /// </summary>
    NoIdFields = 0x80
}

/// <summary>Kind of an entry of a floppy piece table</summary>
public enum FloppyPieceKind : byte
{
    /// <summary>A physical sector holding consecutive logical sectors</summary>
    Sector = 0,
    /// <summary>
    ///     Logical sectors that read the data of others of the same cylinder; they have no physical sector
    /// </summary>
    Alias = 1
}

/// <summary>Kind of address a physical floppy sector has</summary>
public enum FloppyAddressKind : byte
{
    /// <summary>No address: the sector has no data field</summary>
    None = 0,
    /// <summary>A user sector</summary>
    User = 1,
    /// <summary>A sector in the overflow area</summary>
    Overflow = 2,
    /// <summary>A negative sector</summary>
    Negative = 3
}

/// <summary>How a floppy dump steps the head across the tracks</summary>
[JsonConverter(typeof(JsonStringEnumConverter<FloppyStepping>))]
public enum FloppyStepping : byte
{
    /// <summary>
    ///     Every physical track, telling a disk recorded on every other one, as a 40-track disk in an 80-track drive,
    ///     from its sectors
    /// </summary>
    [LocalizedDescription(nameof(UI.FloppyStepping_Auto))]
    Auto = 0,
    /// <summary>Every physical track, without looking for a disk recorded on every other one</summary>
    [LocalizedDescription(nameof(UI.FloppyStepping_Single))]
    Single = 1,
    /// <summary>Every other physical track, from the first: a 40-track disk read in an 80-track drive</summary>
    [LocalizedDescription(nameof(UI.FloppyStepping_Double))]
    Double = 2
}

/// <summary>Level a floppy dump drives the density line at</summary>
[JsonConverter(typeof(JsonStringEnumConverter<FloppyDensityLine>))]
public enum FloppyDensityLine : byte
{
    /// <summary>Chosen from reads of the disk at both levels</summary>
    [LocalizedDescription(nameof(UI.FloppyDensityLine_Auto))]
    Auto = 0,
    /// <summary>Low, as for double density media on PC drives</summary>
    [LocalizedDescription(nameof(UI.FloppyDensityLine_Low))]
    Low = 1,
    /// <summary>High, as for high density media on PC drives</summary>
    [LocalizedDescription(nameof(UI.FloppyDensityLine_High))]
    High = 2
}

/// <summary>When a floppy dump has the board send flux in Ma'at's packed encoding, which only Ma'at has</summary>
[JsonConverter(typeof(JsonStringEnumConverter<FloppyFluxPacking>))]
public enum FloppyFluxPacking : byte
{
    /// <summary>Once flux comes faster than the board can send it in the standard encoding</summary>
    [LocalizedDescription(nameof(UI.FloppyFluxPacking_Auto))]
    Auto = 0,
    /// <summary>From the first read</summary>
    [LocalizedDescription(nameof(UI.FloppyFluxPacking_On))]
    On = 1,
    /// <summary>Never: a track whose flux comes too fast is not read</summary>
    [LocalizedDescription(nameof(UI.FloppyFluxPacking_Off))]
    Off = 2
}

/// <summary>
///     Size of a floppy drive, which it can not report itself: the user says it. Values are those AaruFormat stores, by
///     size; once released they are stable, and new ones are added at the end.
/// </summary>
public enum FloppyDriveType : byte
{
    /// <summary>Not a floppy drive, or its size is not known</summary>
    Unknown = 0,
    /// <summary>2" drive, as Zenith's Minisport has</summary>
    TwoInch = 1,
    /// <summary>2.5" drive, as Sharp's pocket computers have</summary>
    TwoAndHalfInch = 2,
    /// <summary>3" drive</summary>
    ThreeInch = 3,
    /// <summary>3.25" drive, as Tabor's and Dysan's were</summary>
    ThreeAndQuarterInch = 4,
    /// <summary>3.5" drive</summary>
    ThreeAndHalfInch = 5,
    /// <summary>4" drive</summary>
    FourInch = 6,
    /// <summary>5.25" drive</summary>
    FiveAndQuarterInch = 7,
    /// <summary>8" drive</summary>
    EightInch = 8
}

/// <summary>Helpers of <see cref="FloppyDriveType" /></summary>
public static class FloppyDriveTypeExtensions
{
    /// <summary>The size of a floppy drive, in inches</summary>
    /// <param name="type">Drive type</param>
    /// <returns>Its size, such as 3.5; empty if not known</returns>
    public static string Inches(this FloppyDriveType type) => type switch
                                                               {
                                                                   FloppyDriveType.TwoInch             => "2",
                                                                   FloppyDriveType.TwoAndHalfInch      => "2.5",
                                                                   FloppyDriveType.ThreeInch           => "3",
                                                                   FloppyDriveType.ThreeAndQuarterInch => "3.25",
                                                                   FloppyDriveType.ThreeAndHalfInch    => "3.5",
                                                                   FloppyDriveType.FourInch            => "4",
                                                                   FloppyDriveType.FiveAndQuarterInch  => "5.25",
                                                                   FloppyDriveType.EightInch           => "8",
                                                                   _                                   => ""
                                                               };

    /// <summary>Height of the disks of the sizes known by it, in millimetres, as standards give it</summary>
    static double? Height(FloppyDriveType type) => type switch
                                                   {
                                                       FloppyDriveType.ThreeAndHalfInch   => 94,
                                                       FloppyDriveType.FiveAndQuarterInch => 133.3,
                                                       FloppyDriveType.EightInch          => 203.2,
                                                       _                                  => null
                                                   };

    /// <summary>
    ///     Whether a drive of this size can read disks of a media type: by the disk's height when it is known. A drive
    ///     of unknown size reads any, and one of a size with no known height any that is not 3.5", 5.25" or 8".
    /// </summary>
    /// <param name="type">Drive type</param>
    /// <param name="mediaType">Media type</param>
    /// <returns><c>true</c> if the disk fits the drive</returns>
    public static bool Fits(this FloppyDriveType type, MediaType mediaType)
    {
        if(type == FloppyDriveType.Unknown) return true;

        double? mediaHeight = Dimensions.FromMediaType(mediaType)?.Height;

        if(Height(type) is { } height) return mediaHeight is { } h && Math.Abs(h - height) < 1;

        // Sizes with no known height: anything but the sizes that have one
        return mediaHeight is not (94 or 133.3 or 203.2);
    }
}

/// <summary>
///     Family of machines a floppy media type is of, to tell it from the filesystem on the disk: several machines use
///     one geometry, and Aaru's known geometries name one media type for it
/// </summary>
public enum FloppyPlatform : byte
{
    /// <summary>A standard's media type, of no one machine (ECMA, IBM)</summary>
    Generic,
    /// <summary>IBM PC and compatibles, MS-DOS and its extended formats</summary>
    IbmPc,
    /// <summary>Acorn</summary>
    Acorn,
    /// <summary>Atari</summary>
    Atari,
    /// <summary>Commodore 8-bit machines</summary>
    Commodore,
    /// <summary>Commodore Amiga</summary>
    Amiga,
    /// <summary>Apple</summary>
    Apple,
    /// <summary>NEC PC-98</summary>
    Nec,
    /// <summary>Sharp</summary>
    Sharp,
    /// <summary>Digital Equipment Corporation</summary>
    Dec,
    /// <summary>Thomson TO and MO</summary>
    Thomson,
    /// <summary>Sinclair ZX Spectrum (TR-DOS)</summary>
    Sinclair,
    /// <summary>Tandy TRS-80</summary>
    Tandy,
    /// <summary>Hewlett-Packard</summary>
    Hp,
    /// <summary>Amstrad CPC and PCW, and the ZX Spectrum +3, on 3" Compact Floppies</summary>
    Amstrad,
    /// <summary>Kaypro</summary>
    Kaypro,
    /// <summary>Osborne</summary>
    Osborne,
    /// <summary>Coleco Adam</summary>
    Coleco,
    /// <summary>E-mu Systems samplers (Emulator, Emulator II, SP-1200)</summary>
    Emu,
    /// <summary>Arburg injection moulding machine controllers</summary>
    Arburg
}

/// <summary>Helpers of <see cref="FloppyPlatform" /></summary>
public static class FloppyPlatformExtensions
{
    /// <summary>
    ///     The family of machines a floppy media type is of, from the family its names begin with; <c>null</c> for one
    ///     of no known family
    /// </summary>
    /// <param name="type">Media type</param>
    /// <returns>Its family of machines</returns>
    public static FloppyPlatform? Platform(this MediaType type)
    {
        // A value can have several names, as a standard's and a machine's: the machine's tells more
        FloppyPlatform?[] platforms = Enum.GetNames<MediaType>()
                                          .Where(name => Enum.Parse<MediaType>(name) == type)
                                          .Select(PlatformOf)
                                          .Where(static p => p is not null)
                                          .ToArray();

        return platforms.FirstOrDefault(static p => p != FloppyPlatform.Generic) ?? platforms.FirstOrDefault();
    }

    /// <summary>The family of machines a media type's name begins with</summary>
    static FloppyPlatform? PlatformOf(string name)
    {
        if(name.StartsWith("CBM_AMIGA", StringComparison.Ordinal)) return FloppyPlatform.Amiga;

        if(name.StartsWith("CBM_", StringComparison.Ordinal)) return FloppyPlatform.Commodore;

        if(name.StartsWith("ACORN_", StringComparison.Ordinal)) return FloppyPlatform.Acorn;

        if(name.StartsWith("ATARI_", StringComparison.Ordinal)) return FloppyPlatform.Atari;

        if(name.StartsWith("NEC_", StringComparison.Ordinal)) return FloppyPlatform.Nec;

        if(name.StartsWith("SHARP_", StringComparison.Ordinal)) return FloppyPlatform.Sharp;

        if(name.StartsWith("Apple", StringComparison.Ordinal)) return FloppyPlatform.Apple;

        if(name.StartsWith("RX", StringComparison.Ordinal)) return FloppyPlatform.Dec;

        if(name.StartsWith("THOMSON_", StringComparison.Ordinal)) return FloppyPlatform.Thomson;

        if(name.StartsWith("TRDOS_", StringComparison.Ordinal)) return FloppyPlatform.Sinclair;

        if(name.StartsWith("TRS80_", StringComparison.Ordinal)) return FloppyPlatform.Tandy;

        if(name.StartsWith("HP_", StringComparison.Ordinal)) return FloppyPlatform.Hp;

        if(name.StartsWith("KAYPRO_", StringComparison.Ordinal)) return FloppyPlatform.Kaypro;

        if(name.StartsWith("OSBORNE_", StringComparison.Ordinal)) return FloppyPlatform.Osborne;

        if(name.StartsWith("ADAM_", StringComparison.Ordinal)) return FloppyPlatform.Coleco;

        if(name.StartsWith("EMU_", StringComparison.Ordinal)) return FloppyPlatform.Emu;

        if(name.StartsWith("ARBURG_", StringComparison.Ordinal)) return FloppyPlatform.Arburg;

        if(name == nameof(MediaType.CompactFloppy)) return FloppyPlatform.Amstrad;

        if(name.StartsWith("DOS_",     StringComparison.Ordinal) || name.StartsWith("DMF", StringComparison.Ordinal) ||
           name.StartsWith("XDF",      StringComparison.Ordinal) ||
           name.StartsWith("FDFORMAT", StringComparison.Ordinal))
            return FloppyPlatform.IbmPc;

        if(name.StartsWith("ECMA_", StringComparison.Ordinal) || name.StartsWith("IBM", StringComparison.Ordinal))
            return FloppyPlatform.Generic;

        return null;
    }
}

/// <summary>Helpers of <see cref="FloppyEncoding" /></summary>
public static class FloppyEncodingExtensions
{
    /// <summary>Whether an encoding records the sector data inverted on the medium, as Atari 8-bit drives do</summary>
    /// <param name="encoding">Floppy encoding</param>
    /// <returns><c>true</c> if its tracks get the <see cref="FloppyTrackFlags.Inverted" /> flag</returns>
    public static bool RecordsInverted(this FloppyEncoding encoding) =>
        encoding is FloppyEncoding.AtariFm or FloppyEncoding.AtariMfm;

    /// <summary>Gets the coarse encoding <see cref="Geometry" /> keys its known geometries by</summary>
    /// <param name="encoding">Floppy encoding</param>
    /// <returns>The media encoding</returns>
    public static MediaEncoding ToMediaEncoding(this FloppyEncoding encoding)
    {
        return encoding switch
               {
                   FloppyEncoding.Fm or FloppyEncoding.EmuFm or FloppyEncoding.AtariFm          => MediaEncoding.FM,
                   FloppyEncoding.Mfm or FloppyEncoding.AmigaMfm or FloppyEncoding.Aed6200P or
                       FloppyEncoding.AtariMfm => MediaEncoding.MFM,
                   FloppyEncoding.M2fmIntel or FloppyEncoding.M2fmDec or FloppyEncoding.M2fmHp  => MediaEncoding.M2FM,
                   FloppyEncoding.AppleGcr53 or FloppyEncoding.AppleGcr62 or FloppyEncoding.SonyGcr => MediaEncoding.AppleGCR,
                   FloppyEncoding.CommodoreGcr                                                  => MediaEncoding.CommodoreGCR,
                   FloppyEncoding.ArburgData or FloppyEncoding.ArburgSys                        => MediaEncoding.Arburg,
                   _                                                                            => MediaEncoding.Unknown
               };
    }
}