// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : HardSectorDecoder.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     The base of the decoders of hard-sectored disks: sectors told by the holes, a sync after a run of zeros.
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
using Aaru.CommonTypes.Structs;
using Aaru.Flux.Recovery;

namespace Aaru.Flux.Decoders;

/// <summary>
///     Decodes the tracks of hard-sectored disks. Each sector starts at a sector hole, which the controller of these
///     systems waits for before it writes or reads: a run of zero bits, the preamble, then a sync byte that starts with
///     a one, then the sector's bytes and a check. The holes number the sectors where the sector has no address of its
///     own (North Star), and tell where to look for the sync: the first one after a hole is the sector's, whatever its
///     data holds. Without the holes, as in an image that did not store them, the syncs are taken in order and only
///     those whose check passes are read, as any run of zeros followed by a one would be one, and so is a track with
///     holes none of whose sectors check.
/// </summary>
public abstract class HardSectorDecoder : IRecoverableDecoder
{
    /// <summary>Cylinder given in a field's key where the sector has none recorded: the physical track's</summary>
    public const ushort NO_CYLINDER = ushort.MaxValue;

    /// <summary>Head given in a field's key where the sector has none recorded: the physical head's</summary>
    public const byte NO_HEAD = 255;

    /// <summary>Cells per byte of the encodings: a clock cell and a data cell per bit</summary>
    protected const int BYTE_CELLS = 16;

    /// <inheritdoc />
    public abstract FloppyEncoding[] Encodings { get; }

    /// <inheritdoc />
    public abstract CellCode Code { get; }

    /// <inheritdoc />
    public abstract CheckStrength Strength { get; }

    /// <summary>Encoding of the tracks this decoder reads</summary>
    protected abstract FloppyEncoding Encoding { get; }

    /// <summary>Zero bits that must come before a sync for it to be taken as one</summary>
    protected abstract int PreambleBits { get; }

    /// <summary>
    ///     Reads the sector whose sync starts at a cell
    /// </summary>
    /// <param name="cells">The cells of the track</param>
    /// <param name="start">Cell where the sync starts: the first one bit after the zeros</param>
    /// <param name="ordinal">
    ///     Sector holes counted from the index to the one this sector starts at, or <c>-1</c> if the holes are not
    ///     known
    /// </param>
    /// <param name="limit">Cell where the sector's window ends, the next hole or the end of the track</param>
    /// <returns>The sector, or <c>null</c> if what starts there is not one of this format</returns>
    protected abstract Sector? Read(Cells cells, long start, int ordinal, long limit);

    /// <summary>The bytes of a sector's data field, and where they are</summary>
    /// <param name="Address">Cylinder, head, sector and size code of the key, as <c>c/h/s/n</c></param>
    /// <param name="Mark">Sync or address mark byte</param>
    /// <param name="Start">Cell where the sector's sync, its first field, starts</param>
    /// <param name="IdStart">Cell where the address field starts, if it is not the data field; -1</param>
    /// <param name="DataCell">Cell where the bytes the check covers start</param>
    /// <param name="Bytes">The bytes the check covers, the check itself included</param>
    /// <param name="Valid">Whether the check passes</param>
    protected readonly record struct Sector(
        string Address,
        byte   Mark,
        long   Start,
        long   IdStart,
        long   DataCell,
        byte[] Bytes,
        bool   Valid);

    /// <inheritdoc />
    public abstract bool Verify(RecoverableField field, byte[] bytes);

    /// <summary>Where a field's data is in its bytes, which hold its address and check besides the data</summary>
    /// <param name="field">The field</param>
    /// <returns>Offset and length of the data</returns>
    public abstract (int Offset, int Length) DataRange(RecoverableField field);

    /// <inheritdoc />
    public RecoverableField[] Fields(byte[] bits, uint length, long available = 0) =>
        Fields(bits, length, available, []);

