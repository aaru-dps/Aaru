// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : TrackRecovery.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Recovers the bitstream and fields of a track from all its revolutions.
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
using System.Threading.Tasks;
using Aaru.CommonTypes.Enums;

namespace Aaru.Flux.Recovery;

/// <summary>
///     Switches of the recovery engine. Techniques that can make a wrong field look right (voting, splicing, repair)
///     each have one, all off unless asked for, and the master switch turns them all off: only fields read as they
///     are, with their check passing, are kept. Recovery design §7.1.
/// </summary>
public sealed class RecoveryOptions
{
    /// <summary>
    ///     Highest risk threshold the engine's risks were found right up to (calibration of 2026-12-13): what is kept at
    ///     or below it is wrong less than 1 time in 10,000; above it, reconstructed fields are wrong 4 to 30 times more
    ///     often than their risk says. A higher threshold is the user's choice, reported, not refused.
    /// </summary>
    public const double CALIBRATED_RISK_THRESHOLD = 1e-4;

    /// <summary>Only fields read as they are: no voting, splicing or repair</summary>
    public bool NoReconstruction { get; init; }

    /// <summary>
    ///     Byte-wise majority of the failed reads of a field, checked once. Off unless asked for: measured, about 1 kept
    ///     field in 40,000 is wrong.
    /// </summary>
    public bool Voting { get; init; }

    /// <summary>
    ///     Trying the runner-up value of the bytes the reads disagree on. Off unless asked for: too few were kept in
    ///     tests to measure how many are wrong.
    /// </summary>
    public bool Splice { get; init; }

    /// <summary>
    ///     Repairing fields by the most likely cell errors. Off unless asked for: measured, about 1 kept field in 13,000
    ///     is wrong.
    /// </summary>
    public bool Repair { get; init; }

    /// <summary>Repair also fields whose check is an 8-bit checksum, which one wrong field in 256 passes</summary>
    public bool RepairWeakChecks { get; init; }

    /// <summary>Sequence detection on revolutions with fields not read yet</summary>
    public bool SequenceDetection { get; init; } = true;

    /// <summary>Highest risk of being wrong a reconstructed field may have to be kept</summary>
    public double RiskThreshold { get; init; } = CALIBRATED_RISK_THRESHOLD;

    /// <summary>
    ///     Decode the revolutions of a track at the same time. On when a track is decoded alone, as a dumper does
    ///     between reads; off when the caller decodes many tracks at the same time, which already uses every core. The
    ///     deeper decoders and repair, which only the few tracks with fields not read right need, decode them at the
    ///     same time either way.
    /// </summary>
    public bool ParallelRevolutions { get; init; } = true;
}

/// <summary>How a field was obtained</summary>
public enum RecoveryMethod
{
    /// <summary>Read as it is, its check passing</summary>
    Direct,
    /// <summary>Byte-wise majority of several failed reads, its check passing</summary>
    Voted,
    /// <summary>Majority with some contested bytes taken from the runner-up, its check passing</summary>
    Spliced,
    /// <summary>A read with the most likely cell errors corrected, its check passing</summary>
    Repaired
}

/// <summary>A field the engine recovered</summary>
/// <param name="Field">Field, as read in the revolution and tier given</param>
/// <param name="Bytes">Its bytes, the check included</param>
/// <param name="Method">How they were obtained</param>
/// <param name="Risk">
///     Chance they are wrong. Read as they are: 0 when another revolution reads them the same, otherwise the chance a
///     wrong field passes the check once for each revolution that reads them differently
/// </param>
/// <param name="Revolution">Revolution they come from, -1 for several</param>
/// <param name="Tier">Decoder they come from: A phase-locked loop, B equalized, E sequence detection</param>
public sealed record RecoveredField(
    RecoverableField Field,
    byte[]           Bytes,
    RecoveryMethod   Method,
    double           Risk,
    int              Revolution,
    char             Tier);

/// <summary>What the engine recovered of a track</summary>
public sealed class TrackRecoveryResult
{
    /// <summary>What the flux of the track looks like</summary>
    public FluxStatistics Statistics { get; init; }

    /// <summary>
    ///     Whether the track holds recorded data at all. A track with no decoder and recorded content is recorded in an
    ///     encoding not known; one with no recorded data is not a failure to decode.
    /// </summary>
    public SignalReport Signal { get; init; }

    /// <summary>
    ///     Decoder that reads the track, <c>null</c> if none found a mark on it: with <see cref="Signal" /> recorded,
    ///     the track is in an encoding not known, and its bitstream is still kept
    /// </summary>
    public IRecoverableDecoder Decoder { get; init; }

    /// <summary>Cell time used, in nanoseconds</summary>
    public double CellTime { get; init; }

    /// <summary>The bitstream of the track: the read with the most fields right</summary>
    public CellStream Bitstream { get; init; }

    /// <summary>Revolution the bitstream comes from</summary>
    public int Revolution { get; init; }

    /// <summary>Decoder the bitstream comes from</summary>
    public char Tier { get; init; }

    /// <summary>Fields recovered, by key</summary>
    public Dictionary<string, RecoveredField> Fields { get; init; } = [];

    /// <summary>Fields seen but not recovered</summary>
    public List<string> Failed { get; init; } = [];

    /// <summary>
    ///     Fields whose data would run, past the index, over a field read right at the start of the track, or over
    ///     their own start, as a sector longer than the track does: written over, no read can have their end. Neither
    ///     recovered nor failed; they may be weak too, where their flux is unstable.
    /// </summary>
    public List<string> Overwritten { get; init; } = [];

    /// <summary>
    ///     The track's write splice, where the write that formatted it started and ended, at its index, in cells of
    ///     <see cref="Bitstream" />; <c>null</c> if none was found
    /// </summary>
    public WriteSplice? WriteSplice { get; init; }

    /// <summary>
    ///     The data of the fields neither recovered nor weak, failed or written over, by key: the read of the
    ///     revolution and decoder the bitstream comes from, to be stored with an error status, and every read of them
    /// </summary>
    public Dictionary<string, UnrecoveredField> Unrecovered { get; init; } = [];

    /// <summary>Weak fields, by key: neither recovered nor failed, every read of them kept</summary>
    public Dictionary<string, WeakField> Weak { get; init; } = [];

    /// <summary>
    ///     Addresses on the track more than once, twins: each is a sector of its own, keyed by its place from the
    ///     index, <c>#0</c> the first after it
    /// </summary>
    public HashSet<string> Twins { get; init; } = [];

    /// <summary>
    ///     Weak mask of <see cref="Bitstream" />, one bit per cell, most significant first: 1 where the medium reads
    ///     differently every revolution; <c>null</c> if no cell does
    /// </summary>
    public byte[] WeakMask { get; init; }
}

