// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : IWritableFloppyImage.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Defines the interface to be implemented by image plugins that can write
//     the physical layout of floppy tracks.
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
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;

namespace Aaru.CommonTypes.Interfaces;

/// <inheritdoc cref="IFloppyImage" />
/// <summary>An image that can store the physical layout of a floppy: its tracks and their sectors in physical order.</summary>
[SuppressMessage("ReSharper", "UnusedMember.Global")]
public interface IWritableFloppyImage : IFloppyImage, IWritableImage
{
    /// <summary>
    ///     Sets the address mappings: which sectors have fixed addresses. Call it after creating the image and before
    ///     writing any sector. The user sectors end where the user mappings end, and the overflow area grows to hold the
    ///     sectors no mapping covers.
    /// </summary>
    /// <param name="mappings">The mappings</param>
    /// <returns><c>true</c> if they were set, <c>false</c> if they are invalid or sectors were already written</returns>
    bool SetFloppyMappings(FloppyMapping[] mappings);

    /// <summary>
    ///     Sets a sector skew table that mappings can name: entry n is the position in its track of sector ID
    ///     FirstSectorId + n. Call it before setting the mappings that name it.
    /// </summary>
    /// <param name="table">Table number, from 1</param>
    /// <param name="entries">Positions, a permutation of 0 to entries - 1</param>
    /// <returns><c>true</c> if it was set</returns>
    bool SetFloppySkewTable(byte table, ushort[] entries);

    /// <summary>
    ///     Sets a piece table that mappings with <see cref="FloppyMappingFlags.Pieces" /> can name: which physical
    ///     sector of each cylinder holds each of its logical sectors. Call it before setting the mappings that name it.
    /// </summary>
    /// <param name="table">Table number, from 1</param>
    /// <param name="pieces">The pieces</param>
    /// <returns><c>true</c> if it was set</returns>
    bool SetFloppyPieceTable(byte table, FloppyPiece[] pieces);

    /// <summary>Writes a whole physical track, replacing what it had.</summary>
    /// <param name="info">The track</param>
    /// <param name="sectors">Its sectors in physical order; their offset and length locate each one's data in data</param>
    /// <param name="data">The data of every sector</param>
    /// <returns><c>true</c> if the track was written</returns>
    bool WriteFloppyTrack(FloppyTrackInfo info, FloppySectorInfo[] sectors, byte[] data);

    /// <summary>Writes a whole physical track of long sectors, replacing what it had.</summary>
    /// <param name="info">The track</param>
    /// <param name="sectors">Its sectors in physical order; their offset and length locate each one's data in data</param>
    /// <param name="data">The long data of every sector</param>
    /// <returns><c>true</c> if the track was written</returns>
    bool WriteFloppyTrackLong(FloppyTrackInfo info, FloppySectorInfo[] sectors, byte[] data);

    /// <summary>
    ///     Writes a physical sector: a slot equal to the number of sectors of the track appends it, a lower one replaces
    ///     that sector's data and state, keeping its ID field.
    /// </summary>
    /// <param name="head">Physical head</param>
    /// <param name="track">Physical track</param>
    /// <param name="subTrack">Quarter or half step, 0 normally</param>
    /// <param name="slot">Position of the sector in the track</param>
    /// <param name="info">The sector</param>
    /// <param name="data">Its data</param>
    /// <returns><c>true</c> if the sector was written</returns>
    bool WriteFloppySector(uint head, ushort track, byte subTrack, uint slot, FloppySectorInfo info, byte[] data);

    /// <summary>Writes a physical long sector, as <see cref="WriteFloppySector" />.</summary>
    /// <param name="head">Physical head</param>
    /// <param name="track">Physical track</param>
    /// <param name="subTrack">Quarter or half step, 0 normally</param>
    /// <param name="slot">Position of the sector in the track</param>
    /// <param name="info">The sector</param>
    /// <param name="data">Its long data</param>
    /// <returns><c>true</c> if the sector was written</returns>
    bool WriteFloppySectorLong(uint head, ushort track, byte subTrack, uint slot, FloppySectorInfo info, byte[] data);

    /// <summary>Writes a tag of a physical sector.</summary>
    /// <param name="head">Physical head</param>
    /// <param name="track">Physical track</param>
    /// <param name="subTrack">Quarter or half step, 0 normally</param>
    /// <param name="slot">Position of the sector in the track</param>
    /// <param name="tag">Tag</param>
    /// <param name="data">The tag</param>
    /// <returns><c>true</c> if the tag was written</returns>
    bool WriteFloppySectorTag(uint head, ushort track, byte subTrack, uint slot, SectorTagType tag, byte[] data);

    /// <summary>Sets the encoding, flags, data rate and rotation speed of a track, creating it with no sectors if needed.</summary>
    /// <param name="info">The track</param>
    /// <returns><c>true</c> if it was set</returns>
    bool SetFloppyTrackInfo(FloppyTrackInfo info);

    /// <summary>Removes the layout of a track; its sectors are no longer dumped.</summary>
    /// <param name="head">Physical head</param>
    /// <param name="track">Physical track</param>
    /// <param name="subTrack">Quarter or half step, 0 normally</param>
    /// <returns><c>true</c> if it was removed</returns>
    bool ClearFloppyTrack(uint head, ushort track, byte subTrack);
}