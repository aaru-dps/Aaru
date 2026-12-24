// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : IbmDecoder.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes the sectors of IBM System 34 (MFM) and IBM 3740 (FM) floppy tracks.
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
using System.Collections.Generic;
using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Flux.Recovery;

namespace Aaru.Flux.Decoders;

/// <summary>A sector of a track as the layout checks of the decoders that claim tracks see it</summary>
/// <param name="Cylinder">Cylinder of its ID field</param>
/// <param name="Head">Head of its ID field</param>
/// <param name="Sector">Sector number of its ID field</param>
/// <param name="SizeCode">Size code of its ID field</param>
/// <param name="IdValid">Whether the CRC of its ID field is right</param>
/// <param name="Recorded">Its data as recorded; <c>null</c> if no data field follows the ID field</param>
public readonly record struct TrackSector(int Cylinder, int Head, int Sector, int SizeCode, bool IdValid,
                                          byte[] Recorded);

/// <summary>
///     Decodes IBM tracks: an ID field (C, H, R, N) and a data field per sector, each after an address mark and closed
///     by a CRC-16. The track is circular: a field that runs past the end of the revolution continues at its start.
/// </summary>
public abstract class IbmDecoder : IRecoverableDecoder
{
    /// <summary>Most cells between an ID field and the data field that belongs to it</summary>
    const int MAX_ID_TO_DATA_CELLS = 64 * 16;

    /// <summary>Cells per byte of the encoding</summary>
    protected const int BYTE_CELLS = 16;

    /// <summary>Address mark of an ID field</summary>
    protected const byte ID_MARK = 0xFE;
    /// <summary>Address mark of a data field</summary>
    protected const byte DATA_MARK = 0xFB;
    /// <summary>Address mark of a deleted data field</summary>
    protected const byte DELETED_DATA_MARK = 0xF8;
    /// <summary>
    ///     Address marks of a data field the Western Digital FM controllers (WD1771) write besides the normal and
    ///     deleted ones, user defined: TRSDOS marks its directory with F9 or FA
    /// </summary>
    protected const byte USER_DATA_MARK_F9 = 0xF9;
    /// <summary>Address mark of a data field, user defined, as <see cref="USER_DATA_MARK_F9" /></summary>
    protected const byte USER_DATA_MARK_FA = 0xFA;

    /// <inheritdoc />
    public abstract FloppyEncoding[] Encodings { get; }

    /// <summary>Encoding of the tracks this decoder reads</summary>
    protected abstract FloppyEncoding Encoding { get; }

    /// <summary>
    ///     Finds the address marks of the track: for each, the cell where its sync starts, the cell where its mark byte
    ///     starts, the mark byte, and the bytes the CRC covers before the field's own bytes
    /// </summary>
    protected abstract IEnumerable<(long sync, long mark, byte value, byte[] crcPrefix)> FindMarks(Cells cells);

    /// <summary>Sync bytes recorded before an address mark: A1 A1 A1 in MFM, none in FM</summary>
    protected abstract byte[] MarkSync { get; }

    /// <summary>
    ///     Whether this decoder reads a track with these sectors. IBM tracks are all read; a decoder of a layout that
    ///     is IBM's with a twist, such as the Atari 8-bit's inverted data, claims only the tracks it recognises, so
    ///     the IBM decoders read the rest.
    /// </summary>
    /// <param name="sectors">The sectors found on the track, in physical order</param>
    /// <returns><c>true</c> if the decoder reads the track</returns>
    protected virtual bool Accepts(IReadOnlyList<TrackSector> sectors) => true;

    /// <inheritdoc />
    public FloppySectorFlags SectorFlags(RecoverableField field) =>
        HasSizeCode ? FloppySectorFlags.None : FloppySectorFlags.NoSizeCode;

    /// <summary>The data of a sector as an image keeps it, from the data as recorded</summary>
    /// <param name="recorded">The data as recorded, which its CRC covers</param>
    /// <returns>The data of the sector; as recorded unless a layout says otherwise</returns>
    protected virtual byte[] Logical(byte[] recorded) => recorded;

    /// <inheritdoc />
    public byte[] SectorData(RecoverableField field, byte[] data) => Logical(data);

    /// <summary>Whether an address mark starts an ID field</summary>
    protected virtual bool IsIdMark(byte value) => value == ID_MARK;