/// <summary>
///     A field no read got right and that could not be reconstructed, or that is written over: its data is what was
///     read, to be stored with an error status, never made up
/// </summary>
/// <param name="Field">The field, as read on <paramref name="Revolution" /></param>
/// <param name="Bytes">
///     Its bytes as read on the revolution and by the decoder the track's bitstream comes from, so the sectors and the
///     bitstream agree; if that read does not hold the field, the first read that does
/// </param>
/// <param name="Revolution">Revolution <paramref name="Bytes" /> come from</param>
/// <param name="Tier">Decoder <paramref name="Bytes" /> come from</param>
/// <param name="OnMedium">
///     Bytes of it that are on the medium: all of them, but for a field written over, whose bytes from the index on are
///     the start of the write that formatted the track, read again
/// </param>
/// <param name="Reads">Its bytes as read on each revolution, by the deepest decoder that read it</param>
public sealed record UnrecoveredField(
    RecoverableField      Field,
    byte[]                Bytes,
    int                   Revolution,
    char                  Tier,
    int                   OnMedium,
    IReadOnlyList<byte[]> Reads);

/// <summary>
///     A field whose bytes in one region read differently on every revolution, the rest of it and of its track being
///     read the same: weak or fuzzy bits, as copy protections write them. It is not voted, spliced or repaired: no read
///     of it is more right than another.
/// </summary>
/// <param name="Field">The field, as read on <paramref name="Revolution" /></param>
/// <param name="Bytes">Its bytes on that revolution, as read</param>
/// <param name="Revolution">
///     Revolution <paramref name="Bytes" /> come from: the bitstream's if it holds the field
/// </param>
/// <param name="FirstByte">First byte of the weak region</param>
/// <param name="LastByte">Last byte of the weak region</param>
/// <param name="Reads">Its bytes as read on each revolution, in order</param>
public sealed record WeakField(
    RecoverableField       Field,
    byte[]                 Bytes,
    int                    Revolution,
    int                    FirstByte,
    int                    LastByte,
    IReadOnlyList<byte[]>  Reads)
{
    /// <summary>
    ///     Whether the weak region is where a write of the track ended over another, a write splice: the flux there is
    ///     whatever the two writes left, not weak bits written as such
    /// </summary>
    public bool AtWriteSplice { get; init; }
}

/// <summary>
///     Recovers a track from all its revolutions, cheapest first (recovery design §8): every revolution through the
///     phase-locked loop; where fields are still missing, through the equalizer, then sequence detection; then, for
///     each field no read got right, voting across all reads, splicing and repair, as the options allow. Before
///     anything, the signal detector says whether the track is recorded at all: the deeper decoders are not run on a
///     track that holds no recorded data and where the loop found no mark, as there is nothing for them to find.
/// </summary>
public static class TrackRecovery
{
    sealed class Attempt
    {
        public int        Revolution;
        public char       Tier;
        public int[]      Counts;
        public double[]   Intervals;
        public double[]   Timing;
        public CellStream Stream;
        public RecoverableField[] Fields;
        public double[,]  Shift;
        public double     Sigma;
    }

