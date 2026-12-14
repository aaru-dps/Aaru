// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : AppleGcrDecoder.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Common part of the Apple GCR decoders: the nibble reader, the prologue scan and the track decoding.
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

/// <summary>The address field of an Apple GCR sector, as read</summary>
/// <param name="Volume">Volume number of an Apple II sector, 0 for the other encodings</param>
/// <param name="Track">Track</param>
/// <param name="Head">Side</param>
/// <param name="Sector">Sector number</param>
/// <param name="Format">Format byte of a Sony address field, 0 for the other encodings</param>
public readonly record struct AppleAddress(byte Volume, ushort Track, byte Head, ushort Sector, byte Format);

/// <summary>
///     Decodes the GCR of Apple's disks. Every sector has an address field and a data field, each after a prologue of
///     three disk bytes (D5 AA and a third one that says which field it is), and disk bytes are read as the Disk II and
///     the IWM do: the shift register is loaded when its top bit is set, so the zero cells that follow a byte (the
///     self-sync bytes of the gaps are ten cells long) are skipped. Tracks are not aligned to the index. The format
///     decoders give the prologues, the layout of the fields and their checks.
/// </summary>
/// <remarks>
///     Written from the Apple documents: "Beneath Apple DOS" (Worth and Lechner, 1981 and 1983) for the Apple II
///     formats, "Inside Macintosh" volume III and the Macintosh 400K/800K disk format notes for the Sony one. HxC
///     Floppy Emulator's documentation of the 6-and-2 track layout and its note that some disks have an extra zero cell
///     after the data prologue were consulted for the facts of the formats; the nibble reader here skips them as the
///     hardware does.
///     <para>
///         The bytes of a field are those of the sector as decoded, not the disk bytes: the data, then the check as
///         stored (and, for the Apple II, the volume of its address field). The check of the Apple II formats is a
///         running XOR of the disk bytes, which ends as the last value decoded, and the Sony one is three running
///         sums of the data: either way it is verified from the decoded bytes. A byte of a field takes
///         <see cref="FieldByteCells" /> cells, which is a little over the real number so a field's span is covered.
///     </para>
/// </remarks>
public abstract class AppleGcrDecoder : IRecoverableDecoder
{
    /// <summary>Cells of a disk byte</summary>
    protected const int NIBBLE_CELLS = 8;
    /// <summary>Second byte of every prologue</summary>
    const byte PROLOGUE_2 = 0xAA;
    /// <summary>First byte of every prologue</summary>
    const byte PROLOGUE_1 = 0xD5;
    /// <summary>Third byte of the prologue of a data field</summary>
    protected const byte DATA_MARK = 0xAD;
    /// <summary>Most zero cells the reader skips before a disk byte: a self-sync byte has two</summary>
    const int MAX_SLIP = 3;
    /// <summary>Most cells between an address field and the data field that belongs to it</summary>
    const int MAX_ID_TO_DATA_CELLS = 2400;
    /// <summary>Cells the longest field takes, to read past the end of the revolution</summary>
    const int MAX_FIELD_CELLS = 1000 * NIBBLE_CELLS;

    /// <summary>Disk bytes with a 6-bit value, of the 64 of the 6-and-2 table and the Sony format</summary>
    protected static readonly byte[] _sixBitBytes =
    [
        0x96, 0x97, 0x9A, 0x9B, 0x9D, 0x9E, 0x9F, 0xA6, 0xA7, 0xAB, 0xAC, 0xAD, 0xAE, 0xAF, 0xB2, 0xB3, 0xB4, 0xB5,
        0xB6, 0xB7, 0xB9, 0xBA, 0xBB, 0xBC, 0xBD, 0xBE, 0xBF, 0xCB, 0xCD, 0xCE, 0xCF, 0xD3, 0xD6, 0xD7, 0xD9, 0xDA,
        0xDB, 0xDC, 0xDD, 0xDE, 0xDF, 0xE5, 0xE6, 0xE7, 0xE9, 0xEA, 0xEB, 0xEC, 0xED, 0xEE, 0xEF, 0xF2, 0xF3, 0xF4,
        0xF5, 0xF6, 0xF7, 0xF9, 0xFA, 0xFB, 0xFC, 0xFD, 0xFE, 0xFF
    ];

