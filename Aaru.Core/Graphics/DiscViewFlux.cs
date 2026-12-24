// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DiscViewFlux.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Builds the view of the flux density of a floppy disk.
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
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Flux;

namespace Aaru.Core.Graphics;

/// <summary>A track to build a view of flux from: where it is and the revolutions captured of it</summary>
public struct DiscViewFluxSource
{
    /// <summary>Physical head</summary>
    public uint Head;
    /// <summary>Physical track</summary>
    public ushort Track;
    /// <summary>Quarter or half step past the track, 0 for a whole one</summary>
    public byte SubTrack;
    /// <summary>The revolutions captured, from index to index</summary>
    public IReadOnlyList<Revolution> Revolutions;
}

public static partial class DiscViewBuilder
{
    /// <summary>Bins of the same angle a track of a view of flux is split in</summary>
    public const int FLUX_BINS = 360;

    /// <summary>Most revolutions a track's density is averaged over</summary>
    const int FLUX_REVOLUTIONS = 3;

    /// <summary>Most transitions of a revolution the tests of recorded data look at, to keep them fast</summary>
    const int SIGNAL_TRANSITIONS = 8192;

    /// <summary>
    ///     Share of the bins of the view at each end of the density scale that are clipped, so a few bins at the index
    ///     or of a damaged track do not take the whole scale
    /// </summary>
    const double DENSITY_CLIP = 0.02;

    /// <summary>
    ///     Builds the view of the flux of an image: of the first capture of each whole track, its density along the
    ///     revolution, nothing decoded
    /// </summary>
    /// <param name="image">The image</param>
    /// <returns>The view, <c>null</c> if the image holds no flux captures</returns>
    public static DiscView FromFluxImage(IFluxImage image)
    {
        if(image.GetAllFluxCaptures(out List<FluxCapture> captures) != ErrorNumber.NoError ||
           captures is not { Count: > 0 })
            return null;

        List<FluxCapture> firsts = captures.Where(static c => c.SubTrack == 0)
                                           .GroupBy(static c => (c.Head, c.Track))
                                           .Select(static g => g.OrderBy(static c => c.CaptureIndex).First())
                                           .ToList();

        FluxMeasure[] measures = new FluxMeasure[firsts.Count];

        // The image is read by one thread, in order, as it need not be read by many at a time, and is the slow part;
        // the tracks read are measured by many at a time meanwhile
        using BlockingCollection<(int track, ulong indexResolution, ulong dataResolution, byte[] index, byte[] data)>
            read = new(Environment.ProcessorCount * 2);

        Task reader = Task.Run(() =>
        {
            try
            {
                for(int i = 0; i < firsts.Count; i++)
                {
                    FluxCapture capture = firsts[i];

                    if(image.ReadFluxCapture(capture.Head, capture.Track, capture.SubTrack, capture.CaptureIndex,
                                             out ulong indexResolution, out ulong dataResolution,
                                             out byte[] indexBuffer, out byte[] dataBuffer) !=
                       ErrorNumber.NoError ||
                       indexBuffer is null ||
                       dataBuffer is null)
                        continue;

                    read.Add((i, indexResolution, dataResolution, indexBuffer, dataBuffer));
                }
            }
            finally
            {
                read.CompleteAdding();
            }
        });

        try
        {
            Parallel.ForEach(Partitioner.Create(read.GetConsumingEnumerable(),
                                                EnumerablePartitionerOptions.NoBuffering),
                             capture =>
                             {
                                 measures[capture.track] =
                                     Measure(FirstRevolutions(capture.dataResolution, FluxCodec.Decode(capture.data),
                                                              capture.indexResolution,
                                                              FluxCodec.Decode(capture.index)));
                             });
        }
        finally
        {
            // Should measuring fail, the reader is let end
            while(read.TryTake(out _, Timeout.Infinite)) { }

            reader.Wait();
        }

        return Assemble(firsts.Select(static c => (c.Head, c.Track)).ToList(), measures);
    }

