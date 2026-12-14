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
//     Physical layout of the floppies in PCE floppy disk container images (PFDC).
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
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;

namespace Aaru.Images;

public sealed partial class PFDC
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
    public ErrorNumber GetFloppyTrackLayout(uint head, ushort track, byte subTrack, out FloppyTrackInfo info,
                                            out FloppySectorInfo[] sectors) =>
        _layout.GetFloppyTrackLayout(head, track, subTrack, out info, out sectors);

    /// <inheritdoc />
    public ErrorNumber FindFloppySector(uint head, ushort track, byte subTrack, ushort idSector, uint occurrence,
                                        out uint slot) =>
        _layout.FindFloppySector(head, track, subTrack, idSector, occurrence, out slot);

    /// <inheritdoc />
    public ErrorNumber ReadFloppySector(uint head, ushort track, byte subTrack, uint slot, out byte[] buffer,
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

#region ITwinSectorsImage

    /// <inheritdoc />
    public ErrorNumber GetSectorTwinCount(ulong sectorAddress, bool negative, out uint count) =>
        _layout.GetSectorTwinCount(sectorAddress, negative, out count);

    /// <inheritdoc />
    public ErrorNumber ReadSectorTwin(ulong            sectorAddress, bool negative, uint index, out byte[] buffer,
                                      out SectorStatus sectorStatus) =>
        _layout.ReadSectorTwin(sectorAddress, negative, index, out buffer, out sectorStatus);

    /// <inheritdoc />
    public ErrorNumber ReadSectorTwinLong(ulong            sectorAddress, bool negative, uint index, out byte[] buffer,
                                          out SectorStatus sectorStatus) =>
        _layout.ReadSectorTwinLong(sectorAddress, negative, index, out buffer, out sectorStatus);

    /// <inheritdoc />
    public ErrorNumber ReadSectorTwinTag(ulong      sectorAddress, bool negative, uint index, SectorTagType tag,
                                         out byte[] buffer) =>
        _layout.ReadSectorTwinTag(sectorAddress, negative, index, tag, out buffer);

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
    public ErrorNumber GetTwinSectors(out List<TwinSectorInfo> twinSectors) => _layout.GetTwinSectors(out twinSectors);

#endregion
}