// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Metadata.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Derives the media type and the dump hardware of a KryoFlux stream set.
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
using System.Globalization;
using System.Linq;
using Aaru.CommonTypes;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.Flux;
using Aaru.Flux.Decoders;
using Aaru.Flux.Recovery;

namespace Aaru.Images;

public sealed partial class KryoFlux
{
    /// <summary>
    ///     The media type of the set, from its geometry: its tracks and sides, and the sectors per track, their size
    ///     and encoding of a middle track of side 0 (track 0 often differs), read with the phase-locked loop alone. The
    ///     tracks of the medium end at the last one with sectors: a dump goes on past it, over tracks never written.
    ///     Unknown if the middle track has no sector read, as on encodings no decoder reads yet, and then every track
    ///     dumped counts.
    /// </summary>
    /// <param name="positions">Tracks the head was on, in order</param>
    /// <param name="doubled">Whether only every other one was dumped, a 40-track disk in an 80-track drive</param>
    void SetGeometry(int[] positions, bool doubled)
    {
        _imageInfo.Cylinders = doubled ? (uint)positions.Length : (uint)positions[^1] + 1;
        _imageInfo.MediaType = MediaType.Unknown;

        (int sectors, int sizeCode, MediaEncoding encoding)? middle = ReadSample(positions[positions.Length / 2]);

        if(middle is not { } sample) return;

        // From the end, the first track with sectors; if none of the last few has any, every track dumped counts
        for(int last = positions.Length - 1;
            last > positions.Length / 2 && last >= positions.Length - MAX_BLANK_TRACKS;
            last--)
        {
            if(ReadSample(positions[last]) is null) continue;

            _imageInfo.Cylinders = doubled ? (uint)last + 1 : (uint)positions[last] + 1;

            break;
        }

        _imageInfo.MediaType = Geometry.GetMediaType(((ushort)_imageInfo.Cylinders, (byte)_imageInfo.Heads,
                                                      (ushort)sample.sectors,
                                                      (uint)(128 << Math.Min(sample.sizeCode, 7)), sample.encoding,
                                                      false));
    }

    /// <summary>
    ///     The sectors of side 0 of a track, read with the phase-locked loop alone: how many, their usual size code,
    ///     and their encoding; <c>null</c> if none is read
    /// </summary>
    (int sectors, int sizeCode, MediaEncoding encoding)? ReadSample(int track)
    {
        if(ReadFluxCapture(0,
                           (ushort)track,
                           0,
                           0,
                           out ulong indexResolution,
                           out ulong dataResolution,
                           out byte[] indexBuffer,
                           out byte[] dataBuffer) !=
           ErrorNumber.NoError)
            return null;

        List<Revolution> revolutions = FluxTrack.Revolutions(dataResolution,
                                                             FluxCodec.Decode(dataBuffer),
                                                             indexResolution,
                                                             FluxCodec.Decode(indexBuffer));

        IRecoverableDecoder[] decoders = [new IbmMfmDecoder(), new IbmFmDecoder(), new AmigaDecoder()];

        TrackRecoveryResult result = TrackRecovery.Recover(revolutions,
                                                           decoders,
                                                           new RecoveryOptions
                                                           {
                                                               NoReconstruction    = true,
                                                               SequenceDetection   = false,
                                                               ParallelRevolutions = false
                                                           });

        // Addresses (cylinder/head/sector/size) of every field found, read right or not
        string[] addresses = result.Fields.Keys.Concat(result.Failed)
                                   .Concat(result.Overwritten)
                                   .Concat(result.Weak.Keys)
                                   .Select(static k => k[..k.LastIndexOf('#')])
                                   .Distinct()
                                   .ToArray();

        if(result.Decoder is null || addresses.Length == 0) return null;

        int sectors  = addresses.Select(static a => a.Split('/')[2]).Distinct().Count();
        int sizeCode = int.Parse(addresses.GroupBy(static a => a.Split('/')[3]).MaxBy(static g => g.Count())!.Key);

        return (sectors, sizeCode, result.Decoder is IbmFmDecoder ? MediaEncoding.FM : MediaEncoding.MFM);
    }

    /// <summary>
    ///     What the KFInfo blocks say: the device that dumped the set and its firmware, and when the host dumped each
    ///     track, the first and last of which date the set
    /// </summary>
    void SetMetadata()
    {
        foreach(string key in _kfInfo.Keys.Where(static k => k.StartsWith(HOST_DATE + "#", StringComparison.Ordinal)))
        {
            string where = key[(HOST_DATE.Length + 1)..];

            if(!_kfInfo.TryGetValue(HOST_TIME + "#" + where, out string time)) time = "00:00:00";

            if(!DateTime.TryParseExact($"{_kfInfo[key]} {time}",
                                       "yyyy.MM.dd HH:mm:ss",
                                       CultureInfo.InvariantCulture,
                                       DateTimeStyles.AssumeLocal,
                                       out DateTime dumped))
                continue;

            if(dumped < _imageInfo.CreationTime) _imageInfo.CreationTime = dumped;

            if(dumped > _imageInfo.LastModificationTime) _imageInfo.LastModificationTime = dumped;
        }

        _kfInfo.TryGetValue(KF_NAME,    out string name);
        _kfInfo.TryGetValue(KF_VERSION, out string version);
        _kfInfo.TryGetValue(KF_DATE,    out string date);
        _kfInfo.TryGetValue(KF_TIME,    out string time2);
        _kfInfo.TryGetValue(KF_HW_ID,   out string hardwareId);
        _kfInfo.TryGetValue(KF_HW_RV,   out string hardwareRevision);

        _imageInfo.Application        = name;
        _imageInfo.ApplicationVersion = version;

        if(name is null && hardwareId is null) return;

        // Other devices write KryoFlux streams too, naming themselves where KryoFlux names its firmware
        bool kryoFlux = name?.Contains("KryoFlux", StringComparison.OrdinalIgnoreCase) == true;

        DumpHardware =
        [
            new DumpHardware
            {
                Manufacturer = kryoFlux ? "KryoFlux Products & Services Ltd." : null,
                Model        = kryoFlux ? "KryoFlux" : name,
                Revision = hardwareId is null && hardwareRevision is null
                               ? null
                               : string.Join(".",
                                             new[] { hardwareId, hardwareRevision }.Where(static s => s is not null)),
                Firmware = string.Join(" ",
                                       (kryoFlux ? new[] { name, version, date, time2 } : [version, date, time2])
                                      .Where(static s => s is not null))
            }
        ];
    }
}