    /// <summary>
    ///     The first whole revolutions of a capture, up to <see cref="FLUX_REVOLUTIONS" />, with only their
    ///     transitions: all a view of flux needs, and much faster to get than every revolution with what is read before
    ///     and after it. A gap between index pulses a tenth longer or shorter than the usual one is not a revolution,
    ///     as where a pulse was missed.
    /// </summary>
    /// <param name="dataResolution">Duration of a tick of the flux stream, in picoseconds</param>
    /// <param name="dataTicks">
    ///     Flux stream: ticks between consecutive transitions, the first from the capture start
    /// </param>
    /// <param name="indexResolution">Duration of a tick of the index stream, in picoseconds</param>
    /// <param name="indexTicks">
    ///     Index stream: ticks between consecutive index pulses, the first from the capture start
    /// </param>
    /// <returns>The revolutions</returns>
    internal static List<Revolution> FirstRevolutions(ulong dataResolution, uint[] dataTicks, ulong indexResolution,
                                                      uint[] indexTicks)
    {
        List<Revolution> revolutions = [];

        if(dataTicks is not { Length: > 0 } || indexTicks is not { Length: >= 2 }) return revolutions;

        double   indexTick = indexResolution / 1000.0;
        double[] pulses    = new double[indexTicks.Length];
        double   time      = 0;

        for(int i = 0; i < indexTicks.Length; i++)
        {
            time      += indexTicks[i] * indexTick;
            pulses[i] =  time;
        }

        double usual = Enumerable.Range(1, pulses.Length - 1)
                                 .Select(i => pulses[i] - pulses[i - 1])
                                 .Order()
                                 .ElementAt((pulses.Length - 1) / 2);

        double dataTick = dataResolution / 1000.0;
        int    next     = 0;

        time = 0;

        for(int p = 0; p + 1 < pulses.Length && revolutions.Count < FLUX_REVOLUTIONS; p++)
        {
            double start = pulses[p];
            double end   = pulses[p + 1];

            // Past the transitions before the revolution
            while(next < dataTicks.Length && time + dataTicks[next] * dataTick <= start)
            {
                time += dataTicks[next] * dataTick;
                next++;
            }

            List<double> transitions = [];

            while(next < dataTicks.Length && time + dataTicks[next] * dataTick <= end)
            {
                time += dataTicks[next] * dataTick;
                next++;
                transitions.Add(time - start);
            }

            // The capture ended before the revolution did
            if(next == dataTicks.Length) break;

            if(Math.Abs(end - start - usual) > usual * 0.1) continue;

            revolutions.Add(new Revolution
            {
                Transitions = transitions.ToArray(),
                Duration    = end - start
            });
        }

        return revolutions;
    }

    /// <summary>
    ///     Builds the view of the flux of some tracks: each recorded track's flux transitions counted in
    ///     <see cref="FLUX_BINS" /> bins of the same angle from the index, averaged over its first revolutions and
    ///     scaled to the densities of the whole view; tracks with no recorded data are unformatted
    /// </summary>
    /// <param name="sources">The tracks, of any heads, in any order; quarter and half tracks are left out</param>
    /// <returns>The view, <c>null</c> if there are no whole tracks</returns>
    public static DiscView BuildFlux(IReadOnlyList<DiscViewFluxSource> sources)
    {
        List<DiscViewFluxSource> whole = sources.Where(static s => s.SubTrack == 0).ToList();

        if(whole.Count == 0) return null;

        // Measured many at a time: the test of recorded data is the slow part
        FluxMeasure[] measures = new FluxMeasure[whole.Count];
        Parallel.For(0, whole.Count, i => measures[i] = Measure(whole[i].Revolutions));

        return Assemble(whole.Select(static s => (s.Head, s.Track)).ToList(), measures);
    }

    /// <summary>The view of flux of whole tracks measured</summary>
    /// <param name="measured">Head and track of each</param>
    /// <param name="measures">What was measured of each, in the same order</param>
    /// <returns>The view</returns>
    static DiscView Assemble(List<(uint head, ushort track)> measured, FluxMeasure[] measures)
    {
        return Assemble(measured, measures, 0, 0, null);
    }