    /// <inheritdoc />
    public RecoverableField[] Fields(byte[] bits, uint length, long available, uint[] sectorHoles)
    {
        if(length == 0 || bits is null) return [];

        Cells                   cells       = new(bits, length, available);
        List<RecoverableField>  fields      = [];
        Dictionary<string, int> occurrences = [];
        bool                    holes       = sectorHoles is { Length: > 0 };

        void Add(Sector sector)
        {
            // Without the holes, a sync is any run of zeros and a one: only those that check are sectors
            if(!holes && !sector.Valid) return;

            occurrences.TryGetValue(sector.Address, out int n);
            occurrences[sector.Address] = n + 1;

            fields.Add(new RecoverableField($"{sector.Address}#{n}",
                                            sector.Start,
                                            sector.DataCell,
                                            BYTE_CELLS,
                                            sector.Mark,
                                            sector.Bytes,
                                            sector.Valid)
            {
                IdCell = sector.IdStart
            });
        }

        if(holes)
        {
            for(int k = 0; k < sectorHoles.Length; k++)
            {
                long from = sectorHoles[k];
                long to   = k + 1 < sectorHoles.Length ? sectorHoles[k + 1] : length + sectorHoles[0];

                for(long at = from; at < to;)
                {
                    long start = FindSync(cells, at, to, PreambleBits);

                    if(start < 0) break;

                    Sector? sector = Read(cells, start, k, to);

                    if(sector is null)
                    {
                        at = start + 2;

                        continue;
                    }

                    Add(sector.Value);

                    break;
                }
            }

            // A run of zeros and a sync-like byte is not rare in other encodings: a track none of whose sectors check
            // is
            // not this format's, or is too damaged to tell
            return fields.Any(static f => f.Valid) ? fields.ToArray() : [];
        }

        for(long at = 0; at < length;)
        {
            long start = FindSync(cells, at, length, PreambleBits);

            if(start < 0) break;

            Sector? sector = Read(cells, start, fields.Count, length + 64L * BYTE_CELLS);

            if(sector is null)
            {
                at = start + 2;

                continue;
            }

            Add(sector.Value);

            at = sector.Value.DataCell + sector.Value.Bytes.Length * (long)BYTE_CELLS;
        }

        return fields.ToArray();
    }

    /// <inheritdoc />
    public virtual byte[] ReadField(byte[] bits, uint length, RecoverableField field, long available = 0) =>
        new Cells(bits, length, available).ReadBytes(field.DataCell, field.Bytes.Length);

    /// <summary>
    ///     Finds the first sync after a run of zero bits: FM and MFM alike write a zero as a clock and a data cell 1
    ///     and
    ///     0, so a run of zeros is cells 10 10 10, and the first one bit after it is the first cell pair with a 1 in
    ///     its
    ///     data cell. The run is counted in both phases of the cells, as the byte boundary is not known.
    /// </summary>
    /// <param name="cells">The cells</param>
    /// <param name="from">First cell to look at</param>
    /// <param name="to">Cell where to stop</param>
    /// <param name="zeroBits">Zero bits the run must have</param>
    /// <returns>The cell where the one bit starts, -1 if there is none</returns>
    protected static long FindSync(Cells cells, long from, long to, int zeroBits)
    {
        int run0 = 0;
        int run1 = 0;

        for(long c = from; c < to; c++)
        {
            bool clock = cells[c];
            bool data  = cells[c + 1];

            if((c & 1) == 0)
            {
                if(clock && !data)
                {
                    run0++;

                    continue;
                }

                if(data && run0 >= zeroBits) return c;

                run0 = 0;
            }
            else
            {
                if(clock && !data)
                {
                    run1++;

                    continue;
                }

                if(data && run1 >= zeroBits) return c;

                run1 = 0;
            }
        }

        return -1;
    }