    /// <summary>Recovers a track</summary>
    /// <param name="revolutions">Revolutions of every capture of the track</param>
    /// <param name="decoders">Format decoders to try</param>
    /// <param name="options">Switches</param>
    /// <param name="expectedFields">
    ///     Fields the track is expected to have, from the rest of the disk; 0 if not known. Where the cheaper decoders
    ///     do not read even the fields' addresses, this is how the engine knows to go on.
    /// </param>
    /// <param name="previous">
    ///     The track decoded before, if any: its decoder and cell time are tried first, as the tracks of a disk almost
    ///     always share them, and the search over every decoder is only made if they do not read this one
    /// </param>
    /// <returns>What was recovered</returns>
    public static TrackRecoveryResult Recover(IReadOnlyList<Revolution> revolutions,
                                              IReadOnlyList<IRecoverableDecoder> decoders, RecoveryOptions options,
                                              int expectedFields = 0, TrackRecoveryResult previous = null)
    {
        FluxStatistics statistics = FluxAnalysis.Analyze(revolutions);

        if(revolutions.Count == 0)
        {
            return new TrackRecoveryResult
            {
                Statistics = statistics,
                Signal     = SignalDetector.Examine(revolutions)
            };
        }

        // The signal detector only runs when decoding falls short: a track whose fields all decode is recorded
        SignalReport? examined = null;

        SignalReport Examined() => examined ??= SignalDetector.Examine(revolutions);

        // Which family, cell time and decoder: the one that reads most fields right on the first revolutions; on
        // damaged tracks the phase-locked loop may read none right, then the one that finds most of their marks; and if
        // none finds any, the best hypothesis a decoder reads, for the deeper decoders to try
        IRecoverableDecoder decoder   = null;
        double              cell      = statistics.CellTime;
        long                bestScore = -1;
        int                 bestMarks = 0;

        if(previous?.Decoder != null && previous.CellTime > 0 && decoders.Contains(previous.Decoder))
        {
            CellStream         stream = Pll.Recover(revolutions[0], previous.CellTime);
            RecoverableField[] found = previous.Decoder.Fields(stream.Bits, stream.Length, stream.Available,
                                                               stream.SectorHoles);

            if(found.Length > 0 && found.Length >= expectedFields && found.All(static f => f.Valid))
            {
                decoder   = previous.Decoder;
                cell      = previous.CellTime;
                bestMarks = found.Length;
            }
        }

        foreach(FamilyHypothesis hypothesis in decoder is null ? statistics.Hypotheses.Take(6) : [])
        {
            foreach(IRecoverableDecoder candidate in decoders.Where(d => d.Code.Family == hypothesis.Family))
            {
                long score = 0;
                int  marks = 0;

                foreach(Revolution revolution in revolutions.Take(2))
                {
                    CellStream         stream = Pll.Recover(revolution, hypothesis.CellTime);
                    RecoverableField[] found = candidate.Fields(stream.Bits, stream.Length, stream.Available,
                                                                stream.SectorHoles);

                    score += found.Count(static f => f.Valid) * 1000L + found.Length;
                    marks += found.Length;
                }

                if(score <= bestScore) continue;

                bestScore = score;
                bestMarks = marks;
                decoder   = candidate;
                cell      = hypothesis.CellTime;
            }
        }

        if(decoder is null) return Undecoded(statistics, SignalDetector.WithFields(Examined(), bestMarks), revolutions);

        CellCode      code     = decoder.Code;
        List<Attempt> attempts = [];

        // A read of a revolution: the intervals its cells were decided on, and those that place them in time, which add
        // up to the times of the transitions
        Attempt Make(int r, char tier, int[] counts, double[] intervals, double[] timing, double[,] shift = null,
                     double sigma = 0)
        {
            CellStream stream = Pll.ToStream(counts, timing, revolutions[r], cell);

            return new Attempt
            {
                Revolution = r,
                Tier       = tier,
                Counts     = counts,
                Intervals  = intervals,
                Timing     = timing,
                Stream     = stream,
                Fields     = decoder.Fields(stream.Bits, stream.Length, stream.Available, stream.SectorHoles),
                Shift      = shift,
                Sigma      = sigma
            };
        }

        // Revolutions are decoded at the same time, and their reads kept in revolution order, so the result does not
        // depend on which finishes first. The deeper decoders always are: they run on few tracks, each costing as much
        // as many tracks through the loop, and one such track decoded a revolution at a time is what the whole disk
        // waits for once the others are done.
        void RunAll(Func<int, Attempt> make, bool deeper = false)
        {
            Attempt[] made = new Attempt[revolutions.Count];

            if(options.ParallelRevolutions || deeper)
                Parallel.For(0, revolutions.Count, r => made[r] = make(r));
            else
                for(int r = 0; r < revolutions.Count; r++)
                    made[r] = make(r);

            attempts.AddRange(made.Where(static a => a != null));
        }

        HashSet<string> seen  = [];
        HashSet<string> valid = [];
        HashSet<string> twins = [];

        // Fields written over, and where the loop's reads of each differ
        HashSet<string>                           overwritten = [];
        Dictionary<string, (int first, int last)> unstable    = [];

        void Account()
        {
            twins = KeyTwins(attempts);
            seen.Clear();
            valid.Clear();

            foreach(RecoverableField f in attempts.SelectMany(static a => a.Fields))
            {
                seen.Add(f.Key);

                if(f.Valid) valid.Add(f.Key);
            }
        }

        // Sequence detection of a revolution, only where it is needed: everywhere but the fields this revolution
        // already reads right. A field read wrong, or not found at all (it can only be in a gap between those), is
        // covered; the rest is the equalizer's read.
        Attempt Detect(int r, Attempt equalizer)
        {
            double[] intervals = revolutions[r].ExtendedIntervals;

            // Fields this revolution reads right, by any decoder: where the equalizer reads them, right or not
            HashSet<string> right = attempts.Where(a => a.Revolution == r)
                                            .SelectMany(static a => a.Fields)
                                            .Where(static f => f.Valid)
                                            .Select(static f => f.Key)
                                            .ToHashSet();

            List<RecoverableField> good = equalizer.Fields
                                                   .Where(f => right.Contains(f.Key))
                                                   .OrderBy(static f => f.FirstCell)
                                                   .ToList();

            // What this revolution needs: the fields it does not read right, but those written over, of which only
            // where the reads differ is decided again, to tell whether their flux is weak there
            List<string> needed = seen.Where(k => !right.Contains(k) && !overwritten.Contains(k)).ToList();

            List<(long from, long to)> spans = equalizer.Fields.Where(f => unstable.ContainsKey(f.Key))
                                                        .Select(f => (f.DataCell +
                                                                      (long)unstable[f.Key].first * f.ByteCells -
                                                                      MARGIN_BEFORE,
                                                                      f.DataCell +
                                                                      (long)(unstable[f.Key].last + 1) * f.ByteCells +
                                                                      MARGIN_AFTER))
                                                        .ToList();

            if(needed.Count == 0 && seen.Count >= expectedFields && spans.Count == 0) return null;

            (double[,] shift, double sigma) = SequenceDetector.Learn(intervals, equalizer.Counts, cell, code);
            SequenceDetector detector = new(code, cell, shift, sigma);

            // Nothing read right on this revolution: all of it, from the index, and past it as far as half a turn, for
            // a field written across it; past that is the next turn of the same
            if(good.Count == 0 && (needed.Count > 0 || seen.Count < expectedFields))
            {
                double limit = revolutions[r].Duration * 1.5 - revolutions[r].ExtendedOrigin;
                double spent = 0;
                int    upTo  = 0;

                while(upTo < intervals.Length && spent + intervals[upTo] <= limit) spent += intervals[upTo++];

                int[] whole = revolutions[r].ExtendedFromTransition
                                  ? detector.Detect(intervals, 0, upTo, cell, code.Classes.Length / 2,
                                                    out double[] alignedWhole)
                                  : detector.Detect(intervals, upTo, out alignedWhole);

                return Make(r, 'E', whole, alignedWhole, alignedWhole, shift, sigma);
            }

            // Cell where each transition of the equalizer's read falls, to place the fields among the intervals
            int[]  counts = equalizer.Counts;
            long[] cellOf = new long[counts.Length];
            long   at     = -equalizer.Stream.Skipped;

            for(int i = 0; i < counts.Length; i++)
            {
                at        += counts[i];
                cellOf[i] =  at - 1;
            }

            List<(int start, int end)> stretches = [];
            List<(long first, long last)> ranges = [.. spans];

            void Add(long first, long last) => ranges.Add((first, last));

            void Stretch(long first, long last)
            {
                if(last <= first) return;

                int start = Math.Max(1, LowerBound(cellOf, first));
                int end   = Math.Min(counts.Length, LowerBound(cellOf, last) + 1);

                if(end <= start) return;

                if(stretches.Count > 0 && start <= stretches[^1].end)
                    stretches[^1] = (stretches[^1].start, Math.Max(stretches[^1].end, end));
                else
                    stretches.Add((start, end));
            }

            // The fields this revolution needs, where the equalizer places them
            List<RecoverableField> placed = equalizer.Fields.Where(f => needed.Contains(f.Key))
                                                     .OrderBy(static f => f.FirstCell)
                                                     .ToList();

            if(needed.Count == 0 && seen.Count >= expectedFields)
            {
                // Only where fields written over read differently
            }
            else if(seen.Count >= expectedFields && needed.All(k => placed.Any(f => f.Key == k)))
            {
                // All placed: around each of them, from a margin before it for the timing to settle
                foreach(RecoverableField f in placed)
                    Add(f.FirstCell - MARGIN_BEFORE, f.DataCell + (long)f.Bytes.Length * f.ByteCells + MARGIN_AFTER);
            }
            else
            {
                // Some field cannot be placed: it is in a gap between the good fields. Each stretch starts a margin
                // inside the good field before it, for the timing to settle on flux known to be right, and ends where
                // the next good field starts.
                long from = 0;

                foreach(RecoverableField f in good)
                {
                    Add(from, f.FirstCell);
                    from = Math.Max(from, f.DataCell + (long)f.Bytes.Length * f.ByteCells - MARGIN_BEFORE);
                }

                // Past the index, only as far as the first good field again: a field written across the index ends
                // before it, and what is after it is the next turn of what was already read
                Add(from, Math.Min(at, equalizer.Stream.Length + good[0].FirstCell));
            }

            foreach((long first, long last) in ranges.OrderBy(static x => x.first)) Stretch(first, last);

            List<int>    spliced        = [];
            List<double> splicedAligned = [];
            List<double> splicedTiming  = [];
            int          done           = 0;

            foreach((int start, int end) in stretches)
            {
                for(int i = done; i < start; i++)
                {
                    spliced.Add(counts[i]);
                    splicedAligned.Add(equalizer.Intervals[i]);
                    splicedTiming.Add(intervals[i]);
                }

                // The cell time just before the stretch, as the spindle's speed drifts
                int    back   = Math.Max(0, start - 256);
                double time   = 0;
                long   cells  = 0;

                for(int i = back; i < start; i++)
                {
                    time  += intervals[i];
                    cells += counts[i];
                }

                double period = cells > 0 ? Math.Clamp(time / cells, cell * 0.97, cell * 1.03) : cell;

                int[] found = detector.Detect(intervals, start, end - start, period, code.ClassOf(counts[start - 1]),
                                              out double[] aligned);

                spliced.AddRange(found);
                splicedAligned.AddRange(aligned);
                splicedTiming.AddRange(aligned);
                done = end;
            }

            for(int i = done; i < counts.Length; i++)
            {
                spliced.Add(counts[i]);
                splicedAligned.Add(equalizer.Intervals[i]);
                splicedTiming.Add(intervals[i]);
            }

            return Make(r, 'E', spliced.ToArray(), splicedAligned.ToArray(), splicedTiming.ToArray(), shift, sigma);
        }

        Attempt Loop(int r)
        {
            double[] intervals = revolutions[r].ExtendedIntervals;

            return Make(r, 'A', Pll.Counts(intervals, cell), intervals, intervals);
        }

        // The loop on the first revolutions; on the rest unless each of those reads every field right, and as many as
        // expected. A capture of dozens of revolutions of a sound track would otherwise be read dozens of times over
        // for nothing: a field read right is kept from the first revolution that reads it so, and the rest can only
        // read it the same. It must be every one of them: where some revolution misses a field, another may miss one
        // that none of the first read an address of, which only a later revolution finds.
        RunAll(r => r < LOOP_REVOLUTIONS ? Loop(r) : null);

        Account();

        bool sound = seen.Count > 0 && seen.Count >= expectedFields &&
                     attempts.All(a => a.Fields.Where(static f => f.Valid)
                                         .Select(static f => f.Key)
                                         .Distinct()
                                         .Count() ==
                                       seen.Count);

        if(revolutions.Count > LOOP_REVOLUTIONS && !sound)
        {
            RunAll(r => r >= LOOP_REVOLUTIONS ? Loop(r) : null);

            Account();
        }

        // The write splice at the index, from the loop's read of each revolution
        WriteSplice? splice = WriteSplices.OfTrack(WriteSplices.Find(attempts.Where(static a => a.Tier == 'A')
                                                              .Select(a => WriteSplices.Jumps(a.Counts, a.Timing,
                                                                          a.Stream.Skipped, a.Stream.Length))
                                                              .ToList(),
                                                      attempts[0].Stream.Length));

        // Fields whose data would run, past the index, into a field read right at the start of the track, or into their
        // own start: their end was written over, and no read can have it. They are not looked for any deeper.
        foreach(string key in seen.Where(k => !valid.Contains(k)))
        {
            List<(Attempt attempt, RecoverableField field)> reads = attempts.Where(static a => a.Tier == 'A')
                                                                            .SelectMany(a => a.Fields
                                                                                .Where(f => f.Key == key)
                                                                                .Select(f => (a, f)))
                                                                            .ToList();

            if(reads.Count > 0 && reads.All(x => OverrunsFirstField(x.attempt, x.field))) overwritten.Add(key);
        }

        bool Missing() => valid.Count + overwritten.Count < Math.Max(seen.Count, expectedFields);

        // Where the loop's reads of each field written over differ: only there are they decided again
        foreach(string key in overwritten)
        {
            byte[][] reads = attempts.Where(static a => a.Tier == 'A')
                                     .SelectMany(a => a.Fields.Where(f => f.Key == key).Take(1))
                                     .Select(static f => f.Bytes)
                                     .Where(b => b.Length > 0)
                                     .ToArray();

            if(reads.Length < WEAK_READS || reads.Any(b => b.Length != reads[0].Length)) continue;

            int first = -1;
            int last  = -1;

            for(int j = 0; j < reads[0].Length; j++)
            {
                if(reads.All(b => b[j] == reads[0][j])) continue;

                if(first < 0) first = j;

                last = j;
            }

            if(first >= 0) unstable[key] = (first, last);
        }

        // Every field read right on some revolution: done, as with any phase-locked loop. A field read right on one
        // revolution and wrong on another was read through noise; weak bits never read right (see DetectWeak).
        SignalReport signal;

        if(seen.Count > 0 && !Missing())
        {
            signal = new SignalReport(TrackContent.Recorded, cell, double.NaN, double.NaN, double.NaN, double.NaN,
                                      (int)Math.Round(revolutions.Average(static r => r.Transitions.Length)));
        }
        else
        {
            signal = SignalDetector.WithFields(Examined(), seen.Count);

            // Nothing recorded and no mark found: there is nothing to decode, and the deeper decoders would only spend
            // time on noise
            if(signal.Content == TrackContent.NoRecordedData)
            {
                return new TrackRecoveryResult
                {
                    Statistics = statistics,
                    Signal     = signal
                };
            }
        }

        // The deeper decoders run on a few revolutions at most: those the loop read best, which leave sequence
        // detection only the gaps around what is missing and give the cleanest reads of it to vote and repair
        HashSet<int> deep = attempts.Where(static a => a.Tier == 'A')
                                    .OrderByDescending(static a => a.Fields.Count(static f => f.Valid))
                                    .ThenBy(static a => a.Revolution)
                                    .Take(DEEP_REVOLUTIONS)
                                    .Select(static a => a.Revolution)
                                    .ToHashSet();

        // Where fields written over read differently, the deeper decoders tell whether their flux is weak there
        if(Missing() || unstable.Count > 0)
        {
            RunAll(r =>
            {
                if(!deep.Contains(r)) return null;

                (double[] equalized, int[] counts) = Equalizer.Equalize(revolutions[r].ExtendedIntervals, cell, code);

                return Make(r, 'B', counts, equalized, revolutions[r].ExtendedIntervals);
            }, true);

            Account();
        }

        // Every revolution, while anything is missing: voting and repair need all the reads they can get
        if((Missing() || unstable.Count > 0) && options.SequenceDetection)
        {
            Attempt[] equalized = attempts.Where(static a => a.Tier == 'B').ToArray();

            RunAll(r => deep.Contains(r) ? Detect(r, equalized.First(a => a.Revolution == r)) : null, true);

            Account();
        }

        // The bitstream: the read with most fields right, the cheapest decoder first
        Attempt best = attempts.OrderByDescending(static a => a.Fields.Count(static f => f.Valid))
                               .ThenBy(static a => a.Tier)
                               .ThenBy(static a => a.Revolution)
                               .First();

        Dictionary<string, WeakField> weak = [];

        foreach(string key in seen)
        {
            WeakField found = DetectWeak(key, attempts, best, seen, revolutions.Count);

            if(found == null) continue;

            weak[key] = found with { AtWriteSplice = AtSplice(found, splice, attempts[0].Stream.Length) };
        }

        Dictionary<string, RecoveredField> fields = [];
        double                             pass   = CrcRepair.ChancePass(decoder.Strength);

        // Every read of each field, the cheapest decoder first
        IEnumerable<IGrouping<string, (Attempt attempt, RecoverableField field)>> readsByField =
            attempts.OrderBy(static a => a.Tier)
                    .ThenBy(static a => a.Revolution)
                    .SelectMany(static a => a.Fields.Select(f => (attempt: a, field: f)))
                    .Where(r => !weak.ContainsKey(r.field.Key))
                    .GroupBy(static r => r.field.Key);

        foreach(IGrouping<string, (Attempt attempt, RecoverableField field)> field in readsByField)
        {
            List<(Attempt attempt, RecoverableField field)> passed = field.Where(static r => r.field.Valid).ToList();

            if(passed.Count == 0) continue;

            // Revolutions that read the same bytes as a read: a wrong read that passes its check is not read the same
            // on another revolution
            int Confirmations((Attempt attempt, RecoverableField field) read) =>
                passed.Where(o => o.attempt.Revolution != read.attempt.Revolution &&
                                  o.field.Bytes.AsSpan().SequenceEqual(read.field.Bytes))
                      .Select(static o => o.attempt.Revolution)
                      .Distinct()
                      .Count();

            (Attempt attempt, RecoverableField field) chosen = passed.MaxBy(Confirmations);
            int confirmed = Confirmations(chosen);

            // Unconfirmed, it may be wrong as often as the check lets a wrong field pass, once per revolution that read
            // it otherwise (calibration of 2026-12-13: 4 of 220,685 passing CRC-16 reads were wrong, on tracks where
            // the other reads failed)
            int disagreeing = field.Where(r => !r.field.Bytes.AsSpan().SequenceEqual(chosen.field.Bytes))
                                   .Select(static r => r.attempt.Revolution)
                                   .Distinct()
                                   .Count(r => passed.All(p => p.attempt.Revolution != r));

            // An 8-bit check passes one wrong field in 256: when another revolution read the field otherwise, a read
            // is taken only if a third confirms it (calibration of 2026-12-13: 1% of the reads passing one were wrong,
            // on tracks where the other reads failed). Read on one revolution only, as captures of a single turn do,
            // nothing contradicts it, and it is taken with the check's own chance of being wrong.
            if(confirmed == 0 && decoder.Strength == CheckStrength.Bits8 && disagreeing > 0) continue;

            double risk = confirmed > 0 ? 0 :
                          decoder.Strength == CheckStrength.Bits8 ? pass : Math.Min(1, pass * disagreeing);

            fields[field.Key] = new RecoveredField(chosen.field, chosen.field.Bytes, RecoveryMethod.Direct, risk,
                                                   chosen.attempt.Revolution, chosen.attempt.Tier);
        }

        List<string> failed = seen.Where(k => !fields.ContainsKey(k) &&
                                              !weak.ContainsKey(k) &&
                                              !overwritten.Contains(k))
                                  .Order()
                                  .ToList();

        if(!options.NoReconstruction)
        {
            foreach(string key in failed.ToList())
            {
                RecoveredField recovered = Reconstruct(key, attempts, revolutions, decoder, code, cell, options);

                if(recovered is null) continue;

                fields[key] = recovered;
                failed.Remove(key);
            }
        }

        if(seen.Count == 0) return Undecoded(statistics, signal, revolutions);

        Dictionary<string, UnrecoveredField> unrecovered = [];

        foreach(string key in failed.Concat(overwritten).Where(k => !weak.ContainsKey(k)))
        {
            UnrecoveredField data = Unrecovered(key, attempts, best, revolutions.Count, overwritten.Contains(key));

            if(data != null) unrecovered[key] = data;
        }

        MergeIdenticalTwins(fields, twins, failed, weak.Keys, unrecovered.Keys);

        return new TrackRecoveryResult
        {
            Statistics  = statistics,
            Signal      = signal,
            Decoder     = decoder,
            CellTime    = cell,
            Bitstream   = best.Stream,
            Revolution  = best.Revolution,
            Tier        = best.Tier,
            Fields      = fields,
            Failed      = failed,
            Weak        = weak,
            WeakMask    = Mask(weak.Values, best),
            Twins       = twins,
            Overwritten = overwritten.Order().ToList(),
            Unrecovered = unrecovered,
            WriteSplice = splice
        };
    }

