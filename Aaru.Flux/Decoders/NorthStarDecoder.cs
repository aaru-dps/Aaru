// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : NorthStarDecoder.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes the hard-sectored tracks of North Star disks, single and double density.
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
using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.Flux.Recovery;

namespace Aaru.Flux.Decoders;

/// <summary>
///     Decodes North Star MICRO-DISK tracks, 10 hard sectors of 5.25" disks. The sector has no address field: its
///     number is its place after the index hole. It holds zeros (16 bytes in single density, 32 in double density), the
///     sync byte FB (twice in double density), 256 bytes of data in single density or 512 in double density, and a
///     check
///     character: zero, each data byte exclusive ORed into it and the result rotated one bit to the left. Layout and
///     check from the North Star MICRO-DISK System MDS-A-D manual (1978), "Disk controller data format".
/// </summary>
public abstract class NorthStarDecoder : HardSectorDecoder
{
    /// <summary>The sync character</summary>
    const byte SYNC = 0xFB;

    /// <summary>Sync characters written: one in single density, two in double</summary>
    protected abstract int SyncBytes { get; }

    /// <summary>Bytes of data of a sector</summary>
    protected abstract int DataBytes { get; }

    /// <summary>Size code of the sector's size, as an IBM ID field would give it</summary>
    byte SizeCode => (byte)(DataBytes == 256 ? 1 : 2);

    /// <inheritdoc />
    public override CheckStrength Strength => CheckStrength.Bits8;

    /// <inheritdoc />
    protected override Sector? Read(Cells cells, long start, int ordinal, long limit)
    {
        byte[] sync = cells.ReadBytes(start, SyncBytes);

        if(sync.Any(static b => b != SYNC)) return null;

        long   data  = start + SyncBytes * BYTE_CELLS;
        byte[] bytes = cells.ReadBytes(data, DataBytes + 1);

        return new Sector($"{NO_CYLINDER}/{NO_HEAD}/{ordinal}/{SizeCode}",
                          SYNC,
                          start,
                          -1,
                          data,
                          bytes,
                          RotateXor(bytes.AsSpan(0, DataBytes)) == bytes[DataBytes]);
    }

    /// <inheritdoc />
    public override bool Verify(RecoverableField field, byte[] bytes) =>
        bytes.Length == DataBytes + 1 && RotateXor(bytes.AsSpan(0, DataBytes)) == bytes[DataBytes];

    /// <inheritdoc />
    public override (int Offset, int Length) DataRange(RecoverableField field) =>
        (0, Math.Max(0, field.Bytes.Length - 1));
}

/// <summary>Decodes North Star single density tracks: FM, 16 zero bytes, FB, 256 data bytes, check</summary>
public sealed class NorthStarFmDecoder : NorthStarDecoder
{
    /// <inheritdoc />
    public override FloppyEncoding[] Encodings => [FloppyEncoding.Fm];

    /// <inheritdoc />
    public override CellCode Code => CellCode.Fm;

    /// <inheritdoc />
    protected override FloppyEncoding Encoding => FloppyEncoding.Fm;

    /// <inheritdoc />
    protected override int PreambleBits => 48;

    /// <inheritdoc />
    protected override int SyncBytes => 1;

    /// <inheritdoc />
    protected override int DataBytes => 256;
}

/// <summary>Decodes North Star double density tracks: MFM, 32 zero bytes, FB FB, 512 data bytes, check</summary>
public sealed class NorthStarMfmDecoder : NorthStarDecoder
{
    /// <inheritdoc />
    public override FloppyEncoding[] Encodings => [FloppyEncoding.Mfm];

    /// <inheritdoc />
    public override CellCode Code => CellCode.Mfm;

    /// <inheritdoc />
    protected override FloppyEncoding Encoding => FloppyEncoding.Mfm;

    /// <inheritdoc />
    protected override int PreambleBits => 96;

    /// <inheritdoc />
    protected override int SyncBytes => 2;

    /// <inheritdoc />
    protected override int DataBytes => 512;
}