    /// <summary>Whether an address mark starts a data field</summary>
    protected virtual bool IsDataMark(byte value) =>
        value is DATA_MARK or DELETED_DATA_MARK or USER_DATA_MARK_F9 or USER_DATA_MARK_FA;

    /// <summary>Whether an address mark is a deleted data one</summary>
    protected virtual bool IsDeletedMark(byte value) => value == DELETED_DATA_MARK;

    /// <summary>Bytes of an ID field after its address mark, its CRC included</summary>
    protected virtual int IdBytes => 6;

    /// <summary>Whether the ID field has a size code: if not, the one stored is derived from the size</summary>
    protected virtual bool HasSizeCode => true;

    /// <summary>
    ///     The address of a sector as an image stores it, from the bytes of its ID field: cylinder, head, sector and
    ///     size code. IBM's ID fields hold exactly those.
    /// </summary>
    /// <param name="id">The bytes of the ID field after the mark</param>
    /// <returns>Cylinder, head, sector and size code</returns>
    protected virtual (int cylinder, int head, int sector, int sizeCode) Address(byte[] id) =>
        (id[0], id[1], id[2], id[3]);

    /// <summary>
    ///     Bytes of data a field holds, from its ID field. IBM's ID has a size code. Codes past 7 name no size of their
    ///     own: Western Digital controllers read only their two low bits (a CP/M 8" disk has 0x80 for 128 bytes),
    ///     others take the largest. The first is taken where the data's check passes with it, the second otherwise.
    /// </summary>
    protected virtual int DataLength(Cells cells, long mark, byte[] prefix, byte value, byte[] id)
    {
        int sizeCode = id[3];

        if(sizeCode <= 7) return 128 << sizeCode;

        int low = 128 << (sizeCode & 3);

        return Crc16(prefix, value, cells.ReadBytes(mark + BYTE_CELLS, low + 2)) == 0 ? low : 128 << 7;
    }

    /// <summary>The data mark of a data field as it is recorded, from the one the decoder works with</summary>
    protected virtual byte RecordedMark(byte value) => value;

    /// <summary>The data mark of a data field as recorded, with its sync bytes</summary>
    public IReadOnlyDictionary<SectorTagType, byte[]> Tags(RecoverableField field) =>
        new Dictionary<SectorTagType, byte[]>
        {
            [SectorTagType.FloppyDataMark] = [..MarkSync, RecordedMark(field.Mark)]
        };

    /// <inheritdoc />
    public ErrorNumber Decode(BitstreamInfo info, byte[] bits, uint[] indexOffsets, byte[] weakMask,
                             out FloppyTrackInfo track, out FloppySectorInfo[] sectors, out byte[] data)
    {
        ErrorNumber errno = DecodeCells(info, bits, indexOffsets, weakMask, out track, out sectors, out data);

        if(errno != ErrorNumber.NoData || info.BitLength < 2) return errno;

        // A track may store every cell twice, as HFE does with FM: read every other cell, in either phase, and place
        // what is found on the cells as stored
        int best = 0;

        for(uint phase = 0; phase < 2; phase++)
        {
            uint   length = (info.BitLength - phase) / 2;
            byte[] halved = Halve(bits, length, phase);

            BitstreamInfo half = info;
            half.BitLength       = length;
            half.NominalCellTime = info.NominalCellTime * 2;

            if(DecodeCells(half, halved, indexOffsets?.Select(static o => o / 2).ToArray(),
                           weakMask is null ? null : Halve(weakMask, length, phase), out FloppyTrackInfo halfTrack,
                           out FloppySectorInfo[] halfSectors, out byte[] halfData) !=
               ErrorNumber.NoError)
                continue;

            int good = halfSectors.Count(static s => s.Status == SectorStatus.Dumped);

            if(good <= best && sectors.Length > 0) continue;

            for(int s = 0; s < halfSectors.Length; s++)
            {
                halfSectors[s].BitOffset     = halfSectors[s].BitOffset     * 2 + phase;
                halfSectors[s].DataBitOffset = halfSectors[s].DataBitOffset * 2 + phase;
            }

            best     = good;
            track    = halfTrack;
            sectors  = halfSectors;
            data     = halfData;
            errno    = ErrorNumber.NoError;
        }

        return errno;
    }