    /// <summary>
    ///     Bytes around a weak region within which the write splice is taken to be its cause: where a write stops, its
    ///     erase gap leaves a stretch of flux of neither write before the cells of the next take over
    /// </summary>
    const long SPLICE_REACH = 32;

    /// <summary>
    ///     Whether the write splice is in or near a weak field's region, on the track or a turn past it. If no splice
    ///     was measured, it is taken to be at the index: a track is formatted writing from one index pulse to the next,
    ///     and the clock may jump too little there to be measured.
    /// </summary>
    static bool AtSplice(WeakField weak, WriteSplice? splice, long length)
    {
        WriteSplice s = splice ?? new WriteSplice(0, 0);

        long reach = SPLICE_REACH * weak.Field.ByteCells;
        long from  = weak.Field.DataCell + (long)weak.FirstByte       * weak.Field.ByteCells - reach;
        long to    = weak.Field.DataCell + (long)(weak.LastByte + 1) * weak.Field.ByteCells + reach;

        return s.Cell >= from && s.Cell <= to || s.Cell + length >= from && s.Cell + length <= to;
    }

    /// <summary>
    ///     The data of a field neither recovered nor weak: the bitstream's read of it, and every revolution's
    /// </summary>
    static UnrecoveredField Unrecovered(string key, List<Attempt> attempts, Attempt best, int revolutionCount,
                                        bool writtenOver)
    {
        // The bitstream's read; if it does not hold the field, the first that does, cheapest decoder first
        (Attempt attempt, RecoverableField field)? shown = null;

        foreach(Attempt a in attempts.OrderBy(a => a == best ? 0 : 1)
                                     .ThenBy(static a => a.Tier)
                                     .ThenBy(static a => a.Revolution))
        {
            foreach(RecoverableField f in a.Fields.Where(f => f.Key == key))
            {
                shown = (a, f);

                break;
            }

            if(shown != null) break;
        }

        if(shown is not { } read) return null;

        // Every revolution's read, by the deepest decoder that read it
        List<byte[]> reads = [];

        for(int r = 0; r < revolutionCount; r++)
        {
            byte[] bytes = attempts.Where(a => a.Revolution == r)
                                   .OrderByDescending(static a => a.Tier)
                                   .SelectMany(a => a.Fields.Where(f => f.Key == key).Take(1))
                                   .Select(static f => f.Bytes)
                                   .FirstOrDefault();

            if(bytes != null) reads.Add(bytes);
        }

        int onMedium = read.field.Bytes.Length;

        // Up to the index: the track was written from it, so what is past it is that write's start, not this field
        if(writtenOver)
        {
            onMedium = (int)Math.Clamp((read.attempt.Stream.Length - read.field.DataCell) / read.field.ByteCells, 0,
                                       read.field.Bytes.Length);
        }

        return new UnrecoveredField(read.field, read.field.Bytes, read.attempt.Revolution, read.attempt.Tier, onMedium,
                                    reads);
    }

