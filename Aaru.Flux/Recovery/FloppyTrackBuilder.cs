// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FloppyTrackBuilder.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Builds the floppy track an image stores from what the recovery engine made of it.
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
using Aaru.Flux.Decoders;

namespace Aaru.Flux.Recovery;

/// <summary>A track as an image stores it: its sectors in physical order, their data, and the weak masks of some</summary>
/// <param name="Info">The track</param>
/// <param name="Sectors">Its sectors, in physical order, each locating its data in <paramref name="Data" /></param>
/// <param name="Data">The data of every sector</param>
/// <param name="WeakMasks">
///     By sector, in physical order, its weak mask: one bit per bit of data, set where it reads differently on every
///     revolution
/// </param>
/// <param name="Tags">By sector, in physical order, the tags it holds besides its data, such as an Amiga label</param>
public sealed record FloppyTrack(
    FloppyTrackInfo                                                   Info,
    FloppySectorInfo[]                                                Sectors,
    byte[]                                                            Data,
    IReadOnlyDictionary<uint, byte[]>                                 WeakMasks,
    IReadOnlyDictionary<uint, IReadOnlyDictionary<SectorTagType, byte[]>> Tags);

/// <summary>Builds the track an image stores from what the recovery engine made of it</summary>
public static class FloppyTrackBuilder
{
    /// <summary>Most a measured rate or speed can be from a standard one, as a fraction of it, to be taken as it</summary>
    const double NOMINAL_TOLERANCE = 0.03;

    /// <summary>Data rates of floppy controllers, in kbit/s</summary>
    static readonly ushort[] _dataRates = [125, 150, 250, 300, 500, 1000];

    /// <summary>Standard rotation speeds, in revolutions per minute</summary>
    static readonly ushort[] _speeds = [150, 300, 360];

    /// <summary>
    ///     The track, its sectors in physical order with their address fields as recorded. Recovered sectors are dumped;
    ///     weak, failed and written over ones are errored, their data as read on the revolution and by the decoder the
    ///     track's bitstream comes from. A track with no recorded data is unformatted.
    /// </summary>
    /// <param name="result">What the engine made of the track</param>
    /// <param name="head">Physical head</param>
    /// <param name="track">Physical track</param>
    /// <param name="subTrack">Quarter or half step, 0 normally</param>
    /// <param name="revolutions">The revolutions it was made from, for the rotation speed</param>
    /// <returns>The track</returns>
    public static FloppyTrack Build(TrackRecoveryResult result, uint head, ushort track, byte subTrack,
                                    IReadOnlyList<Revolution> revolutions)
    {
        FloppyEncoding encoding = result.Decoder?.Encodings.FirstOrDefault() ?? FloppyEncoding.Unknown;
        double         turn     = revolutions.Count > 0 ? revolutions.Average(static r => r.Duration) : 0;

        IRecoverableDecoder decoder = result.Decoder;

        List<(long at, long end, FloppySectorInfo info, byte[] data, byte[] weak,
            IReadOnlyDictionary<SectorTagType, byte[]> tags)> sectors = [];

        foreach((string key, RecoveredField field) in result.Fields)
        {
            sectors.Add(Sector(key, field.Field, field.Bytes, SectorStatus.Dumped, FloppySectorFlags.None, null,
                               decoder, field.Bytes.Length, head, track));
        }

        foreach((string key, WeakField weak) in result.Weak)
        {
            (int offset, int size) = Range(decoder, weak.Field, weak.Bytes);
            byte[] mask = new byte[size];

            // The weak bytes counted in the field's bytes, which may hold more than the data
            for(int i = weak.FirstByte; i <= weak.LastByte; i++)
            {
                if(i - offset >= 0 && i - offset < size) mask[i - offset] = 0xFF;
            }

            sectors.Add(Sector(key, weak.Field, weak.Bytes, SectorStatus.Errored,
                               FloppySectorFlags.DataCrcError | FloppySectorFlags.Weak, mask, decoder,
                               weak.Bytes.Length, head, track));
        }

        foreach((string key, UnrecoveredField data) in result.Unrecovered)
        {
            sectors.Add(Sector(key, data.Field, data.Bytes, SectorStatus.Errored, FloppySectorFlags.DataCrcError,
                               null, decoder, data.OnMedium, head, track));
        }

        sectors.Sort(static (x, y) => x.at.CompareTo(y.at));

        List<byte>              buffer = [];
        Dictionary<uint, byte[]> masks = [];
        Dictionary<uint, IReadOnlyDictionary<SectorTagType, byte[]>> tags = [];
        FloppySectorInfo[]      infos  = new FloppySectorInfo[sectors.Count];

        for(int i = 0; i < sectors.Count; i++)
        {
            FloppySectorInfo info = sectors[i].info;
            info.Offset = (uint)buffer.Count;

            // A sector's own encoding is only given on tracks of several: unknown is the track's
            info.Encoding = FloppyEncoding.Unknown;

            if(result.Bitstream != null && sectors[i].end > result.Bitstream.Length)
                info.Flags |= FloppySectorFlags.DataWrapsIndex;

            buffer.AddRange(sectors[i].data);
            infos[i] = info;

            if(sectors[i].weak != null) masks[(uint)i] = sectors[i].weak;

            if(sectors[i].tags is { Count: > 0 }) tags[(uint)i] = sectors[i].tags;
        }

        // A bit is two cells in FM and MFM, whose cell is a half bit, and one in GCR
        int cellsPerBit = decoder?.Code.Family == EncodingFamily.Gcr ? 1 : 2;

        FloppyTrackFlags flags = result.Signal.Content == TrackContent.NoRecordedData
                                     ? FloppyTrackFlags.Unformatted
                                     : FloppyTrackFlags.None;

        // Sector holes: the sectors are told by them, not by the address marks alone
        if(result.Bitstream is { SectorHoles.Length: > 0 }) flags |= FloppyTrackFlags.HardSectored;

        // Atari 8-bit drives record the data inverted: the sectors hold it as the system reads it
        if(encoding.RecordsInverted()) flags |= FloppyTrackFlags.Inverted;

        FloppyTrackInfo trackInfo = new()
        {
            Head         = head,
            Track        = track,
            SubTrack     = subTrack,
            Encoding     = encoding,
            Flags        = flags,
            SectorCount  = (ushort)infos.Length,
            DataRateKbps = result.CellTime > 0 ? NominalDataRate(1e6 / (cellsPerBit * result.CellTime)) : (ushort)0,
            Rpm          = turn > 0 ? NominalRpm(60e9 / turn) : (ushort)0
        };

        return new FloppyTrack(trackInfo, infos, buffer.ToArray(), masks, tags);
    }

