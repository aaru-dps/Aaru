// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : SectorViewFlux.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes the flux of one track for the sector visualiser.
//
// --[ License ] --------------------------------------------------------------
//
//     This program is free software: you can redistribute it and/or modify
//     it under the terms of the GNU General public License as
//     published by the Free Software Foundation, either version 3 of the
//     License, or (at your option) any later version.
//
//     This program is distributed in the hope that it will be useful,
//     but WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//     GNU General public License for more details.
//
//     You should have received a copy of the GNU General public License
//     along with this program.  If not, see <http://www.gnu.org/licenses/>.

using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Flux;
using Aaru.Flux.Recovery;

namespace Aaru.Core.Image.SectorView;

/// <summary>The decoding of one track's flux, as <c>image decode</c> does it</summary>
public sealed class SectorViewDecoding
{
    /// <summary>The recovery of every revolution together</summary>
    public TrackRecoveryResult Result { get; init; }

    /// <summary>The recovery of each revolution alone, without reconstruction</summary>
    public List<TrackRecoveryResult> PerRevolution { get; init; } = [];

    /// <summary>By revolution, the capture it comes from and its number in it</summary>
    public List<(uint capture, uint revolution)> Origins { get; init; } = [];

    /// <summary>
    ///     The track as <c>image decode</c> would store it: its layout and data, for images that hold flux but no
    ///     sectors
    /// </summary>
    public FloppyTrack Floppy { get; init; }
}

/// <summary>Decodes the flux of one track of an image, for the sector visualiser</summary>
public static class SectorViewFlux
{
    /// <summary>Whether an image holds flux captures of a track</summary>
    /// <param name="image">The image</param>
    /// <param name="head">Physical head</param>
    /// <param name="track">Physical track</param>
    /// <param name="subTrack">Quarter or half step, 0 normally</param>
    /// <returns><c>true</c> if it does</returns>
    public static bool HasFlux(IBaseImage image, uint head, ushort track, byte subTrack)
    {
        return image is IFluxImage flux                                                        &&
               flux.GetAllFluxCaptures(out List<FluxCapture> captures) == ErrorNumber.NoError &&
               captures is not null                                                           &&
               captures.Any(c => c.Head == head && c.Track == track && c.SubTrack == subTrack);
    }

    /// <summary>
    ///     Decodes the flux of a track in memory, as <c>image decode</c> does: every revolution of every capture
    ///     together with the options given, and then each revolution alone, as it is, to tell how each read each field
    /// </summary>
    /// <param name="image">The image, which must be a flux image</param>
    /// <param name="head">Physical head</param>
    /// <param name="track">Physical track</param>
    /// <param name="subTrack">Quarter or half step, 0 normally</param>
    /// <param name="options">Switches of the recovery engine</param>
    /// <param name="cancel">Cancellation</param>
    /// <returns>The decoding, <c>null</c> if the image holds no flux of the track or it cannot be read</returns>
    public static SectorViewDecoding Decode(IBaseImage image, uint head, ushort track, byte subTrack,
                                            RecoveryOptions options, CancellationToken cancel = default)
    {
        if(image is not IFluxImage flux ||
           flux.GetAllFluxCaptures(out List<FluxCapture> captures) != ErrorNumber.NoError ||
           captures is null)
            return null;

        List<Revolution>                      revolutions = [];
        List<(uint capture, uint revolution)> origins     = [];

        foreach(FluxCapture capture in captures.Where(c => c.Head == head && c.Track == track && c.SubTrack == subTrack)
                                               .OrderBy(static c => c.CaptureIndex))
        {
            ErrorNumber read;
            ulong       indexResolution, dataResolution;
            byte[]      indexBuffer,     dataBuffer;

            lock(flux)
            {
                read = flux.ReadFluxCapture(head, track, subTrack, capture.CaptureIndex, out indexResolution,
                                            out dataResolution, out indexBuffer, out dataBuffer);
            }

            if(read != ErrorNumber.NoError) continue;

            List<Revolution> captured = FluxTrack.Revolutions(dataResolution, FluxCodec.Decode(dataBuffer),
                                                              indexResolution, FluxCodec.Decode(indexBuffer));

            for(int r = 0; r < captured.Count; r++) origins.Add((capture.CaptureIndex, (uint)r));

            revolutions.AddRange(captured);
        }

        if(revolutions.Count == 0) return null;

        IRecoverableDecoder[] decoders = Aaru.Core.Image.Decode.FluxDecoders();

        TrackRecoveryResult result = TrackRecovery.Recover(revolutions, decoders, options);

        // Each revolution alone, as it is: a field it reads with its check passing is read; one it finds but cannot
        // check was seen
        RecoveryOptions alone = new()
        {
            NoReconstruction    = true,
            ParallelRevolutions = false,
            RiskThreshold       = options.RiskThreshold,
            SequenceDetection   = options.SequenceDetection
        };

        List<TrackRecoveryResult> perRevolution = [];

        foreach(Revolution revolution in revolutions)
        {
            cancel.ThrowIfCancellationRequested();
            perRevolution.Add(TrackRecovery.Recover([revolution], decoders, alone, 0, result));
        }

        return new SectorViewDecoding
        {
            Result        = result,
            PerRevolution = perRevolution,
            Origins       = origins,
            Floppy        = FloppyTrackBuilder.Build(result, head, track, subTrack, revolutions)
        };
    }

    /// <summary>Gives the rows of a track the provenance a decoding found</summary>
    /// <param name="track">The track</param>
    /// <param name="decoding">The decoding of its flux</param>
    public static void Apply(SectorViewTrack track, SectorViewDecoding decoding)
    {
        SectorViewProvenance.Apply(track, decoding.Result, decoding.PerRevolution, decoding.Origins);
    }
}