    /// <summary>
    ///     The view of flux of whole tracks measured, with a given number of rings, step and heads if wanted
    /// </summary>
    /// <param name="measured">Head and track of each, maybe none</param>
    /// <param name="measures">What was measured of each, in the same order</param>
    /// <param name="minRings">Rings the view has at least, 0 for those the tracks need</param>
    /// <param name="forcedStep">Physical tracks a ring stands for, 0 to tell from the tracks</param>
    /// <param name="forcedHeads">Heads of the view, <c>null</c> for those the tracks have</param>
    /// <returns>The view</returns>
    internal static DiscView Assemble(List<(uint head, ushort track)> measured, FluxMeasure[] measures, int minRings,
                                      int forcedStep, uint[] forcedHeads)
    {
        (double low, double high) = DensityRange(measures);

        // A disk recorded on every other track is drawn as the DiscViewBuilder draws it
        int step = forcedStep > 0 ? forcedStep : RingStep(measured.Select(static t => (int)t.track));

        int rings = Math.Max(minRings, measured.Count > 0 ? RingCount(measured.Max(static t => t.track), step) : 0);

        uint[] heads = forcedHeads ?? measured.Select(static t => t.head).Distinct().Order().ToArray();

        DiscViewSide[] sides = new DiscViewSide[heads.Length];

        for(int h = 0; h < heads.Length; h++)
        {
            DiscViewTrack[] tracks = new DiscViewTrack[rings];

            for(int t = 0; t < rings; t++)
            {
                tracks[t] = new DiscViewTrack
                {
                    Track      = (ushort)t,
                    Background = DiscViewBuilder.Untouched(t, rings, step),
                    Spans      = []
                };
            }

            DiscViewSide side = new()
            {
                Head   = heads[h],
                Tracks = tracks
            };

            double rpm         = 0;
            double transitions = 0;
            int    recorded    = 0;
            double anyRpm      = 0;
            int    timed       = 0;

            for(int i = 0; i < measured.Count; i++)
            {
                if(measured[i].head != heads[h]) continue;

                FluxMeasure   measure = measures[i];
                DiscViewTrack track   = tracks[measured[i].track / step];

                side.DumpedTracks++;

                if(measure.Rpm > 0)
                {
                    anyRpm += measure.Rpm;
                    timed++;
                }

                if(!measure.Recorded)
                {
                    track.Background = DiscViewArea.Unformatted;
                    side.UnformattedTracks++;
                }
                else
                {
                    track.Background = DiscViewArea.Gap;
                    track.Density    = Scale(measure.Density, low, high);
                    rpm              += measure.Rpm;
                    transitions      += measure.Transitions;
                    recorded++;
                }

                tracks[measured[i].track / step] = track;
            }

            side.Rpm = recorded > 0 ? rpm / recorded : timed > 0 ? anyRpm / timed : 0;
            side.TransitionsPerRevolution = recorded > 0 ? (int)Math.Round(transitions / recorded) : 0;
            side.Encodings                = [];

            sides[h] = side;
        }

        return new DiscView
        {
            Kind     = DiscViewKind.Flux,
            Sides    = sides,
            Rings    = rings,
            RingStep = step
        };
    }

