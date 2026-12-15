// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : SectorScanDecoder.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Common part of the decoders of formats that list their sectors from one scan of the track.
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

using System;
using System.Collections.Generic;
using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Flux.Recovery;

namespace Aaru.Flux.Decoders;

/// <summary>
///     Decodes the soft-sectored formats whose layout is not IBM's: each finds the sectors of a track in one scan of
///     its cells, as the recovery engine's fields, and the track is decoded from them. A sector is listed only with an
///     address that checks, or with no address field of its own (the format's numbering then comes from its data or
///     the physical track); its data field is what the recovery engine votes on and repairs.
/// </summary>
public abstract class SectorScanDecoder : IRecoverableDecoder
{
    /// <summary>A data field found by the scan</summary>
    /// <param name="Cylinder">
    ///     Cylinder of its address, <see cref="HardSectorDecoder.NO_CYLINDER" /> if none recorded
    /// </param>
    /// <param name="Head">Head of its address, <see cref="HardSectorDecoder.NO_HEAD" /> if none recorded</param>
    /// <param name="Sector">Sector number</param>
    /// <param name="SizeCode">Size code, the recorded one or the one of its size</param>
    /// <param name="Mark">
    ///     Data mark as the engine sees it: <c>0xF8</c> for a deleted sector, other values for normal ones
    /// </param>
    /// <param name="IdCell">Cell where its address field starts, -1 if it has none</param>
    /// <param name="FirstCell">Cell where its data field starts, its sync included</param>
    /// <param name="DataCell">Cell where the bytes the check covers start</param>
    /// <param name="ByteCells">Cells per byte of the field</param>
    /// <param name="Bytes">The bytes the check covers, the check included</param>
    /// <param name="Valid">Whether they check</param>
    protected readonly record struct Found(
        int    Cylinder,
        int    Head,
        int    Sector,
        int    SizeCode,
        byte   Mark,
        long   IdCell,
        long   FirstCell,
        long   DataCell,
        int    ByteCells,
        byte[] Bytes,
        bool   Valid)
    {
        /// <summary>The bytes of the data mark as recorded, for the data mark tag; <c>null</c> if none</summary>
        public byte[] MarkBytes { get; init; }
    }

    /// <inheritdoc />
    public abstract FloppyEncoding[] Encodings { get; }

    /// <inheritdoc />
    public abstract CellCode Code { get; }

    /// <inheritdoc />
    public abstract CheckStrength Strength { get; }

    /// <summary>Encoding of the tracks this decoder reads</summary>
    protected abstract FloppyEncoding Encoding { get; }

    /// <summary>The data fields of a track, in the order they are found</summary>
    /// <param name="cells">The cells of the track</param>
    /// <returns>The fields</returns>
    protected abstract IEnumerable<Found> Scan(Cells cells);

    /// <inheritdoc />
    public abstract byte[] ReadField(byte[] bits, uint length, RecoverableField field, long available = 0);

    /// <inheritdoc />
    public abstract bool Verify(RecoverableField field, byte[] bytes);

    /// <inheritdoc />
    public abstract (int Offset, int Length) DataRange(RecoverableField field);

    /// <summary>Whether a sector's size code was recorded: if not, the one given is derived from its size</summary>
    protected virtual bool HasSizeCode => true;

    /// <inheritdoc />
    public virtual FloppySectorFlags SectorFlags(RecoverableField field) =>
        HasSizeCode ? FloppySectorFlags.None : FloppySectorFlags.NoSizeCode;

    /// <inheritdoc />
    public virtual IReadOnlyDictionary<SectorTagType, byte[]> Tags(RecoverableField field) =>
        field.MarkBytes is null
            ? new Dictionary<SectorTagType, byte[]>()
            : new Dictionary<SectorTagType, byte[]>
            {
                [SectorTagType.FloppyDataMark] = field.MarkBytes
            };

    /// <summary>The size code of a size: the smallest of IBM's that holds it</summary>
    protected static int SizeCodeOf(int size)
    {
        int code = 0;

        while(128 << code < size && code < 7) code++;

        return code;
    }

    /// <inheritdoc />
    public RecoverableField[] Fields(byte[] bits, uint length, long available = 0)
    {
        if(length == 0 || bits is null) return [];

        Cells                   cells       = new(bits, length, available);
        List<RecoverableField>  fields      = [];
        Dictionary<string, int> occurrences = [];

        foreach(Found found in Scan(cells))
        {
            if(found.FirstCell >= length) break;

            string address = $"{found.Cylinder}/{found.Head}/{found.Sector}/{found.SizeCode}";

            occurrences.TryGetValue(address, out int n);
            occurrences[address] = n + 1;

            fields.Add(new RecoverableField($"{address}#{n}", found.FirstCell, found.DataCell, found.ByteCells,
                                            found.Mark, found.Bytes, found.Valid)
            {
                IdCell    = found.IdCell,
                MarkBytes = found.MarkBytes
            });
        }

        return fields.ToArray();
    }

    /// <summary>
    ///     Whether a bitstream that stores every cell twice, as HFE does with FM, is read too: from every other cell,
    ///     in either phase, when the cells as stored give nothing
    /// </summary>
    protected virtual bool ReadsDoubledCells => false;