    /// <summary>
    ///     Every other cell, from the phase given, of a track that stores every cell twice, as HFE does with FM
    /// </summary>
    /// <param name="bits">The cells, most significant first</param>
    /// <param name="length">Cells to keep</param>
    /// <param name="phase">0 to keep the even cells, 1 the odd ones</param>
    /// <returns>The cells kept</returns>
    public static byte[] Halve(byte[] bits, uint length, uint phase)
    {
        byte[] halved = new byte[(length + 7) / 8];

        for(uint i = 0; i < length; i++)
        {
            uint from = 2 * i + phase;

            if(from / 8 < bits.Length && (bits[from / 8] & 0x80 >> (int)(from % 8)) != 0)
                halved[i / 8] |= (byte)(0x80 >> (int)(i % 8));
        }

        return halved;
    }

    /// <summary>Decodes the track from its cells as they are stored</summary>
    ErrorNumber DecodeCells(BitstreamInfo info, byte[] bits, uint[] indexOffsets, byte[] weakMask,
                            out FloppyTrackInfo track, out FloppySectorInfo[] sectors, out byte[] data)
    {
        track   = default(FloppyTrackInfo);
        sectors = [];
        data    = [];

        if(bits is null || info.BitLength == 0) return ErrorNumber.InvalidArgument;

        Cells                  cells  = new(bits, info.BitLength);
        List<FloppySectorInfo> found  = [];
        List<byte>             buffer = [];

        FloppySectorInfo? pending    = null;
        byte[]            pendingId  = null;
        long              pendingAt  = 0;
        long              firstField = -1;

        void Flush()
        {
            if(pending is not { } id) return;

            id.Flags  |= FloppySectorFlags.NoDataField;
            id.Status =  SectorStatus.NotDumped;
            found.Add(id);
            pending = null;
        }

        foreach((long sync, long mark, byte value, byte[] prefix) in FindMarks(cells))
        {
            // Marks found past the end belong to fields that start after the index again
            if(sync >= info.BitLength) break;

            if(IsIdMark(value))
            {
                Flush();

                byte[] id   = cells.ReadBytes(mark + BYTE_CELLS, IdBytes);
                bool   idOk = Crc16(prefix, value, id) == 0;

                if(idOk && firstField < 0) firstField = sync;

                (int cylinder, int head, int number, int sizeCode) = Address(id);

                FloppySectorFlags idFlags = idOk ? FloppySectorFlags.None : FloppySectorFlags.IdCrcError;

                if(!HasSizeCode) idFlags |= FloppySectorFlags.NoSizeCode;

                pending = new FloppySectorInfo
                {
                    BitOffset  = (uint)sync,
                    IdCylinder = (ushort)cylinder,
                    IdHead     = (byte)head,
                    IdSector   = (ushort)number,
                    IdSizeCode = (byte)sizeCode,
                    Flags      = idFlags
                };

                pendingId = id;
                pendingAt = sync;

                continue;
            }

            if(!IsDataMark(value)) continue;

            // A data field with no ID field before it, or too far from it, has no address to be read by
            if(pending is not { } sector || sync - pendingAt > MAX_ID_TO_DATA_CELLS)
            {
                Flush();

                continue;
            }

            int    size     = DataLength(cells, mark, prefix, value, pendingId);
            byte[] field    = cells.ReadBytes(mark + BYTE_CELLS, size + 2);
            bool   dataOk   = Crc16(prefix, value, field) == 0;
            long   fieldEnd = mark + BYTE_CELLS * (size + 3);

            sector.DataBitOffset = (uint)sync;
            sector.Offset        = (uint)buffer.Count;
            sector.Length        = (uint)size;
            sector.Status        = dataOk && (sector.Flags & ~FloppySectorFlags.NoSizeCode) == FloppySectorFlags.None
                                       ? SectorStatus.Dumped
                                       : SectorStatus.Errored;

            if(!dataOk) sector.Flags |= FloppySectorFlags.DataCrcError;

            if(IsDeletedMark(value)) sector.Flags |= FloppySectorFlags.DeletedMark;

            if(fieldEnd > info.BitLength) sector.Flags |= FloppySectorFlags.DataWrapsIndex;

            // Data running, past the index, over the first field of the track or over its own start, as a sector
            // longer than the track: the track was written from the index, so its bytes from there on are not its own
            if(fieldEnd > info.BitLength + Math.Min(firstField < 0 ? sync : firstField, sync))
            {
                sector.DataOnMedium =
                    (ushort)Math.Clamp((info.BitLength - (mark + BYTE_CELLS)) / BYTE_CELLS, 0,
                                       Math.Min(size, ushort.MaxValue));
            }

            if(weakMask is not null && Weak(weakMask, info.BitLength, sync, fieldEnd))
                sector.Flags |= FloppySectorFlags.Weak;

            buffer.AddRange(field.AsSpan(0, size).ToArray());
            found.Add(sector);
            pending = null;
        }

        Flush();

        if(found.Count == 0) return ErrorNumber.NoData;

        byte[] recorded = buffer.ToArray();

        List<TrackSector> layout = found.Select(s => new TrackSector(s.IdCylinder, s.IdHead, s.IdSector,
                                                                    s.IdSizeCode,
                                                                    (s.Flags & FloppySectorFlags.IdCrcError) == 0,
                                                                    s.Length > 0
                                                                        ? recorded.AsSpan((int)s.Offset,
                                                                                          (int)s.Length)
                                                                                  .ToArray()
                                                                        : null))
                                        .ToList();

        if(!Accepts(layout)) return ErrorNumber.NoData;

        // The data as the image keeps it
        foreach(FloppySectorInfo s in found.Where(static s => s.Length > 0))
        {
            Logical(recorded.AsSpan((int)s.Offset, (int)s.Length).ToArray()).CopyTo(recorded, (int)s.Offset);
        }

        double cellTime = info.NominalCellTime > 0 ? info.NominalCellTime / 1000.0 : 0;

        track = new FloppyTrackInfo
        {
            Head         = info.Head,
            Track        = info.Track,
            SubTrack     = info.SubTrack,
            Encoding     = Encoding,
            Flags        = (indexOffsets?.Length > 1 ? FloppyTrackFlags.HardSectored : FloppyTrackFlags.None) |
                           (Encoding.RecordsInverted() ? FloppyTrackFlags.Inverted : FloppyTrackFlags.None),
            SectorCount  = (ushort)found.Count,
            DataRateKbps = cellTime > 0 ? (ushort)Math.Round(1e6 / (2 * cellTime)) : (ushort)0,
            Rpm          = cellTime > 0 ? (ushort)Math.Round(60e9 / (info.BitLength * cellTime)) : (ushort)0
        };

        sectors = found.ToArray();
        data    = recorded;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public CheckStrength Strength => CheckStrength.Crc16;

    /// <inheritdoc />
    public abstract CellCode Code { get; }

    /// <inheritdoc />
    public RecoverableField[] Fields(byte[] bits, uint length, long available = 0)
    {
        // A revolution of no cells, such as a track with no flux at all, holds no fields
        if(length == 0) return [];

        Cells                       cells       = new(bits, length, available);
        List<RecoverableField>      fields      = [];
        Dictionary<string, int>     occurrences = [];
        string                      pendingKey  = null;
        byte[]                      pendingId   = null;
        long                        pendingAt   = 0;
        List<TrackSector>           layout      = [];

        foreach((long sync, long mark, byte value, byte[] prefix) in FindMarks(cells))
        {
            if(sync >= length) break;

            if(IsIdMark(value))
            {
                byte[] id = cells.ReadBytes(mark + BYTE_CELLS, IdBytes);

                // Only a data field after a good ID field has an address to vote and repair by
                bool idOk = Crc16(prefix, value, id) == 0;

                (int cylinder, int head, int number, int sizeCode) = Address(id);

                pendingKey = idOk ? $"{cylinder}/{head}/{number}/{sizeCode}" : null;
                pendingId  = id;
                pendingAt  = sync;

                layout.Add(new TrackSector(cylinder, head, number, sizeCode, idOk, null));

                continue;
            }

            if(!IsDataMark(value) || pendingKey is null ||
               sync - pendingAt > MAX_ID_TO_DATA_CELLS)
            {
                pendingKey = null;

                continue;
            }

            int    size     = DataLength(cells, mark, prefix, value, pendingId);
            byte[] bytes    = cells.ReadBytes(mark + BYTE_CELLS, size + 2);

            occurrences.TryGetValue(pendingKey, out int n);
            occurrences[pendingKey] = n + 1;

            layout[^1] = layout[^1] with { Recorded = bytes[..size] };

            fields.Add(new RecoverableField($"{pendingKey}#{n}",
                                            sync,
                                            mark + BYTE_CELLS,
                                            BYTE_CELLS,
                                            value,
                                            bytes,
                                            Crc16(prefix, value, bytes) == 0)
            {
                IdCell = pendingAt
            });

            pendingKey = null;
        }

        return Accepts(layout) ? fields.ToArray() : [];
    }

    /// <inheritdoc />
    public byte[] ReadField(byte[] bits, uint length, RecoverableField field, long available = 0) =>
        new Cells(bits, length, available).ReadBytes(field.DataCell, field.Bytes.Length);

    /// <inheritdoc />
    public bool Verify(RecoverableField field, byte[] bytes) => Crc16(MarkSync, field.Mark, bytes) == 0;

    /// <summary>CRC-16 CCITT of the sync bytes, the mark and the field, its stored CRC included: 0 when right</summary>
    protected virtual ushort Crc16(byte[] prefix, byte mark, byte[] field)
    {
        return FloppyCrc.Update(FloppyCrc.Update(FloppyCrc.Compute(prefix), mark), field);
    }

    /// <summary>Whether any cell of a range, wrapping at the end of the track, is weak</summary>
    static bool Weak(byte[] mask, uint length, long from, long to)
    {
        for(long c = from; c < to; c++)
        {
            long cell = c % length;

            if((mask[cell >> 3] & 0x80 >> (int)(cell & 7)) != 0) return true;
        }

        return false;
    }
}

/// <summary>Reads the cells of a circular track, wrapping at its end</summary>
public sealed class Cells
{
    readonly byte[] _bits;