    /// <summary>
    ///     Whether a field's data would end, past the index, after the start of the first field of the same read that
    ///     reads right, or after its own start: what should be there is that field instead, or the field itself again,
    ///     as with a sector longer than the track
    /// </summary>
    static bool OverrunsFirstField(Attempt attempt, RecoverableField field)
    {
        long end = field.DataCell + (long)field.Bytes.Length * field.ByteCells;

        if(end <= attempt.Stream.Length) return false;

        long first = attempt.Fields.Where(f => f.Valid && f.Key != field.Key)
                            .Select(static f => f.FirstCell)
                            .Append(field.FirstCell)
                            .Min();

        return end > attempt.Stream.Length + first;
    }

    /// <summary>
    ///     How far apart, as a share of the track, two reads of a field may be and still be the same sector
    /// </summary>
    const double SAME_PLACE = 0.02;

    /// <summary>
    ///     Keys the twins of every read by where they are on the track. A decoder numbers the fields of one address in
    ///     the order it reads them, so where one twin's address is not read, the other takes its number, and the reads
    ///     of two different sectors would be voted, repaired and judged weak together. The places of each address are
    ///     found over every read, those within <see cref="SAME_PLACE" /> of each other being one sector, the distance
    ///     wrapping at the index, and numbered from the index.
    /// </summary>
    /// <returns>Addresses that are on the track more than once</returns>
    static HashSet<string> KeyTwins(List<Attempt> attempts)
    {
        static string Address(string key) => key[..key.LastIndexOf('#')];

        static double Place(Attempt a, RecoverableField f) =>
            a.Stream.Length == 0 ? 0 : (double)f.FirstCell / a.Stream.Length % 1.0;

        static double Distance(double x, double y)
        {
            double d = Math.Abs(x - y);

            return Math.Min(d, 1 - d);
        }

        // Addresses some read found more than once
        HashSet<string> twins = attempts.SelectMany(static a => a.Fields
                                                                 .GroupBy(static f => Address(f.Key))
                                                                 .Where(static g => g.Count() > 1)
                                                                 .Select(static g => g.Key))
                                        .ToHashSet();

        if(twins.Count == 0) return twins;

        foreach(string address in twins)
        {
            // The places of the address, one per sector
            List<double> places = [];

            foreach(double place in attempts.SelectMany(a => a.Fields
                                                             .Where(f => Address(f.Key) == address)
                                                             .Select(f => Place(a, f)))
                                            .Order())
            {
                if(places.All(p => Distance(p, place) >= SAME_PLACE)) places.Add(place);
            }

            places.Sort();

            foreach(Attempt a in attempts)
            {
                for(int i = 0; i < a.Fields.Length; i++)
                {
                    if(Address(a.Fields[i].Key) != address) continue;

                    double place = Place(a, a.Fields[i]);
                    int    twin  = Enumerable.Range(0, places.Count).MinBy(p => Distance(places[p], place));

                    a.Fields[i] = a.Fields[i] with { Key = $"{address}#{twin}" };
                }
            }
        }

        return twins;
    }