    /// <summary>
    ///     The check of North Star and Heath: zero, then each byte exclusive ORed into it and the result rotated one
    ///     bit to the left
    /// </summary>
    /// <param name="bytes">The bytes</param>
    /// <returns>The check</returns>
    protected static byte RotateXor(ReadOnlySpan<byte> bytes)
    {
        int check = 0;

        foreach(byte b in bytes)
        {
            check ^= b;
            check =  (check << 1 | check >> 7) & 0xFF;
        }

        return (byte)check;
    }

    /// <summary>
    ///     The sum with carry of Micropolis: each byte added to the accumulator and the carry of the last
    ///     add
    /// </summary>
    /// <param name="bytes">The bytes</param>
    /// <returns>The check</returns>
    protected static byte SumWithCarry(ReadOnlySpan<byte> bytes)
    {
        int sum = 0;

        foreach(byte b in bytes) sum = (sum & 0xFF) + b + (sum >> 8);

        return (byte)sum;
    }

    /// <inheritdoc />
    public ErrorNumber Decode(BitstreamInfo info, byte[] bits, uint[] indexOffsets, byte[] weakMask,
                              out FloppyTrackInfo track, out FloppySectorInfo[] sectors, out byte[] data)
    {
        track   = default(FloppyTrackInfo);
        sectors = [];
        data    = [];

        if(bits is null || info.BitLength == 0) return ErrorNumber.InvalidArgument;

        // The index first, then the sector holes
        uint[] holes = indexOffsets is { Length: > 1 } ? indexOffsets[1..] : [];

        RecoverableField[] fields = Fields(bits, info.BitLength, 0, holes);

        if(fields.Length == 0) return ErrorNumber.NoData;

        List<FloppySectorInfo> found  = [];
        List<byte>             buffer = [];

        foreach(RecoverableField field in fields)
        {
            string[] address = field.Key[..field.Key.LastIndexOf('#')].Split('/');
            ushort   cylinder = ushort.Parse(address[0]);
            byte     head     = byte.Parse(address[1]);

            (int offset, int size) = DataRange(field);

            FloppySectorFlags flags = field.Valid ? FloppySectorFlags.None : FloppySectorFlags.DataCrcError;

            if(field.DataCell + (long)field.Bytes.Length * BYTE_CELLS > info.BitLength)
                flags |= FloppySectorFlags.DataWrapsIndex;

            found.Add(new FloppySectorInfo
            {
                BitOffset     = (uint)(field.IdCell >= 0 ? field.IdCell : field.FirstCell),
                DataBitOffset = (uint)field.FirstCell,
                Offset        = (uint)buffer.Count,
                Length        = (uint)size,
                IdCylinder    = cylinder == NO_CYLINDER ? info.Track : cylinder,
                IdHead        = head     == NO_HEAD ? (byte)info.Head : head,
                IdSector      = ushort.Parse(address[2]),
                IdSizeCode    = byte.Parse(address[3]),
                Flags         = flags,
                Status        = field.Valid ? SectorStatus.Dumped : SectorStatus.Errored,
                TwinIndex     = uint.Parse(field.Key[(field.Key.LastIndexOf('#') + 1)..])
            });

            buffer.AddRange(field.Bytes.AsSpan(offset, size).ToArray());
        }

        double cellTime = info.NominalCellTime > 0 ? info.NominalCellTime / 1000.0 : 0;

        track = new FloppyTrackInfo
        {
            Head         = info.Head,
            Track        = info.Track,
            SubTrack     = info.SubTrack,
            Encoding     = Encoding,
            Flags        = holes.Length > 0 ? FloppyTrackFlags.HardSectored : FloppyTrackFlags.None,
            SectorCount  = (ushort)found.Count,
            DataRateKbps = cellTime > 0 ? (ushort)Math.Round(1e6 / (2 * cellTime)) : (ushort)0,
            Rpm          = cellTime > 0 ? (ushort)Math.Round(60e9 / (info.BitLength * cellTime)) : (ushort)0
        };

        sectors = found.ToArray();
        data    = buffer.ToArray();

        return ErrorNumber.NoError;
    }
}