    readonly long _available;

    /// <summary>Creates a reader</summary>
    /// <param name="bits">Cells, most significant bit first</param>
    /// <param name="length">Number of cells of the track</param>
    /// <param name="available">
    ///     Cells in <paramref name="bits" />, if more than <paramref name="length" />: those after it were read past the
    ///     index and are read as they are; only past them does the reader wrap to the start
    /// </param>
    public Cells(byte[] bits, uint length, long available = 0)
    {
        _bits      = bits;
        Length     = length;
        _available = Math.Max(length, available);
    }

    /// <summary>Number of cells</summary>
    public uint Length { get; }

    /// <summary>A cell, any number of turns past the start</summary>
    public bool this[long cell]
    {
        get
        {
            long c = cell < _available ? cell : cell % Length;

            return (_bits[c >> 3] & 0x80 >> (int)(c & 7)) != 0;
        }
    }

    /// <summary>The 16 cells starting at a cell, the first in the most significant bit</summary>
    public ushort Word(long cell)
    {
        int word = 0;

        for(int i = 0; i < 16; i++) word = word << 1 | (this[cell + i] ? 1 : 0);

        return (ushort)word;
    }

    /// <summary>Bytes from their 16-cell form, data in the odd cells: MFM and FM alike</summary>
    public byte[] ReadBytes(long cell, int count)
    {
        byte[] bytes = new byte[count];

        for(int b = 0; b < count; b++)
        {
            int value = 0;

            for(int i = 0; i < 8; i++) value = value << 1 | (this[cell + b * 16 + i * 2 + 1] ? 1 : 0);

            bytes[b] = (byte)value;
        }

        return bytes;
    }
}

/// <summary>Decodes IBM System 34 tracks: MFM, three A1 sync bytes with a missing clock before each address mark</summary>
public class IbmMfmDecoder : IbmDecoder
{
    /// <summary>A1 with the clock between bits 4 and 5 missing</summary>
    const ushort SYNC_A1 = 0x4489;