    /// <summary>The value of a disk byte of the 6-bit table, -1 for a byte that is not in it</summary>
    protected static readonly sbyte[] _sixBitValues = Inverse(_sixBitBytes);

    /// <summary>Builds the value of every disk byte from the table of the disk bytes of each value</summary>
    protected static sbyte[] Inverse(byte[] table)
    {
        sbyte[] values = new sbyte[256];
        Array.Fill(values, (sbyte)-1);

        for(int i = 0; i < table.Length; i++) values[table[i]] = (sbyte)i;

        return values;
    }

    /// <summary>A sector as the scan found it</summary>
    protected readonly record struct Sector(
        AppleAddress Address,
        bool         AddressOk,
        long         AddressCell,
        long         DataCell,
        long         DataStart,
        byte[]       Bytes,
        bool         DataOk,
        long         End)
    {
        /// <summary>Third byte of the prologue of the data field</summary>
        public byte Mark { get; init; } = DATA_MARK;

        /// <summary>Second byte of the prologue of the data field</summary>
        public byte Second { get; init; } = PROLOGUE_2;
    }

    /// <inheritdoc />
    public abstract FloppyEncoding[] Encodings { get; }

    /// <inheritdoc />
    public abstract CheckStrength Strength { get; }

    /// <inheritdoc />
    public CellCode Code => CellCode.Gcr;

    /// <summary>Third byte of the prologue of an address field</summary>
    protected abstract byte AddressMark { get; }

    /// <summary>Bytes of data of a sector</summary>
    protected abstract int DataBytes { get; }

    /// <summary>Where the data starts in a field's bytes</summary>
    protected abstract int DataOffset { get; }

    /// <summary>Size code of the sectors: 1 for 256 bytes, 2 for 512</summary>
    protected abstract byte SizeCode { get; }

    /// <summary>Cells the recovery engine assigns to each byte of a field</summary>
    protected abstract int FieldByteCells { get; }

    /// <summary>
    ///     Reads an address field
    /// </summary>
    /// <param name="cells">Cells</param>
    /// <param name="cell">Cell where the first byte after the prologue starts</param>
    /// <param name="address">Address</param>
    /// <param name="ok">Whether its check passes</param>
    /// <param name="end">Cell where its last byte ends</param>
    /// <returns><c>false</c> if it holds bytes that cannot be of an address field of this format</returns>
    protected abstract bool ReadAddress(Cells cells, long cell, out AppleAddress address, out bool ok, out long end);

    /// <summary>Reads a data field</summary>
    /// <param name="cells">Cells</param>
    /// <param name="cell">Cell where the first byte after the prologue starts</param>
    /// <param name="extra">The volume of an Apple II address field, kept as the last byte of the field</param>
    /// <param name="ok">Whether its check passes</param>
    /// <param name="end">Cell where it ends</param>
    /// <returns>The bytes of the field: data, check, and the volume if the format has one</returns>
    protected abstract byte[] ReadData(Cells cells, long cell, byte extra, out bool ok, out long end);

    /// <inheritdoc />
    public abstract bool Verify(RecoverableField field, byte[] bytes);

    /// <summary>The byte of the address field that a field's bytes keep: the volume</summary>
    protected virtual byte Extra(AppleAddress address) => 0;

    /// <inheritdoc />
    public (int Offset, int Length) DataRange(RecoverableField field) => (DataOffset, DataBytes);

    /// <inheritdoc />
    public virtual IReadOnlyDictionary<SectorTagType, byte[]> Tags(RecoverableField field) =>
        new Dictionary<SectorTagType, byte[]>();