    /// <summary>
    ///     Copies of an address with the same mark and data are one sector, wherever they are on the track (user,
    ///     2026-12-13): a damaged track can show the address of another field again. Where every copy was read right,
    ///     the first from the index is kept, the others dropped, and the twins left are numbered again from the index.
    /// </summary>
    static void MergeIdenticalTwins(Dictionary<string, RecoveredField> fields, HashSet<string> twins,
                                    IEnumerable<string> failed, IEnumerable<string> weak,
                                    IEnumerable<string> unrecovered)
    {
        static string Address(string key) => key[..key.LastIndexOf('#')];

        HashSet<string> unread = failed.Concat(weak).Concat(unrecovered).Select(Address).ToHashSet();

        foreach(string address in twins.ToList())
        {
            if(unread.Contains(address)) continue;

            static int Twin(string key) => int.Parse(key[(key.LastIndexOf('#') + 1)..]);

            List<KeyValuePair<string, RecoveredField>> copies = fields.Where(f => Address(f.Key) == address)
                                                                      .OrderBy(static f => Twin(f.Key))
                                                                      .ToList();

            List<RecoveredField> kept = [];

            foreach(KeyValuePair<string, RecoveredField> copy in copies)
            {
                fields.Remove(copy.Key);

                if(kept.Any(k => k.Field.Mark == copy.Value.Field.Mark &&
                                 k.Bytes.AsSpan().SequenceEqual(copy.Value.Bytes)))
                    continue;

                kept.Add(copy.Value);
            }

            for(int i = 0; i < kept.Count; i++)
                fields[$"{address}#{i}"] = kept[i] with { Field = kept[i].Field with { Key = $"{address}#{i}" } };

            if(kept.Count < 2) twins.Remove(address);
        }
    }

    /// <summary>Cells after a field's check where sequence detection goes on</summary>
    const int MARGIN_AFTER = 256;

    /// <summary>
    ///     Revolutions the equalizer, sequence detection and repair are run on, at most. A capture may hold dozens;
    ///     past a few, another deep read of a damaged field adds little, and costs as much as the first. Voting still
    ///     takes every read.
    /// </summary>
    const int DEEP_REVOLUTIONS = 8;

    /// <summary>
    ///     Revolutions the phase-locked loop reads first. It reads the rest unless each of these reads every field
    ///     found right, and as many as expected. The write splice is measured on the revolutions read.
    /// </summary>
    const int LOOP_REVOLUTIONS = 8;