    /// <inheritdoc />
    public ErrorNumber Decode(BitstreamInfo info, byte[] bits, uint[] indexOffsets, byte[] weakMask,
                              out FloppyTrackInfo track, out FloppySectorInfo[] sectors, out byte[] data)
    {
        ErrorNumber errno = DecodeCells(info, bits, indexOffsets, out track, out sectors, out data);

        if(errno != ErrorNumber.NoData || !ReadsDoubledCells || info.BitLength < 2) return errno;

        int best = -1;

        for(uint phase = 0; phase < 2; phase++)
        {
            uint   length = (info.BitLength - phase) / 2;
            byte[] halved = IbmDecoder.Halve(bits, length, phase);

            BitstreamInfo half = info;
            half.BitLength       = length;
            half.NominalCellTime = info.NominalCellTime * 2;

            if(DecodeCells(half, halved, indexOffsets?.Select(static o => o / 2).ToArray(),
                           out FloppyTrackInfo halfTrack, out FloppySectorInfo[] halfSectors, out byte[] halfData) !=
               ErrorNumber.NoError)
                continue;

            int good = halfSectors.Count(static s => s.Status == SectorStatus.Dumped);

            if(good <= best) continue;

            // Placed on the cells as stored
            for(int s = 0; s < halfSectors.Length; s++)
            {
                halfSectors[s].BitOffset     = halfSectors[s].BitOffset     * 2 + phase;
                halfSectors[s].DataBitOffset = halfSectors[s].DataBitOffset * 2 + phase;
            }

            best    = good;
            track   = halfTrack;
            sectors = halfSectors;
            data    = halfData;
            errno   = ErrorNumber.NoError;
        }

        return errno;
    }

    /// <summary>Decodes the track from its cells as they are given</summary>
    ErrorNumber DecodeCells(BitstreamInfo info, byte[] bits, uint[] indexOffsets, out FloppyTrackInfo track,
                            out FloppySectorInfo[] sectors, out byte[] data)
    {
        track   = default(FloppyTrackInfo);
        sectors = [];
        data    = [];

        if(bits is null || info.BitLength == 0) return ErrorNumber.InvalidArgument;

        RecoverableField[] fields = Fields(bits, info.BitLength);

        // A lone field whose check fails is what another encoding's data, or a protection track's noise, gives by
        // chance: a track is taken when a field checks, when more than one is found, as on a damaged track, or when
        // its address field checked, as on a damaged track of formats of one sector a track
        if(fields.Length == 0 || fields.Length == 1 && !fields[0].Valid && fields[0].IdCell < 0)
            return ErrorNumber.NoData;

        List<FloppySectorInfo> found  = [];
        List<byte>             buffer = [];

        foreach(RecoverableField field in fields)
        {
            string[] address  = field.Key[..field.Key.LastIndexOf('#')].Split('/');
            ushort   cylinder = ushort.Parse(address[0]);
            byte     head     = byte.Parse(address[1]);

            (int offset, int size) = DataRange(field);

            FloppySectorFlags flags = SectorFlags(field);

            if(!field.Valid) flags |= FloppySectorFlags.DataCrcError;

            if(field.Mark == 0xF8) flags |= FloppySectorFlags.DeletedMark;

            if(field.DataCell + (long)field.Bytes.Length * field.ByteCells > info.BitLength)
                flags |= FloppySectorFlags.DataWrapsIndex;

            found.Add(new FloppySectorInfo
            {
                BitOffset     = (uint)(field.IdCell >= 0 ? field.IdCell : field.FirstCell),
                DataBitOffset = (uint)field.FirstCell,
                Offset        = (uint)buffer.Count,
                Length        = (uint)size,
                IdCylinder    = cylinder == HardSectorDecoder.NO_CYLINDER ? info.Track : cylinder,
                IdHead        = head     == HardSectorDecoder.NO_HEAD ? (byte)info.Head : head,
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
            Flags        = indexOffsets?.Length > 1 ? FloppyTrackFlags.HardSectored : FloppyTrackFlags.None,
            SectorCount  = (ushort)found.Count,
            DataRateKbps = cellTime > 0 ? (ushort)Math.Round(1e6 / (2 * cellTime)) : (ushort)0,
            Rpm          = cellTime > 0 ? (ushort)Math.Round(60e9 / (info.BitLength * cellTime)) : (ushort)0
        };

        sectors = found.ToArray();
        data    = buffer.ToArray();

        return ErrorNumber.NoError;
    }

    /// <summary>
    ///     Cells where a 32-cell pattern is found on the track, from its start to past its end by a field's length, so
    ///     fields written across the index are read whole
    /// </summary>
    /// <param name="cells">The cells</param>
    /// <param name="pattern">The pattern, first cell in the most significant bit</param>
    /// <param name="past">Cells to look past the end of the track</param>
    /// <returns>The cell where each match starts</returns>
    protected static IEnumerable<long> Find(Cells cells, uint pattern, long past)
    {
        long end      = cells.Length + past;
        uint register = 0;
        long skipTo   = 0;

        for(long c = 0; c < end; c++)
        {
            register = register << 1 | (cells[c] ? 1u : 0);

            long start = c - 31;

            if(register != pattern || start < skipTo || start < 0) continue;

            yield return start;

            skipTo = start + 32;
        }
    }
}