    /// <summary>The prologue of a field's data as recorded: D5 AA and its mark, unless the track changes them</summary>
    protected static byte[] DataPrologue(RecoverableField field) =>
        field.MarkBytes ?? [PROLOGUE_1, PROLOGUE_2, field.Mark];

    /// <summary>Reads a disk byte, skipping the zero cells before it; -1 if there is no byte there</summary>
    protected static int Nibble(Cells cells, ref long cell)
    {
        int slip = 0;

        while(!cells[cell])
        {
            if(++slip > MAX_SLIP) return -1;

            cell++;
        }

        int value = 0;

        for(int i = 0; i < NIBBLE_CELLS; i++) value = value << 1 | (cells[cell + i] ? 1 : 0);

        cell += NIBBLE_CELLS;

        return value;
    }

    /// <summary>
    ///     The prologues of the track, D5 and any two disk bytes: where each starts, its second and third bytes, and
    ///     where the next byte starts. D5 is in no table of disk bytes, so it is only found in prologues, or where a
    ///     reader lost the cells; the standard prologues have AA second.
    /// </summary>
    IEnumerable<(long start, byte second, byte third, long after)> Prologues(Cells cells)
    {
        long end      = cells.Length + MAX_FIELD_CELLS;
        uint register = 0;

        for(long c = 0; c < end; c++)
        {
            register = register << 1 | (cells[c] ? 1u : 0);

            if((register & 0xFF) != PROLOGUE_1 || c < 7) continue;

            long next   = c + 1;
            int  second = Nibble(cells, ref next);

            if(second < 0) continue;

            int third = Nibble(cells, ref next);

            if(third < 0) continue;

            yield return (c - 7, (byte)second, (byte)third, next);
        }
    }

    /// <summary>
    ///     Whether the decoder learns the prologues of a track that has none of the standard ones. Copy protected Apple
    ///     II disks change them, per track or per sector, keeping the layout of the fields: the third byte of the
    ///     address prologue, or the second and third of the data one (D5 AD AA instead of D5 AA AD, on a DOS 3.3 disk
    ///     of the corpus, the Gotek DSKA0231).
    /// </summary>
    protected virtual bool LearnMarks => false;

    /// <summary>
    ///     The sectors of the track, as they are found: an address field with the data field that follows it, or
    ///     alone if none does. A data field with no address field before it has no address to be read by. If the
    ///     format allows (<see cref="LearnMarks" />) and the track has no address field with the standard third byte,
    ///     the third byte that precedes the most address fields that check is the one of the track, and any other
    ///     prologue after sync bytes and an address field starts its data field.
    /// </summary>
    protected IEnumerable<Sector> Sectors(Cells cells)
    {
        List<(long start, byte second, byte third, long after)> hits = Prologues(cells).ToList();

        byte mark = AddressMark;

        if(LearnMarks)
        {
            Dictionary<byte, int> checks = [];
            bool                  usual  = false;

            foreach((long start, byte second, byte third, long after) in hits)
            {
                if(start >= cells.Length || second != PROLOGUE_2 || third == DATA_MARK) continue;

                if(!ReadAddress(cells, after, out _, out bool ok, out _) || !ok) continue;

                if(third == AddressMark)
                {
                    usual = true;

                    break;
                }

                checks.TryGetValue(third, out int n);
                checks[third] = n + 1;
            }

            if(!usual && checks.Count > 0) mark = checks.MaxBy(static c => c.Value).Key;
        }

        (AppleAddress address, bool ok, long cell, long after, long end)? pending = null;
        long                                                           skipTo  = 0;

        foreach((long start, byte second, byte third, long after) in hits)
        {
            bool isAddress = second == PROLOGUE_2 && third == mark;

            // Marks found past the end belong to fields that start after the index again, but for the data field of an
            // address field before it: tracks are not aligned to the index, so a sector may be written across it
            if(start >= cells.Length && (isAddress || pending is null)) break;

            if(start < skipTo) continue;

            if(isAddress)
            {
                if(pending is { } alone)
                {
                    yield return new Sector(alone.address, alone.ok, alone.cell, -1, -1, null, false, alone.after);
                }

                pending = null;

                if(!ReadAddress(cells, after, out AppleAddress address, out bool ok, out long addressEnd)) continue;

                pending = (address, ok, start, after, addressEnd);
                skipTo  = addressEnd;

                continue;
            }

            // Without learning, only the standard prologue starts a data field; with it, any other that follows sync
            // bytes, as those that happen in the data of the fields are not preceded by them
            if((second != PROLOGUE_2 || third != DATA_MARK) && (!LearnMarks || !AfterSync(cells, start))) continue;

            if(pending is not { } id || start - id.cell > MAX_ID_TO_DATA_CELLS)
            {
                if(pending is { } stale)
                {
                    yield return new Sector(stale.address, stale.ok, stale.cell, -1, -1, null, false, stale.after);
                }

                pending = null;

                continue;
            }

            byte[] bytes = ReadData(cells, after, Extra(id.address), out bool dataOk, out long end);

            yield return new Sector(id.address, id.ok, id.cell, start, after, bytes, dataOk, end)
            {
                Mark   = third,
                Second = second
            };

            pending = null;
            skipTo  = end;
        }

        if(pending is { } last)
            yield return new Sector(last.address, last.ok, last.cell, -1, -1, null, false, last.after);
    }