    /// <summary>Cells before a stretch where sequence detection starts, for its timing to settle</summary>
    const int MARGIN_BEFORE = 2048;

    /// <summary>Revolutions needed to tell a weak field: with fewer, a difference may be one bad read</summary>
    const int WEAK_READS = 3;

    /// <summary>
    ///     Bytes at the end of a weak field, its check at least, that must read the same on every revolution
    /// </summary>
    const int STABLE_TAIL = 2;

    /// <summary>Share of revolutions the other fields of the track must read the same with the loop alone</summary>
    const double HEALTHY = 0.8;

    /// <summary>
    ///     Whether a field is weak (plan R14): a region of it reads differently on the revolutions, beyond the read
    ///     noise, while the rest of it and of its track reads the same.
    ///     <list type="bullet">
    ///         <item>Never read right: a field any read of which checks is not weak, it was read through noise.</item>
    ///         <item>Beyond the read noise: each revolution's read is the deepest decoder's, which removes what the
    ///         read channel adds.</item>
    ///         <item>A region: the bytes that differ are at least half of those between the first and the last of them,
    ///         and no version of the region is the read of most revolutions; a few bad reads of a stable region are not
    ///         weak.</item>
    ///         <item>In step after it: the field's check reads the same on every revolution. A read that lost its bit
    ///         sync at a defect differs to the end of the field.</item>
    ///         <item>The rest of the track healthy: every other field reads the same with the loop alone on most
    ///         revolutions. Weak bits are mastered on good media; a damaged track reads differently in many
    ///         places.</item>
    ///     </list>
    /// </summary>
    static WeakField DetectWeak(string key, List<Attempt> attempts, Attempt best, HashSet<string> seen,
                                int revolutionCount)
    {
        if(revolutionCount < WEAK_READS) return null;

        // A read that checks is what was written, read through noise: weak bits read as chance, and chance passes a
        // check once in 65536 reads. Protections write their weak fields to fail it, which is what they test for.
        if(attempts.Any(a => a.Fields.Any(f => f.Key == key && f.Valid))) return null;

        // The read of each revolution
        List<(int revolution, RecoverableField field)> reads = [];

        for(int r = 0; r < revolutionCount; r++)
        {
            List<(char tier, RecoverableField field)> ofRevolution = attempts.Where(a => a.Revolution == r)
                                                                             .SelectMany(a => a.Fields
                                                                                 .Where(f => f.Key == key)
                                                                                 .Select(f => (a.Tier, f)))
                                                                             .ToList();

            if(ofRevolution.Count == 0) continue;

            (char _, RecoverableField chosen) = ofRevolution.Where(static x => x.field.Valid)
                                                            .OrderBy(static x => x.tier)
                                                            .Concat(ofRevolution.OrderByDescending(static x => x.tier))
                                                            .First();

            reads.Add((r, chosen));
        }

        // Reads of the same mark and length
        List<(int revolution, RecoverableField field)> rows = reads.GroupBy(static x => (x.field.Mark,
                                                                                x.field.Bytes.Length))
                                                                   .OrderByDescending(static g => g.Count())
                                                                   .FirstOrDefault()
                                                                  ?.ToList() ??
                                                              [];

        if(rows.Count < WEAK_READS) return null;

        int length = rows[0].field.Bytes.Length;
        int first  = -1;
        int last   = -1;
        int count  = 0;

        for(int j = 0; j < length; j++)
        {
            byte value = rows[0].field.Bytes[j];

            if(rows.All(x => x.field.Bytes[j] == value)) continue;

            if(first < 0) first = j;

            last = j;
            count++;
        }

        if(count < 2 || count * 2 < last - first + 1) return null;

        // The read in step again after the region: its last bytes, the stored check, the same on every revolution. A
        // read that loses its bit sync at a defect is garbage to the end of the field, differently every time.
        if(last >= length - STABLE_TAIL) return null;

        int majority = rows.GroupBy(x => Convert.ToHexString(x.field.Bytes, first, last - first + 1))
                           .Max(static g => g.Count());

        if(majority * 2 > rows.Count) return null;

        // The rest of the track: every other field read the same with the loop alone on most revolutions, right or not
        // (a field written with a bad check reads the same every time)
        List<Attempt> loop = attempts.Where(static a => a.Tier == 'A').ToList();

        foreach(string other in seen.Where(k => k != key))
        {
            int same = loop.SelectMany(a => a.Fields.Where(f => f.Key == other).Take(1))
                           .GroupBy(static f => Convert.ToHexString(f.Bytes))
                           .Select(static g => g.Count())
                           .DefaultIfEmpty(0)
                           .Max();

            if(same < loop.Count * HEALTHY) return null;
        }

        // Its bytes: as read on the bitstream's revolution, if it holds the field
        (int revolution, RecoverableField field) shown = rows.FirstOrDefault(x => x.revolution == best.Revolution);

        if(shown.field.Bytes is null) shown = rows[0];

        return new WeakField(shown.field, shown.field.Bytes, shown.revolution, first, last,
                             rows.Select(static x => x.field.Bytes).ToList());
    }

    /// <summary>
    ///     The weak mask of the bitstream: the cells of each weak region, where the bitstream's read holds it
    /// </summary>
    static byte[] Mask(IEnumerable<WeakField> weak, Attempt best)
    {
        byte[] mask = null;

        foreach(WeakField w in weak)
        {
            RecoverableField? inBest = best.Fields.Where(f => f.Key == w.Field.Key)
                                           .Select(static f => (RecoverableField?)f)
                                           .FirstOrDefault();

            if(inBest is null) continue;

            mask ??= new byte[best.Stream.Bits.Length];

            long from = inBest.Value.DataCell + (long)w.FirstByte * inBest.Value.ByteCells;
            long to = Math.Min(best.Stream.Length,
                               inBest.Value.DataCell + (long)(w.LastByte + 1) * inBest.Value.ByteCells);

            for(long c = from; c < to; c++) mask[c >> 3] |= (byte)(0x80 >> (int)(c & 7));
        }

        return mask;
    }

    /// <summary>
    ///     A track no decoder found a mark on. A bitstream needs a clock, not an encoding: if the flux was written by
    ///     one, its cells are counted at the cell time the signal detector measured, which is the longest at which
    ///     every interval is a whole number of cells, not the cell time of a family guessed from the histogram. Without
    ///     a clock there is no bitstream: one made at a guessed cell time would be invented; the flux keeps the track.
    /// </summary>
    static TrackRecoveryResult Undecoded(FluxStatistics statistics, SignalReport signal,
                                         IReadOnlyList<Revolution> revolutions)
    {
        if(signal.Content == TrackContent.NoRecordedData || !signal.Clocked)
        {
            return new TrackRecoveryResult
            {
                Statistics = statistics,
                Signal     = signal
            };
        }

        return new TrackRecoveryResult
        {
            Statistics = statistics,
            Signal     = signal,
            CellTime   = signal.CellTime,
            Bitstream  = Pll.Recover(revolutions[0], signal.CellTime),
            Revolution = 0,
            Tier       = 'A'
        };
    }

