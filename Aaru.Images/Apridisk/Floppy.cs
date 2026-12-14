// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Floppy.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Physical layout of the floppies in Apridisk disk images.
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

using System.Collections.Generic;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;

namespace Aaru.Images;

public sealed partial class Apridisk
{
#region IFloppyImage

    /// <inheritdoc />
    public IReadOnlyList<FloppyMapping> FloppyMappings => Layout.FloppyMappings;

    /// <inheritdoc />
    public IReadOnlyDictionary<byte, ushort[]> FloppySkewTables => Layout.FloppySkewTables;

    /// <inheritdoc />
    public IReadOnlyDictionary<byte, FloppyPiece[]> FloppyPieceTables => Layout.FloppyPieceTables;

    /// <inheritdoc />
    public IReadOnlyList<FloppyTrackInfo> FloppyTracks => Layout.FloppyTracks;

    /// <inheritdoc />
    public ErrorNumber GetFloppyTrackLayout(uint                   head, ushort track, byte subTrack, out FloppyTrackInfo info,
                                            out FloppySectorInfo[] sectors) =>
        Layout.GetFloppyTrackLayout(head, track, subTrack, out info, out sectors);

    /// <inheritdoc />
    public ErrorNumber FindFloppySector(uint head, ushort track, byte subTrack, ushort idSector, uint occurrence,
                                        out uint slot) =>
        Layout.FindFloppySector(head, track, subTrack, idSector, occurrence, out slot);

    /// <inheritdoc />
    public ErrorNumber ReadFloppySector(uint                 head, ushort track, byte subTrack, uint slot, out byte[] buffer,
                                        out FloppySectorInfo info) =>
        Layout.ReadFloppySector(head, track, subTrack, slot, out buffer, out info);

    /// <inheritdoc />
    public ErrorNumber ReadFloppySectorLong(uint                 head, ushort track, byte subTrack, uint slot,
                                            out byte[]           buffer, out FloppySectorInfo info) =>
        Layout.ReadFloppySectorLong(head, track, subTrack, slot, out buffer, out info);

    /// <inheritdoc />
    public ErrorNumber ReadFloppySectorTag(uint       head, ushort track, byte subTrack, uint slot, SectorTagType tag,
                                           out byte[] buffer) =>
        Layout.ReadFloppySectorTag(head, track, subTrack, slot, tag, out buffer);

    /// <inheritdoc />
    public ErrorNumber ReadFloppyTrack(uint head, ushort track, byte subTrack, out byte[] buffer,
                                       out FloppySectorInfo[] sectors) =>
        Layout.ReadFloppyTrack(head, track, subTrack, out buffer, out sectors);

    /// <inheritdoc />
    public ErrorNumber ReadFloppyTrackLong(uint head, ushort track, byte subTrack, out byte[] buffer,
                                           out FloppySectorInfo[] sectors) =>
        Layout.ReadFloppyTrackLong(head, track, subTrack, out buffer, out sectors);

    /// <inheritdoc />
    public ErrorNumber FloppyAddressToSlot(ulong sectorAddress, bool negative, uint twinIndex, out uint head,
                                           out ushort track, out byte subTrack, out uint slot) =>
        Layout.FloppyAddressToSlot(sectorAddress, negative, twinIndex, out head, out track, out subTrack, out slot);

#endregion

#region ITwinSectorsImage

    /// <inheritdoc />
    public ErrorNumber GetSectorTwinCount(ulong sectorAddress, bool negative, out uint count) =>
        Layout.GetSectorTwinCount(sectorAddress, negative, out count);

    /// <inheritdoc />
    public ErrorNumber ReadSectorTwin(ulong            sectorAddress, bool negative, uint index, out byte[] buffer,
                                      out SectorStatus sectorStatus) =>
        Layout.ReadSectorTwin(sectorAddress, negative, index, out buffer, out sectorStatus);

    /// <inheritdoc />
    public ErrorNumber ReadSectorTwinLong(ulong            sectorAddress, bool negative, uint index, out byte[] buffer,
                                          out SectorStatus sectorStatus) =>
        Layout.ReadSectorTwinLong(sectorAddress, negative, index, out buffer, out sectorStatus);

    /// <inheritdoc />
    public ErrorNumber ReadSectorTwinTag(ulong      sectorAddress, bool negative, uint index, SectorTagType tag,
                                         out byte[] buffer) =>
        Layout.ReadSectorTwinTag(sectorAddress, negative, index, tag, out buffer);

    /// <inheritdoc />
    public ErrorNumber WriteSectorTwin(ulong        sectorAddress, bool negative, uint index, byte[] buffer,
                                       SectorStatus sectorStatus) => ErrorNumber.ReadOnly;

    /// <inheritdoc />
    public ErrorNumber WriteSectorTwinLong(ulong        sectorAddress, bool negative, uint index, byte[] buffer,
                                           SectorStatus sectorStatus) => ErrorNumber.ReadOnly;

    /// <inheritdoc />
    public ErrorNumber WriteSectorTwinTag(ulong sectorAddress, bool negative, uint index, byte[] buffer,
                                          SectorTagType tag) => ErrorNumber.ReadOnly;

    /// <inheritdoc />
    public ErrorNumber ClearSectorTwins(ulong sectorAddress, bool negative) => ErrorNumber.ReadOnly;

    /// <inheritdoc />
    public ErrorNumber GetTwinSectors(out List<TwinSectorInfo> twinSectors) => Layout.GetTwinSectors(out twinSectors);

#endregion

    /// <summary>The layout of the image opened, or an empty one for an image being written</summary>
    FloppyLayout Layout
    {
        get
        {
            if(_layout != null) return _layout;

            _layout = new FloppyLayout();
            _layout.Complete();

            return _layout;
        }
    }
}