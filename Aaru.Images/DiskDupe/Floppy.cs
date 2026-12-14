// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Floppy.cs
// Author(s)      : Michael Drüing <michael@drueing.de>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Physical layout of the floppies in DiskDupe disk images.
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
// Copyright © 2021-2026 Michael Drüing
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System.Collections.Generic;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;

namespace Aaru.Images;

public sealed partial class DiskDupe
{
#region IFloppyImage

    /// <inheritdoc />
    public IReadOnlyList<FloppyMapping> FloppyMappings => _layout.FloppyMappings;

    /// <inheritdoc />
    public IReadOnlyDictionary<byte, ushort[]> FloppySkewTables => _layout.FloppySkewTables;

    /// <inheritdoc />
    public IReadOnlyDictionary<byte, FloppyPiece[]> FloppyPieceTables => _layout.FloppyPieceTables;

    /// <inheritdoc />
    public IReadOnlyList<FloppyTrackInfo> FloppyTracks => _layout.FloppyTracks;

    /// <inheritdoc />
    public ErrorNumber GetFloppyTrackLayout(uint                   head, ushort track, byte subTrack, out FloppyTrackInfo info,
                                            out FloppySectorInfo[] sectors) =>
        _layout.GetFloppyTrackLayout(head, track, subTrack, out info, out sectors);

    /// <inheritdoc />
    public ErrorNumber FindFloppySector(uint head, ushort track, byte subTrack, ushort idSector, uint occurrence,
                                        out uint slot) =>
        _layout.FindFloppySector(head, track, subTrack, idSector, occurrence, out slot);

    /// <inheritdoc />
    public ErrorNumber ReadFloppySector(uint                 head, ushort track, byte subTrack, uint slot, out byte[] buffer,
                                        out FloppySectorInfo info) =>
        _layout.ReadFloppySector(head, track, subTrack, slot, out buffer, out info);

    /// <inheritdoc />
    public ErrorNumber ReadFloppySectorLong(uint                 head, ushort track, byte subTrack, uint slot,
                                            out byte[]           buffer, out FloppySectorInfo info) =>
        _layout.ReadFloppySectorLong(head, track, subTrack, slot, out buffer, out info);

    /// <inheritdoc />
    public ErrorNumber ReadFloppySectorTag(uint       head, ushort track, byte subTrack, uint slot, SectorTagType tag,
                                           out byte[] buffer) =>
        _layout.ReadFloppySectorTag(head, track, subTrack, slot, tag, out buffer);

    /// <inheritdoc />
    public ErrorNumber ReadFloppyTrack(uint head, ushort track, byte subTrack, out byte[] buffer,
                                       out FloppySectorInfo[] sectors) =>
        _layout.ReadFloppyTrack(head, track, subTrack, out buffer, out sectors);

    /// <inheritdoc />
    public ErrorNumber ReadFloppyTrackLong(uint head, ushort track, byte subTrack, out byte[] buffer,
                                           out FloppySectorInfo[] sectors) =>
        _layout.ReadFloppyTrackLong(head, track, subTrack, out buffer, out sectors);

    /// <inheritdoc />
    public ErrorNumber FloppyAddressToSlot(ulong sectorAddress, bool negative, uint twinIndex, out uint head,
                                           out ushort track, out byte subTrack, out uint slot) =>
        _layout.FloppyAddressToSlot(sectorAddress, negative, twinIndex, out head, out track, out subTrack, out slot);

#endregion
}