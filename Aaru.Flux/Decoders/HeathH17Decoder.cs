// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : HeathH17Decoder.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes the hard-sectored tracks of Heathkit H-17 disks.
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
using Aaru.CommonTypes.Enums;
using Aaru.Flux.Recovery;

namespace Aaru.Flux.Decoders;

/// <summary>
///     Decodes Heathkit H-17 tracks, 10 hard sectors of 256 bytes on 5.25" disks (40 or 80 tracks, one or two sides):
///     FM at 300 rpm. A sector has a header, zeros, the sync byte FD, the volume number, the track number, the sector
///     number and a check, then, a short distance later, a data field: zeros, FD, 256 bytes and a check. The check is
///     zero, then each byte after the sync exclusive ORed into it and the result rotated one bit to the left. Layout
///     and
///     check from the Heath8080A project's H-17 Disk System description and the H17Disk specification (version 2.0.0,
///     Heathkit disk formats archive). The image keeps the data; the volume number the header holds is not kept.
/// </summary>
public sealed class HeathH17Decoder : HardSectorDecoder
{
    /// <summary>The sync byte of the header and of the data field</summary>
    const byte SYNC = 0xFD;

    /// <summary>Bytes of data of a sector</summary>
    const int DATA_BYTES = 256;

    /// <summary>Most bytes between the end of the header and the data field's sync</summary>
    const int MAX_GAP_BYTES = 128;

    /// <inheritdoc />
    public override FloppyEncoding[] Encodings => [FloppyEncoding.Fm];

    /// <inheritdoc />
    public override CellCode Code => CellCode.Fm;

    /// <inheritdoc />
    public override CheckStrength Strength => CheckStrength.Bits8;

    /// <inheritdoc />
    protected override FloppyEncoding Encoding => FloppyEncoding.Fm;

    /// <inheritdoc />
    protected override int PreambleBits => 32;

    /// <inheritdoc />
    protected override Sector? Read(Cells cells, long start, int ordinal, long limit)
    {
        byte[] header = cells.ReadBytes(start, 5);

        if(header[0] != SYNC) return null;

        bool headerOk = RotateXor(header.AsSpan(1, 3)) == header[4];

        long headerEnd = start + 5 * BYTE_CELLS;
        long gapEnd    = Math.Min(limit, headerEnd + MAX_GAP_BYTES * BYTE_CELLS);
        long sync      = FindSync(cells, headerEnd, gapEnd, PreambleBits);

        if(sync < 0 || cells.ReadBytes(sync, 1)[0] != SYNC) return null;

        long   data  = sync + BYTE_CELLS;
        byte[] bytes = cells.ReadBytes(data, DATA_BYTES + 1);
        bool   dataOk = RotateXor(bytes.AsSpan(0, DATA_BYTES)) == bytes[DATA_BYTES];

        string address = headerOk ? $"{header[2]}/{NO_HEAD}/{header[3]}/1"
                                  : $"{NO_CYLINDER}/{NO_HEAD}/{Math.Max(0, ordinal)}/1";

        return new Sector(address, SYNC, sync, start, data, bytes, dataOk && headerOk);
    }

    /// <inheritdoc />
    public override bool Verify(RecoverableField field, byte[] bytes) =>
        bytes.Length == DATA_BYTES + 1 && RotateXor(bytes.AsSpan(0, DATA_BYTES)) == bytes[DATA_BYTES];

    /// <inheritdoc />
    public override (int Offset, int Length) DataRange(RecoverableField field) =>
        (0, Math.Max(0, field.Bytes.Length - 1));
}