    /// <summary>
    ///     Whether a self-sync byte, FF and its zero cells, ends right before a cell. Tracks made by software, as HxC's
    ///     images, may write the sync bytes as plain FF, with no zero cells.
    /// </summary>
    static bool AfterSync(Cells cells, long cell)
    {
        // The sync bytes before the first cells were read before the index, at the end of the revolution
        if(cell < MAX_SLIP + NIBBLE_CELLS) cell += cells.Length;

        for(int zeros = 0; zeros <= MAX_SLIP; zeros++)
        {
            bool sync = true;

            for(int i = 1; i <= zeros && sync; i++) sync = !cells[cell - i];

            for(int i = zeros + 1; i <= zeros + NIBBLE_CELLS && sync; i++) sync = cells[cell - i];

            if(sync) return true;
        }

        return false;
    }

    /// <summary>The key of a sector: its address, as the recovery engine tells fields apart</summary>
    string Key(AppleAddress address) => $"{address.Track}/{address.Head}/{address.Sector}/{SizeCode}";

    /// <inheritdoc />
    public RecoverableField[] Fields(byte[] bits, uint length, long available = 0)
    {
        if(length == 0) return [];

        Cells                   cells       = new(bits, length, available);
        List<RecoverableField>  fields      = [];
        Dictionary<string, int> occurrences = [];

        foreach(Sector sector in Sectors(cells))
        {
            // Only a data field after a good address field has an address to vote and repair by
            if(sector.Bytes is null || !sector.AddressOk) continue;

            string key = Key(sector.Address);
            occurrences.TryGetValue(key, out int n);
            occurrences[key] = n + 1;

            fields.Add(new RecoverableField($"{key}#{n}", sector.DataCell, sector.DataStart, FieldByteCells,
                                            sector.Mark, sector.Bytes, sector.DataOk)
            {
                IdCell    = sector.AddressCell,
                MarkBytes = [PROLOGUE_1, sector.Second, sector.Mark]
            });
        }

        return fields.ToArray();
    }

    /// <inheritdoc />
    public byte[] ReadField(byte[] bits, uint length, RecoverableField field, long available = 0) =>
        ReadData(new Cells(bits, length, available), field.DataCell, field.Bytes[^1], out _, out _);

