// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FluxDecodeTest.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru unit testing.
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

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Core;
using Aaru.Flux;
using Aaru.Flux.Recovery;
using FluentAssertions;

namespace Aaru.Tests.Images;

/// <summary>
///     Decodes flux images through the recovery engine, as the decode command does: every track from all its
///     captures, the first track's decoder and cell time tried first on the others, many tracks at a time
/// </summary>
public abstract class FluxDecodeTest : DecodeTest
{
    /// <inheritdoc />
    protected override DecodeResult Decode(string path)
    {
        IFilter    filter = PluginRegister.Singleton.GetFilter(Resolve(path));
        IBaseImage image  = ImageFormat.Detect(filter);

        image.Should().BeAssignableTo<IFluxImage>($"{path} must be a flux image");
        image.Open(filter).Should().Be(ErrorNumber.NoError, $"{path} must open");

        IFluxImage flux = (IFluxImage)image;
        flux.GetAllFluxCaptures(out List<FluxCapture> captures).Should().Be(ErrorNumber.NoError);

        List<IGrouping<(uint Head, ushort Track, byte SubTrack), FluxCapture>> groups =
            captures.GroupBy(static c => (c.Head, c.Track, c.SubTrack))
                    .OrderBy(static g => g.Key.Track)
                    .ThenBy(static g => g.Key.Head)
                    .ThenBy(static g => g.Key.SubTrack)
                    .ToList();

        IRecoverableDecoder[] decoders = Decoders;
        object                gate     = new();

        // Every technique, as the expectations were made with
        RecoveryOptions options = new()
        {
            Voting              = true,
            Splice              = true,
            Repair              = true,
            ParallelRevolutions = false
        };

        (DecodedFluxTrack track, bool recorded) Track(int g, TrackRecoveryResult previous,
                                                       out TrackRecoveryResult result)
        {
            (uint head, ushort track, byte subTrack) = groups[g].Key;
            List<Revolution> revolutions = [];

            foreach(FluxCapture capture in groups[g].OrderBy(static c => c.CaptureIndex))
            {
                ulong  indexResolution, dataResolution;
                byte[] indexBuffer,     dataBuffer;

                // Images need not be read from several threads
                lock(gate)
                {
                    flux.ReadFluxCapture(head, track, subTrack, capture.CaptureIndex, out indexResolution,
                                         out dataResolution, out indexBuffer, out dataBuffer);
                }

                revolutions.AddRange(FluxTrack.Revolutions(dataResolution, FluxCodec.Decode(dataBuffer),
                                                           indexResolution, FluxCodec.Decode(indexBuffer)));
            }

            result = TrackRecovery.Recover(revolutions, decoders, options, 0, previous);

            FloppyTrack floppy = FloppyTrackBuilder.Build(result, head, track, subTrack, revolutions);

            return (new DecodedFluxTrack(head, track, subTrack, floppy, result),
                    result.Signal.Content != TrackContent.NoRecordedData);
        }

        ConcurrentDictionary<int, (DecodedFluxTrack track, bool recorded)> decoded = [];

        if(groups.Count == 0) return new DecodeResult([], []);

        decoded[0] = Track(0, null, out TrackRecoveryResult first);
        Parallel.For(1, groups.Count, g => decoded[g] = Track(g, first, out _));

        List<(DecodedFluxTrack track, bool recorded)> ordered = decoded.OrderBy(static d => d.Key)
                                                                       .Select(static d => d.Value)
                                                                       .ToList();

        // As the decode command does, single reads the neighbouring tracks contradict are not taken
        FloppyTrack[] checkedTracks = NeighbourReads.Check(ordered.Select(static d => d.track).ToList());

        List<string> lines = [];
        List<byte[]> good  = [];

        for(int t = 0; t < ordered.Count; t++)
        {
            DecodedFluxTrack track = ordered[t].track;

            lines.Add(Line($"{track.Head}.{track.Track}.{track.SubTrack}", checkedTracks[t], ordered[t].recorded,
                           good));
        }

        (image as IDisposable)?.Dispose();

        return new DecodeResult(lines, good);
    }
}