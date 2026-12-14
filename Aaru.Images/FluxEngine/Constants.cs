// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Constants.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains constants for FluxEngine flux files.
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

namespace Aaru.Images;

public sealed partial class FluxEngine
{
    /// <summary>
    ///     Duration of a FluxEngine tick, in picoseconds. FluxEngine counts at 12 MHz, 83 333⅓ ps, that is not a whole
    ///     number of picoseconds: a capture at this resolution is taken as 12 MHz ticks, one for one.
    /// </summary>
    const ulong TICK_RESOLUTION = 83333;
    /// <summary>FluxEngine ticks per second</summary>
    const ulong TICK_FREQUENCY = 12000000;
    /// <summary>Picoseconds per second</summary>
    const ulong PICOSECONDS = 1000000000000;

    /// <summary>"Flux", the value of the magic field of an FL2 file</summary>
    const uint FL2_MAGIC = 0x466C7578;
    /// <summary>FL2 version this plugin writes</summary>
    const uint FL2_VERSION = 2;

    /// <summary>Field numbers of <c>FluxFileProto</c></summary>
    const int FIELD_MAGIC = 1;
    const int FIELD_VERSION              = 2;
    const int FIELD_TRACK                = 3;
    const int FIELD_ROTATIONAL_PERIOD_MS = 4;
    const int FIELD_DRIVE_TYPE           = 6;
    const int FIELD_FORMAT_TYPE          = 7;

    /// <summary>Field numbers of <c>TrackFluxProto</c></summary>
    const int FIELD_TRACK_TRACK = 1;
    const int FIELD_TRACK_HEAD = 2;
    const int FIELD_TRACK_FLUX = 3;

    /// <summary>Protocol buffer wire types</summary>
    const int WIRE_VARINT = 0;
    const int WIRE_FIXED64          = 1;
    const int WIRE_LENGTH_DELIMITED = 2;
    const int WIRE_FIXED32          = 5;

    /// <summary>Six-bit bytecode: the byte ends at a transition</summary>
    const byte BIT_PULSE = 0x80;
    /// <summary>Six-bit bytecode: the byte ends at an index pulse</summary>
    const byte BIT_INDEX = 0x40;
    /// <summary>Six-bit bytecode: ticks the byte adds</summary>
    const byte TICKS_MASK = 0x3F;
    /// <summary>Six-bit bytecode in FL2 version 1: separates the reads of a track</summary>
    const byte DESYNC = 0x00;

    /// <summary>SQLite version 2 bytecode: a transition</summary>
    const byte V2_PULSE = 0x80;
    /// <summary>SQLite version 2 bytecode: an index pulse</summary>
    const byte V2_INDEX = 0x81;

    /// <summary>Compression of the flux of a SQLite flux file</summary>
    const long COMPRESSION_NONE = 0;
    const long COMPRESSION_ZLIB = 1;

    /// <summary>Start of an FL2 file: magic and version fields, without the version's value</summary>
    static readonly byte[] _fl2Start = [0x08, 0xF8, 0xEA, 0xB1, 0xB3, 0x04, 0x10];

    /// <summary>Start of a SQLite database</summary>
    static readonly byte[] _sqliteMagic = "SQLite format 3\0"u8.ToArray();
}