    /// <inheritdoc />
    public ErrorNumber Decode(BitstreamInfo info, byte[] bits, uint[] indexOffsets, byte[] weakMask,
                              out FloppyTrackInfo track, out FloppySectorInfo[] sectors, out byte[] data)
    {
        track   = default(FloppyTrackInfo);
        sectors = [];
        data    = [];

        if(bits is null || info.BitLength == 0) return ErrorNumber.InvalidArgument;

        Cells                  cells  = new(bits, info.BitLength);
        List<FloppySectorInfo> found  = [];
        List<byte>             buffer = [];

        foreach(Sector sector in Sectors(cells))
        {
            FloppySectorInfo entry = new()
            {
                BitOffset  = (uint)sector.AddressCell,
                IdCylinder = sector.Address.Track,
                IdHead     = sector.Address.Head,
                IdSector   = sector.Address.Sector,
                IdSizeCode = SizeCode,
                IdFormat   = sector.Address.Format,
                Flags      = FloppySectorFlags.NoSizeCode,
                Status     = SectorStatus.NotDumped
            };

            if(!sector.AddressOk) entry.Flags |= FloppySectorFlags.IdCrcError;

            if(sector.Bytes is null)
            {
                entry.Flags |= FloppySectorFlags.NoDataField;
                found.Add(entry);

                continue;
            }

            entry.DataBitOffset = (uint)sector.DataCell;
            entry.Offset        = (uint)buffer.Count;
            entry.Length        = (uint)DataBytes;

            if(!sector.DataOk) entry.Flags |= FloppySectorFlags.DataCrcError;

            if(sector.End > info.BitLength) entry.Flags |= FloppySectorFlags.DataWrapsIndex;

            if(weakMask is not null && Weak(weakMask, info.BitLength, sector.DataCell, sector.End))
                entry.Flags |= FloppySectorFlags.Weak;

            entry.Status = sector.DataOk && sector.AddressOk ? SectorStatus.Dumped : SectorStatus.Errored;

            buffer.AddRange(sector.Bytes.AsSpan(DataOffset, DataBytes).ToArray());
            found.Add(entry);
        }

        // An address field's checksum is 8 bits: one in 256 of the prologues found in other encodings' data passes. A
        // track is taken as Apple's when a data field checks too, or when more than one address field does
        if(!found.Any(static s => s.Status == SectorStatus.Dumped) &&
           found.Count(static s => (s.Flags & FloppySectorFlags.IdCrcError) == 0) < 2)
            return ErrorNumber.NoData;

        double cellTime = info.NominalCellTime > 0 ? info.NominalCellTime / 1000.0 : 0;

        track = new FloppyTrackInfo
        {
            Head         = info.Head,
            Track        = info.Track,
            SubTrack     = info.SubTrack,
            Encoding     = Encodings[0],
            SectorCount  = (ushort)found.Count,
            DataRateKbps = cellTime > 0 ? (ushort)Math.Round(1e6 / (2 * cellTime)) : (ushort)0,
            Rpm          = cellTime > 0 ? (ushort)Math.Round(60e9 / (info.BitLength * cellTime)) : (ushort)0
        };

        sectors = found.ToArray();
        data    = buffer.ToArray();

        return ErrorNumber.NoError;
    }

    /// <summary>Whether any cell of a range, wrapping at the end of the track, is weak</summary>
    static bool Weak(byte[] mask, uint length, long from, long to)
    {
        for(long c = from; c < to; c++)
        {
            long i = c % length;

            if((mask[i >> 3] & 0x80 >> (int)(i & 7)) != 0) return true;
        }

        return false;
    }

    /// <summary>The value of a 4-and-4 encoded byte of an address field; -1 if a byte is not one</summary>
    protected static int FourAndFour(int odd, int even) =>
        odd < 0 || even < 0 || (odd & 0xAA) != 0xAA || (even & 0xAA) != 0xAA
            ? -1
            : (odd & 0x55) << 1 | even & 0x55;
}