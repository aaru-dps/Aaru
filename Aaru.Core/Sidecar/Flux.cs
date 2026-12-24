// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Flux.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains logic to add flux captures and bitstreams to a sidecar.
//
// --[ License ] --------------------------------------------------------------
//
//     This program is free software: you can redistribute it and/or modify
//     it under the terms of the GNU General Public License as
//     published by the Free Software Foundation, either version 3 of the
//     License, or (at your option) any later version.
//
//     This program is distributed in the hope that it will be useful,
//     but WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//     GNU General Public License for more details.
//
//     You should have received a copy of the GNU General Public License
//     along with this program.  If not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System.Collections.Generic;
using System.Linq;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;

namespace Aaru.Core;

public sealed partial class Sidecar
{
    /// <summary>
    ///     A block media for an image with no sectors, flux captures or bitstreams only: the image, a file or a set of
    ///     them, its size and checksums, and its sequence
    /// </summary>
    /// <param name="image">Image</param>
    /// <param name="imageName">Name of the image file, or of the set of files</param>
    /// <param name="fileSize">Size of the image, all of its files</param>
    /// <param name="imgChecksums">Checksums of the image, all of its files in order</param>
    /// <param name="sidecar">Metadata sidecar</param>
    static void SectorlessBlockMedia(IBaseImage image, string imageName, ulong fileSize,
                                     List<CommonTypes.AaruMetadata.Checksum> imgChecksums, Metadata sidecar)
    {
        sidecar.BlockMedias =
        [
            new BlockMedia
            {
                Checksums = imgChecksums,
                Image = new CommonTypes.AaruMetadata.Image
                {
                    Format = image.Format,
                    Offset = 0,
                    Value  = imageName
                },
                Size = fileSize,
                Sequence = new Sequence
                {
                    Title         = image.Info.MediaTitle,
                    MediaSequence = image.Info.MediaSequence     != 0 ? (uint)image.Info.MediaSequence : 1,
                    TotalMedia    = image.Info.LastMediaSequence != 0 ? (uint)image.Info.LastMediaSequence : 1
                },
                Heads        = image.Info.Heads     > 0 ? (ushort)image.Info.Heads : null,
                Cylinders    = image.Info.Cylinders > 0 ? image.Info.Cylinders : null,
                MediaType    = image.Info.MediaType.ToString(),
                DumpHardware = image.DumpHardware
            }
        ];
    }

    /// <summary>Adds the flux captures of an image to its block media: where each is, how long, and its checksums</summary>
    /// <param name="image">Image</param>
    /// <param name="media">Block media of the image</param>
    void Fluxes(IFluxImage image, BlockMedia media)
    {
        if(image.GetAllFluxCaptures(out List<FluxCapture> captures) != ErrorNumber.NoError || captures.Count == 0)
            return;

        UpdateStatus(Localization.Core.Hashing_flux_captures);
        InitProgress();

        media.Fluxes = [];
        int done = 0;

        foreach(FluxCapture capture in captures.OrderBy(static c => c.Track)
                                               .ThenBy(static c => c.Head)
                                               .ThenBy(static c => c.SubTrack)
                                               .ThenBy(static c => c.CaptureIndex))
        {
            if(_aborted) return;

            UpdateProgress(Localization.Core.Hashing_flux_capture_0_of_1, ++done, captures.Count);

            if(image.ReadFluxCapture(capture.Head,
                                     capture.Track,
                                     capture.SubTrack,
                                     capture.CaptureIndex,
                                     out ulong indexResolution,
                                     out ulong dataResolution,
                                     out byte[] index,
                                     out byte[] data) !=
               ErrorNumber.NoError)
                continue;

            (ulong transitions, ulong ticks) = CountFlux(data);
            (ulong pulses, ulong _)          = CountFlux(index);

            media.Fluxes.Add(new BlockFlux
            {
                Head            = capture.Head,
                Cylinder        = capture.Track,
                SubTrack        = capture.SubTrack,
                CaptureIndex    = capture.CaptureIndex,
                IndexResolution = indexResolution,
                DataResolution  = dataResolution,
                Transitions     = transitions,
                IndexPulses     = (uint)pulses,
                Duration        = ticks * dataResolution,
                Checksums       = Checksum.GetChecksums(data),
                IndexChecksums  = Checksum.GetChecksums(index)
            });
        }

        EndProgress();
    }

    /// <summary>
    ///     Counts the transitions of a flux buffer, and the ticks they add up to: each is written as 0xFF bytes, each
    ///     adding 255 ticks, and a last byte with the rest
    /// </summary>
    static (ulong transitions, ulong ticks) CountFlux(byte[] buffer)
    {
        ulong transitions = 0;
        ulong ticks       = 0;

        if(buffer is null) return (0, 0);

        foreach(byte b in buffer)
        {
            ticks += b;

            if(b != 0xFF) transitions++;
        }

        return (transitions, ticks);
    }

    /// <summary>
    ///     Adds the bitstreams of an image to its block media: where each is, its encoding and cells, and their
    ///     checksums
    /// </summary>
    /// <param name="image">Image</param>
    /// <param name="media">Block media of the image</param>
    void Bitstreams(IBitstreamImage image, BlockMedia media)
    {
        if(image.GetAllBitstreams(out List<BitstreamInfo> bitstreams) != ErrorNumber.NoError || bitstreams.Count == 0)
            return;

        UpdateStatus(Localization.Core.Hashing_bitstreams);
        InitProgress();

        media.Bitstreams = [];
        int done = 0;

        foreach(BitstreamInfo listed in bitstreams.OrderBy(static b => b.Track)
                                                  .ThenBy(static b => b.Head)
                                                  .ThenBy(static b => b.SubTrack))
        {
            if(_aborted) return;

            UpdateProgress(Localization.Core.Hashing_bitstream_0_of_1, ++done, bitstreams.Count);

            if(image.ReadBitstream(listed.Head,
                                   listed.Track,
                                   listed.SubTrack,
                                   out BitstreamInfo info,
                                   out byte[] bits,
                                   out uint[] indexOffsets) !=
               ErrorNumber.NoError)
                continue;

            media.Bitstreams.Add(new BlockBitstream
            {
                Head            = info.Head,
                Cylinder        = info.Track,
                SubTrack        = info.SubTrack,
                Encoding        = info.Encoding.ToString(),
                Construction    = info.Construction.ToString(),
                Cells           = info.BitLength,
                NominalCellTime = info.NominalCellTime,
                IndexPulses     = (uint)(indexOffsets?.Length ?? 0),
                WriteSplice     = info.Flags.HasFlag(BitstreamFlags.HasWriteSplice) ? info.WriteSplice : null,
                Agreement       = info.Agreement == 0xFFFF ? null : info.Agreement,
                WeakMask        = info.Flags.HasFlag(BitstreamFlags.HasWeakMask),
                Sources         = info.SourceCount,
                Checksums       = Checksum.GetChecksums(bits)
            });
        }

        EndProgress();
    }
}