    static readonly byte[] _prefix = [0xA1, 0xA1, 0xA1];

    /// <inheritdoc />
    protected override byte[] MarkSync => _prefix;

    /// <inheritdoc />
    public override FloppyEncoding[] Encodings => [FloppyEncoding.Mfm];

    /// <inheritdoc />
    public override CellCode Code => CellCode.Mfm;

    /// <inheritdoc />
    protected override FloppyEncoding Encoding => FloppyEncoding.Mfm;

    /// <inheritdoc />
    protected override IEnumerable<(long sync, long mark, byte value, byte[] crcPrefix)> FindMarks(Cells cells)
    {
        // Past the end by the longest field, so fields that wrap the index are read whole. The last 48 cells read are
        // kept in a shift register: three syncs in a row are A1 A1 A1.
        const ulong three = (ulong)SYNC_A1 << 32 | (ulong)SYNC_A1 << 16 | SYNC_A1;
        const ulong mask  = 0xFFFF_FFFF_FFFF;

        long  end      = cells.Length + (16384 + 64) * 16L;
        ulong register = 0;
        long  skipTo   = 0;

        for(long c = 0; c < end; c++)
        {
            register = (register << 1 | (cells[c] ? 1UL : 0)) & mask;

            // The 48 cells ending here start at c - 47
            long sync = c - 47;

            if(register != three || sync < skipTo || sync < 0) continue;

            byte mark = cells.ReadBytes(sync + 48, 1)[0];

            yield return (sync, sync + 48, mark, _prefix);

            skipTo = sync + 64;
        }
    }
}

/// <summary>Decodes IBM 3740 tracks: FM, address marks with missing clocks (C7 for ID and data marks)</summary>
public class IbmFmDecoder : IbmDecoder
{
    /// <inheritdoc />
    public override FloppyEncoding[] Encodings => [FloppyEncoding.Fm];

