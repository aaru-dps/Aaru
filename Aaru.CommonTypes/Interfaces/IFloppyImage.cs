// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : IFloppyImage.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Defines the interface to be implemented by image plugins that know the
//     physical layout of floppy tracks.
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

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;

namespace Aaru.CommonTypes.Interfaces;

/// <inheritdoc />
/// <summary>
///     An image that knows the physical layout of a floppy: its tracks, each one's sectors in physical order, and their
///     ID fields as recorded. Every sector stays readable by address through <see cref="IMediaImage" />: the user
///     sectors for the ones the address mappings cover, and overflow addresses (from <see cref="ImageInfo.Sectors" />
///     on) for the rest. Repeated IDs are twins of their address.
/// </summary>
[SuppressMessage("ReSharper", "UnusedMember.Global")]
public interface IFloppyImage : IMediaImage
{
    /// <summary>Address mappings: which sectors have fixed addresses. Empty if every sector is in loose overflow.</summary>
    IReadOnlyList<FloppyMapping> FloppyMappings { get; }

    /// <summary>
    ///     Sector skew tables, by number (from 1), that mappings name to give each sector ID its position in the track,
    ///     for soft-interleaved formats such as Apple II DOS 3.3 and ProDOS or CP/M.
    /// </summary>
    IReadOnlyDictionary<byte, ushort[]> FloppySkewTables { get; }

    /// <summary>
    ///     Piece tables, by number (from 1), that mappings with <see cref="FloppyMappingFlags.Pieces" /> name to
    ///     place their logical sectors in the physical sectors of each cylinder, for formats whose sectors are of
    ///     several sizes such as XDF. Empty if no mapping names one.
    /// </summary>
    IReadOnlyDictionary<byte, FloppyPiece[]> FloppyPieceTables { get; }

    /// <summary>
    ///     Every track that has a layout, sorted by head, track and subtrack. A track missing here was not decoded; an
    ///     unformatted track is listed with <see cref="FloppyTrackFlags.Unformatted" />.
    /// </summary>
    IReadOnlyList<FloppyTrackInfo> FloppyTracks { get; }

    /// <summary>Gets a physical track and its sectors in physical order, with their addresses, statuses and lengths.</summary>
    /// <param name="head">Physical head</param>
    /// <param name="track">Physical track</param>
    /// <param name="subTrack">Quarter or half step, 0 normally</param>
    /// <param name="info">The track</param>
    /// <param name="sectors">Its sectors, in physical order</param>
    /// <returns>Error number, <see cref="ErrorNumber.SectorNotFound" /> if the track has no layout</returns>
    ErrorNumber GetFloppyTrackLayout(uint                   head, ushort track, byte subTrack, out FloppyTrackInfo info,
                                     out FloppySectorInfo[] sectors);

    /// <summary>Finds the position in its track (slot) of a sector by the sector number of its ID.</summary>
    /// <param name="head">Physical head</param>
    /// <param name="track">Physical track</param>
    /// <param name="subTrack">Quarter or half step, 0 normally</param>
    /// <param name="idSector">Sector number of the ID field</param>
    /// <param name="occurrence">0 for the first sector with that number in physical order, 1 for the second…</param>
    /// <param name="slot">Position of the sector in the track</param>
    /// <returns>Error number, <see cref="ErrorNumber.SectorNotFound" /> if there is no such sector</returns>
    ErrorNumber FindFloppySector(uint head, ushort track, byte subTrack, ushort idSector, uint occurrence,
                                 out uint slot);

    /// <summary>Reads a physical sector by its position in the track.</summary>
    /// <param name="head">Physical head</param>
    /// <param name="track">Physical track</param>
    /// <param name="subTrack">Quarter or half step, 0 normally</param>
    /// <param name="slot">Position of the sector in the track</param>
    /// <param name="buffer">Its data</param>
    /// <param name="info">The sector</param>
    /// <returns>Error number, <see cref="ErrorNumber.NoData" /> (with info set) if it has no data</returns>
    ErrorNumber ReadFloppySector(uint                 head, ushort track, byte subTrack, uint slot, out byte[] buffer,
                                 out FloppySectorInfo info);

    /// <summary>Reads a physical sector, with its tag in the long form of the media, by its position in the track.</summary>
    /// <param name="head">Physical head</param>
    /// <param name="track">Physical track</param>
    /// <param name="subTrack">Quarter or half step, 0 normally</param>
    /// <param name="slot">Position of the sector in the track</param>
    /// <param name="buffer">Its long data</param>
    /// <param name="info">The sector</param>
    /// <returns>Error number, <see cref="ErrorNumber.NoData" /> (with info set) if it has no data</returns>
    ErrorNumber ReadFloppySectorLong(uint                 head, ushort track, byte subTrack, uint slot,
                                     out byte[]           buffer, out FloppySectorInfo info);

    /// <summary>Reads a tag of a physical sector by its position in the track.</summary>
    /// <param name="head">Physical head</param>
    /// <param name="track">Physical track</param>
    /// <param name="subTrack">Quarter or half step, 0 normally</param>
    /// <param name="slot">Position of the sector in the track</param>
    /// <param name="tag">Tag</param>
    /// <param name="buffer">The tag</param>
    /// <returns>Error number</returns>
    ErrorNumber ReadFloppySectorTag(uint head, ushort track, byte subTrack, uint slot, SectorTagType tag,
                                    out byte[] buffer);

    /// <summary>Reads a whole physical track: the data of every sector concatenated in physical order.</summary>
    /// <param name="head">Physical head</param>
    /// <param name="track">Physical track</param>
    /// <param name="subTrack">Quarter or half step, 0 normally</param>
    /// <param name="buffer">The data</param>
    /// <param name="sectors">The sectors, whose offset and length locate each one's data in buffer</param>
    /// <returns>Error number</returns>
    ErrorNumber ReadFloppyTrack(uint head, ushort track, byte subTrack, out byte[] buffer,
                                out FloppySectorInfo[] sectors);

    /// <summary>Reads a whole physical track of long sectors.</summary>
    /// <param name="head">Physical head</param>
    /// <param name="track">Physical track</param>
    /// <param name="subTrack">Quarter or half step, 0 normally</param>
    /// <param name="buffer">The long data</param>
    /// <param name="sectors">The sectors, whose offset and length locate each one's data in buffer</param>
    /// <returns>Error number</returns>
    ErrorNumber ReadFloppyTrackLong(uint head, ushort track, byte subTrack, out byte[] buffer,
                                    out FloppySectorInfo[] sectors);

    /// <summary>Finds the physical sector an address, and twin instance, holds.</summary>
    /// <param name="sectorAddress">Sector address</param>
    /// <param name="negative">If the address is a negative sector</param>
    /// <param name="twinIndex">Twin instance, 0 for the sector itself</param>
    /// <param name="head">Physical head</param>
    /// <param name="track">Physical track</param>
    /// <param name="subTrack">Quarter or half step</param>
    /// <param name="slot">Position of the sector in the track</param>
    /// <returns>Error number, <see cref="ErrorNumber.SectorNotFound" /> if no track has it</returns>
    ErrorNumber FloppyAddressToSlot(ulong sectorAddress, bool negative, uint twinIndex, out uint head, out ushort track,
                                    out byte subTrack, out uint slot);
}