    /// <summary>First index whose value is not below a value, in a sorted array</summary>
    static int LowerBound(long[] values, long value)
    {
        int low  = 0;
        int high = values.Length;

        while(low < high)
        {
            int mid = (low + high) >>> 1;

            if(values[mid] < value)
                low = mid + 1;
            else
                high = mid;
        }

        return low;
    }

    /// <summary>Voting, splicing and repair of a field no read got right, in that order</summary>
    static RecoveredField Reconstruct(string key, List<Attempt> attempts, IReadOnlyList<Revolution> revolutions,
                                      IRecoverableDecoder decoder, CellCode code, double cell, RecoveryOptions options)
    {
        double chance = CrcRepair.ChancePass(decoder.Strength);

        // A check that passes too many wrong fields can not tell a reconstruction is right
        if(decoder.Strength == CheckStrength.None) return null;

        if(decoder.Strength == CheckStrength.Bits8 && !options.RepairWeakChecks) return null;

        List<(Attempt attempt, RecoverableField field)> reads =
            attempts.SelectMany(a => a.Fields.Where(f => f.Key == key).Select(f => (a, f))).ToList();

        // The reads that agree on the mark and length, the most common of them
        IGrouping<(byte mark, int length), (Attempt attempt, RecoverableField field)> group =
            reads.GroupBy(static r => (r.field.Mark, r.field.Bytes.Length)).OrderByDescending(static g => g.Count())
                 .FirstOrDefault();

        if(group is null) return null;

        List<(Attempt attempt, RecoverableField field)> rows     = group.ToList();
        RecoverableField                                template = rows[0].field;

        if(options.Voting && rows.Count >= 3 && chance <= options.RiskThreshold)
        {
            int    length   = template.Bytes.Length;
            byte[] majority = new byte[length];
            List<(double cost, int at, byte value)> alternatives = [];

            for(int j = 0; j < length; j++)
            {
                int[] votes = new int[256];

                foreach((Attempt _, RecoverableField f) in rows) votes[f.Bytes[j]]++;

                int first  = Array.IndexOf(votes, votes.Max());
                majority[j] = (byte)first;

                int secondCount = votes.Where((_, v) => v != first).Max();

                if(secondCount == 0) continue;

                int second = Enumerable.Range(0, 256).First(v => v != first && votes[v] == secondCount);
                alternatives.Add((Math.Log((votes[first] + 0.5) / (secondCount + 0.5)), j, (byte)second));
            }

            if(decoder.Verify(template, majority))
                return new RecoveredField(template, majority, RecoveryMethod.Voted, chance, -1, 'V');

            if(options.Splice && alternatives.Count > 0)
            {
                alternatives.Sort(static (x, y) => x.cost.CompareTo(y.cost));

                List<double>                       tested  = [];
                List<(double cost, byte[] bytes)> passing = [];

                void Test(params (double cost, int at, byte value)[] changes)
                {
                    byte[] candidate = (byte[])majority.Clone();

                    foreach((double _, int at, byte value) in changes) candidate[at] = value;

                    double cost = changes.Sum(static c => c.cost);
                    tested.Add(cost);

                    if(decoder.Verify(template, candidate)) passing.Add((cost, candidate));
                }

                foreach((double cost, int at, byte value) a in alternatives.Take(64)) Test(a);

                if(passing.Count == 0)
                {
                    List<(double cost, int at, byte value)> top = alternatives.Take(16).ToList();

                    for(int x = 0; x < top.Count; x++)
                        for(int y = x + 1; y < top.Count; y++)
                            Test(top[x], top[y]);
                }

                if(passing.Count > 0 &&
                   passing.Select(static p => Convert.ToHexString(p.bytes)).Distinct().Count() == 1)
                {
                    (double best, byte[] spliced) = passing.MinBy(static p => p.cost);

                    // Its share of every splice of one or two bytes the reads allow, tested or not: where every
                    // alternative costs the same, the share of those tested only says how many were (calibration
                    // of 2026-12-13, wrong 1.95% against 0.2% estimated)
                    double reference = Math.Min(tested.Min(), alternatives[0].cost);
                    double share     = Math.Exp(-(best - reference)) /
                                       CrcRepair.AllMass(alternatives.Select(static a => a.cost), reference);
                    double risk      = chance / (share + chance);

                    if(risk <= options.RiskThreshold)
                        return new RecoveredField(template, spliced, RecoveryMethod.Spliced, risk, -1, 'S');
                }
            }
        }

        if(!options.Repair) return null;

        // Repair each read whose cells are known with their timing, the most detailed decoders first; two repairs that
        // disagree cancel each other. The reads are repaired at the same time, and their repairs weighed in that order.
        (Attempt attempt, RecoverableField field)[] repairable = rows.Where(static r => r.attempt.Tier is 'E' or 'B')
                                                                     .OrderByDescending(static r => r.attempt.Tier)
                                                                     .ThenBy(static r => r.attempt.Revolution)
                                                                     .Take(DEEP_REVOLUTIONS)
                                                                     .ToArray();

        (byte[] bytes, double risk)?[] results = new (byte[] bytes, double risk)?[repairable.Length];

        Parallel.For(0, repairable.Length, i =>
        {
            (Attempt attempt, RecoverableField field) = repairable[i];

            double[,] shift = attempt.Shift;
            double    sigma = attempt.Sigma;

            if(shift is null)
                (shift, sigma) = SequenceDetector.Learn(attempt.Intervals, attempt.Counts, cell, code);

            results[i] = CrcRepair.Repair(revolutions[attempt.Revolution],
                                          attempt.Intervals,
                                          attempt.Counts,
                                          cell,
                                          code,
                                          shift,
                                          sigma,
                                          decoder,
                                          field,
                                          attempt.Timing,
                                          attempt.Stream.Skipped);
        });

        RecoveredField repaired = null;

        for(int i = 0; i < repairable.Length; i++)
        {
            (Attempt attempt, RecoverableField field) = repairable[i];

            if(results[i] is not { } r || r.risk > options.RiskThreshold) continue;

            if(repaired != null && !repaired.Bytes.AsSpan().SequenceEqual(r.bytes)) return null;

            if(repaired == null || r.risk < repaired.Risk)
                repaired = new RecoveredField(field, r.bytes, RecoveryMethod.Repaired, r.risk, attempt.Revolution,
                                              attempt.Tier);
        }

        return repaired;
    }
}