    /// <inheritdoc />
    public override CellCode Code => CellCode.Fm;

    /// <inheritdoc />
    protected override FloppyEncoding Encoding => FloppyEncoding.Fm;

    /// <summary>16 cells of a byte with a clock byte: clock in the even cells, data in the odd ones</summary>
    static ushort Cells(byte data, byte clock)
    {
        int word = 0;

        for(int i = 7; i >= 0; i--) word = word << 2 | (clock >> i & 1) << 1 | data >> i & 1;

        return (ushort)word;
    }


    static readonly ushort _idMark      = Cells(ID_MARK, 0xC7);
    static readonly ushort _dataMark    = Cells(DATA_MARK, 0xC7);
    static readonly ushort _deletedMark = Cells(DELETED_DATA_MARK, 0xC7);

    /// <summary>The clock cells of a byte's 16</summary>
    const uint CLOCK_CELLS = 0xAAAA;
    static readonly ushort _userMarkF9  = Cells(USER_DATA_MARK_F9, 0xC7);
    static readonly ushort _userMarkFa  = Cells(USER_DATA_MARK_FA, 0xC7);

    /// <inheritdoc />
    protected override byte[] MarkSync => [];

    /// <inheritdoc />
    protected override IEnumerable<(long sync, long mark, byte value, byte[] crcPrefix)> FindMarks(Flux.Decoders.Cells cells)
    {
        // The last 32 cells read: the byte before the mark, then the mark
        long end      = cells.Length + (16384 + 64) * 16L;
        uint register = 0;
        long skipTo   = 0;

        for(long c = 0; c < end; c++)
        {
            register = register << 1 | (cells[c] ? 1u : 0);

            // The 16 cells ending here start at c - 15
            long start = c - 15;

            if(start < skipTo || start < 0) continue;

            ushort word = (ushort)register;
            byte   mark;

            if(word == _idMark)
                mark = ID_MARK;
            else if(word == _dataMark)
                mark = DATA_MARK;
            else if(word == _deletedMark)
                mark = DELETED_DATA_MARK;
            else if(word == _userMarkF9)
                mark = USER_DATA_MARK_F9;
            else if(word == _userMarkFa)
                mark = USER_DATA_MARK_FA;
            else
                continue;

            // A mark after a byte with every clock cell does not happen by chance. Without one, as TRS-80 tracks have,
            // a byte that slipped a cell or some ones between the sync bytes and the mark, an ID mark is taken only if
            // its CRC is right: other encodings, as GCR, have the mark's cells now and then, and the IDs a controller
            // reads there are only those whose CRC it finds right
            bool synced = (register >> 16 & CLOCK_CELLS) == CLOCK_CELLS;

            if(!synced && mark == ID_MARK && Crc16([], ID_MARK, cells.ReadBytes(start + BYTE_CELLS, IdBytes)) != 0)
                continue;

            yield return (start, start, mark, []);

            skipTo = start + 16;
        }
    }
}