    /// <summary>
    ///     Measures a track: its flux transitions per microsecond in each bin, averaged over its first whole
    ///     revolutions, its speed and transitions per revolution, and whether it has recorded data
    /// </summary>
    internal static FluxMeasure Measure(IReadOnlyList<Revolution> revolutions)
    {
        if(revolutions is not { Count: > 0 }) return default(FluxMeasure);

        // Revolutions whose index pulses were both seen, else any
        List<Revolution> chosen = revolutions.Where(static r => !r.IndexEstimated && r.Duration > 0)
                                             .Take(FLUX_REVOLUTIONS)
                                             .ToList();

        if(chosen.Count == 0)
            chosen = revolutions.Where(static r => r.Duration > 0).Take(FLUX_REVOLUTIONS).ToList();

        if(chosen.Count == 0) return default(FluxMeasure);

        double[] density = new double[FLUX_BINS];

        foreach(Revolution revolution in chosen)
        {
            // Each transition, as transitions per microsecond of its bin, over the revolutions
            double weight = FLUX_BINS * 1000.0 / revolution.Duration / chosen.Count;

            foreach(double time in revolution.Transitions)
            {
                int bin = (int)(time / revolution.Duration * FLUX_BINS);

                if(bin < 0 || bin >= FLUX_BINS) continue;

                density[bin] += weight;
            }
        }

        return new FluxMeasure
        {
            Density     = density,
            Rpm         = 60e9 / chosen.Average(static r => r.Duration),
            Transitions = chosen.Average(static r => r.Transitions.Length),
            Recorded    = Recorded(chosen)
        };
    }

    /// <summary>
    ///     Whether a track has recorded data, by the first transitions of its revolutions. Intervals that fit an
    ///     encoding family well say so at once; else the signal detector looks for a clock or flux repeated on the
    ///     next revolution, and only noise is not recorded.
    /// </summary>
    static bool Recorded(List<Revolution> revolutions)
    {
        if(revolutions.All(static r => r.Transitions.Length < 16)) return false;

        FluxStatistics statistics = FluxAnalysis.Analyze([Cut(revolutions[0])]);

        if(statistics.Family is EncodingFamily.Fm or EncodingFamily.Mfm or EncodingFamily.Gcr) return true;

        List<Revolution> cut = revolutions.Take(2).Select(static r => Cut(r)).ToList();

        return SignalDetector.Examine(cut).Content != TrackContent.NoRecordedData;
    }

    /// <summary>The first transitions of a revolution, as a revolution as long as they last</summary>
    static Revolution Cut(Revolution revolution)
    {
        if(revolution.Transitions.Length <= SIGNAL_TRANSITIONS) return revolution;

        double[] transitions = revolution.Transitions.AsSpan(0, SIGNAL_TRANSITIONS).ToArray();

        return new Revolution
        {
            Transitions = transitions,
            Duration    = transitions[^1]
        };
    }

    /// <summary>
    ///     Range of densities of the view's recorded tracks, its ends clipped by <see cref="DENSITY_CLIP" />; never
    ///     narrower than a tenth of its middle, so the flat flux of a uniform track is not stretched into noise
    /// </summary>
    static (double low, double high) DensityRange(FluxMeasure[] measures)
    {
        double[] all = measures.Where(static m => m.Recorded && m.Density is not null)
                               .SelectMany(static m => m.Density)
                               .Order()
                               .ToArray();

        if(all.Length == 0) return (0, 1);

        double low    = all[(int)(all.Length * DENSITY_CLIP)];
        double high   = all[Math.Min(all.Length - 1, (int)(all.Length * (1 - DENSITY_CLIP)))];
        double middle = (low + high) / 2;
        double least  = Math.Max(middle * 0.1, 1e-6);

        if(high - low < least)
        {
            low  = middle - least / 2;
            high = middle + least / 2;
        }

        return (low, high);
    }

    /// <summary>Densities scaled to 0..1 of a range, clipped</summary>
    static float[] Scale(double[] density, double low, double high)
    {
        float[] scaled = new float[density.Length];

        for(int i = 0; i < density.Length; i++)
            scaled[i] = (float)Math.Clamp((density[i] - low) / (high - low), 0, 1);

        return scaled;
    }

    /// <summary>What was measured of a track's flux</summary>
    internal struct FluxMeasure
    {
        /// <summary>Flux transitions per microsecond of each bin</summary>
        public double[] Density;
        /// <summary>Rotation speed</summary>
        public double Rpm;
        /// <summary>Flux transitions per revolution</summary>
        public double Transitions;
        /// <summary>Whether it has recorded data</summary>
        public bool Recorded;
    }
}