    /// <summary>
    ///     The standard value a measured one stands for, the track info keeping the controller's data rate and the drive's
    ///     speed as the image formats do; the measurement itself is the dump's metadata. A value far from every standard
    ///     one, as a variable speed drive's, is kept as measured.
    /// </summary>
    /// <param name="measured">The measured value</param>
    /// <param name="standards">The standard values</param>
    /// <returns>The standard value within the tolerance, or the measured one rounded</returns>
    /// <summary>The controller data rate a measured one stands for</summary>
    /// <param name="measured">Measured data rate, in kbit/s</param>
    /// <returns>The standard data rate, or the measured one rounded if none is near</returns>
    internal static ushort NominalDataRate(double measured) => Nominal(measured, _dataRates);

    /// <summary>Whether a measured data rate is a floppy controller's, and the controller's rate nearest to it</summary>
    /// <param name="measured">Measured data rate, in kbit/s</param>
    /// <param name="nearest">The controller's data rate nearest to it</param>
    /// <returns><c>true</c> if it is within the tolerance of one</returns>
    public static bool IsStandardDataRate(double measured, out ushort nearest)
    {
        nearest = _dataRates.MinBy(rate => Math.Abs(measured - rate));

        return Math.Abs(measured - nearest) <= nearest * NOMINAL_TOLERANCE;
    }

    /// <summary>The rotation speed a measured one stands for</summary>
    /// <param name="measured">Measured speed, in revolutions per minute</param>
    /// <returns>The standard speed, or the measured one rounded if none is near</returns>
    internal static ushort NominalRpm(double measured) => Nominal(measured, _speeds);

    static ushort Nominal(double measured, ushort[] standards)
    {
        foreach(ushort standard in standards)
            if(Math.Abs(measured - standard) <= standard * NOMINAL_TOLERANCE)
                return standard;

        return (ushort)Math.Round(measured);
    }

    /// <summary>Where a field's data is in its bytes, as its decoder says; all but a CRC-16 if no decoder is known</summary>
    static (int offset, int size) Range(IRecoverableDecoder decoder, RecoverableField field, byte[] bytes)
    {
        (int offset, int size) = decoder?.DataRange(field with { Bytes = bytes }) ?? (0, bytes.Length - 2);

        offset = Math.Clamp(offset, 0, bytes.Length);

        return (offset, Math.Clamp(size, 0, bytes.Length - offset));
    }

    /// <summary>The cylinder, head, sector and size code of a key, cylinder/head/sector/size#twin</summary>
    static string[] Address(string key) => key[..key.LastIndexOf('#')].Split('/');

    static (long at, long end, FloppySectorInfo info, byte[] data, byte[] weak,
        IReadOnlyDictionary<SectorTagType, byte[]> tags) Sector(string key,
        RecoverableField field, byte[] bytes, SectorStatus status, FloppySectorFlags flags, byte[] weak,
        IRecoverableDecoder decoder, int onMedium, uint physicalHead, ushort physicalTrack)
    {
        string[] address        = Address(key);
        (int offset, int size)  = Range(decoder, field, bytes);
        byte[]   data           = bytes.AsSpan(offset, size).ToArray();

        if(decoder != null) data = decoder.SectorData(field with { Bytes = bytes }, data);

        // Of the field's bytes on the medium, those of its data; 0 if all of them are, as images store it
        int    ownData      = Math.Clamp(onMedium - offset, 0, size);
        ushort dataOnMedium = ownData >= size ? (ushort)0 : (ushort)Math.Min(ownData, ushort.MaxValue);

        if(field.Mark == 0xF8) flags |= FloppySectorFlags.DeletedMark;

        if(decoder != null) flags |= decoder.SectorFlags(field);

        long at  = field.IdCell >= 0 ? field.IdCell : field.FirstCell;
        long end = field.DataCell + (long)bytes.Length * field.ByteCells;

        return (at, end, new FloppySectorInfo
        {
            Length        = (uint)size,
            BitOffset     = (uint)Math.Max(0, at),
            DataBitOffset = (uint)field.FirstCell,
            TwinIndex     = uint.Parse(key[(key.LastIndexOf('#') + 1)..]),
            IdCylinder    = ushort.Parse(address[0]) is ushort cylinder && cylinder == HardSectorDecoder.NO_CYLINDER
                                ? physicalTrack
                                : cylinder,
            IdHead        = byte.Parse(address[1]) is byte recorded && recorded == HardSectorDecoder.NO_HEAD
                                ? (byte)physicalHead
                                : recorded,
            IdSector      = ushort.Parse(address[2]),
            IdSizeCode    = byte.Parse(address[3]),
            Flags         = flags,
            Status        = status,
            DataOnMedium  = dataOnMedium
        }, data, weak, decoder?.Tags(field with { Bytes = bytes }));
    }
}