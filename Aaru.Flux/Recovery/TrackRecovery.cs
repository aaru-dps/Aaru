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
using Aaru.CommonTypes.Enums;

namespace Aaru.Flux.Recovery;

/// <summary>
///     Switches of the recovery engine. Techniques that can make a wrong field look right (voting, splicing, repair)
///     each have one, and the master switch turns them all off: only fields read as they are, with their check passing,
///     are kept. Recovery design §7.1.
/// </summary>
public sealed class RecoveryOptions
{
    /// <summary>Only fields read as they are: no voting, splicing or repair</summary>
    public bool NoReconstruction { get; init; }

    /// <summary>Byte-wise majority of the failed reads of a field, checked once</summary>
    public bool Voting { get; init; } = true;

    /// <summary>Trying the runner-up value of the bytes the reads disagree on</summary>
    public bool Splice { get; init; } = true;

    /// <summary>Repairing fields by the most likely cell errors</summary>
    public bool Repair { get; init; } = true;

    /// <summary>Repair also fields whose check is an 8-bit checksum, which one wrong field in 256 passes</summary>
    public bool RepairWeakChecks { get; init; }

    /// <summary>Sequence detection on revolutions with fields not read yet</summary>
    public bool SequenceDetection { get; init; } = true;

    /// <summary>Highest risk of being wrong a reconstructed field may have to be kept</summary>
    public double RiskThreshold { get; init; } = 1e-4;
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
/// <param name="Risk">Chance they are wrong: 0 for fields read as they are</param>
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
    ///     Decoder that reads the track, <c>null</c> if none found a mark on it: with <see cref="Signal" /> recorded, the
    ///     track is in an encoding not known, and its bitstream is still kept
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
}

/// <summary>
///     Recovers a track from all its revolutions, cheapest first (recovery design §8): every revolution through the
///     phase-locked loop; where fields are still missing, through the equalizer, then sequence detection; then, for each
///     field no read got right, voting across all reads, splicing and repair, as the options allow. Before anything,
///     the signal detector says whether the track is recorded at all: the deeper decoders are not run on a track that
///     holds no recorded data and where the loop found no mark, as there is nothing for them to find.
/// </summary>
public static class TrackRecovery
{
    sealed class Attempt
    {
        public int        Revolution;
        public char       Tier;
        public int[]      Counts;
        public double[]   Intervals;
        public CellStream Stream;
        public RecoverableField[] Fields;
        public double[,]  Shift;
        public double     Sigma;
    }

    /// <summary>Family of the encodings a decoder reads</summary>
    static EncodingFamily FamilyOf(IRecoverableDecoder decoder) => decoder.Encodings.FirstOrDefault() switch
    {
        FloppyEncoding.Fm or FloppyEncoding.EmuFm => EncodingFamily.Fm,
        FloppyEncoding.Mfm or FloppyEncoding.AmigaMfm or FloppyEncoding.M2fmDec or FloppyEncoding.M2fmIntel =>
            EncodingFamily.Mfm,
        _ => EncodingFamily.Gcr
    };

    /// <summary>Recovers a track</summary>
    /// <param name="revolutions">Revolutions of every capture of the track</param>
    /// <param name="decoders">Format decoders to try</param>
    /// <param name="options">Switches</param>
    /// <param name="expectedFields">
    ///     Fields the track is expected to have, from the rest of the disk; 0 if not known. Where the cheaper decoders do
    ///     not read even the fields' addresses, this is how the engine knows to go on.
    /// </param>
    /// <returns>What was recovered</returns>
    public static TrackRecoveryResult Recover(IReadOnlyList<Revolution> revolutions,
                                              IReadOnlyList<IRecoverableDecoder> decoders, RecoveryOptions options,
                                              int expectedFields = 0)
    {
        FluxStatistics statistics = FluxAnalysis.Analyze(revolutions);
        SignalReport   signal     = SignalDetector.Examine(revolutions);

        if(revolutions.Count == 0)
        {
            return new TrackRecoveryResult
            {
                Statistics = statistics,
                Signal     = signal
            };
        }

        // Which family, cell time and decoder: the one that reads most fields right on the first revolutions; on
        // damaged tracks the phase-locked loop may read none right, then the one that finds most of their marks; and if
        // none finds any, the best hypothesis a decoder reads, for the deeper decoders to try
        IRecoverableDecoder decoder   = null;
        double              cell      = statistics.CellTime;
        long                bestScore = -1;
        int                 bestMarks = 0;

        foreach(FamilyHypothesis hypothesis in statistics.Hypotheses.Take(6))
        {
            foreach(IRecoverableDecoder candidate in decoders.Where(d => FamilyOf(d) == hypothesis.Family))
            {
                long score = 0;
                int  marks = 0;

                foreach(Revolution revolution in revolutions.Take(2))
                {
                    CellStream         stream = Pll.Recover(revolution, hypothesis.CellTime);
                    RecoverableField[] found  = candidate.Fields(stream.Bits, stream.Length);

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

        signal = SignalDetector.WithFields(signal, bestMarks);

        if(decoder is null) return Undecoded(statistics, signal, revolutions);

        CellCode      code     = CellCode.For(FamilyOf(decoder));
        List<Attempt> attempts = [];

        void Run(int r, char tier, int[] counts, double[] intervals, double[,] shift = null, double sigma = 0)
        {
            CellStream stream = Pll.ToStream(counts, revolutions[r], cell);

            attempts.Add(new Attempt
            {
                Revolution = r,
                Tier       = tier,
                Counts     = counts,
                Intervals  = intervals,
                Stream     = stream,
                Fields     = decoder.Fields(stream.Bits, stream.Length),
                Shift      = shift,
                Sigma      = sigma
            });
        }

        HashSet<string> seen  = [];
        HashSet<string> valid = [];

        void Account()
        {
            foreach(RecoverableField f in attempts.SelectMany(static a => a.Fields))
            {
                seen.Add(f.Key);

                if(f.Valid) valid.Add(f.Key);
            }
        }

        for(int r = 0; r < revolutions.Count; r++)
        {
            double[] intervals = revolutions[r].Intervals;
            Run(r, 'A', Pll.Counts(intervals, cell), intervals);
        }

        Account();

        signal = SignalDetector.WithFields(signal, seen.Count);

        // Nothing recorded and no mark found: there is nothing to decode, and the deeper decoders would only spend time
        // on noise
        if(signal.Content == TrackContent.NoRecordedData)
        {
            return new TrackRecoveryResult
            {
                Statistics = statistics,
                Signal     = signal
            };
        }

        bool Missing() => valid.Count < Math.Max(seen.Count, expectedFields);

        if(Missing())
        {
            for(int r = 0; r < revolutions.Count; r++)
            {
                (double[] equalized, int[] counts) = Equalizer.Equalize(revolutions[r].Intervals, cell, code);
                Run(r, 'B', counts, equalized);
            }

            Account();
        }

        // Every revolution, while anything is missing: voting and repair need all the reads they can get
        if(Missing() && options.SequenceDetection)
        {
            for(int r = 0; r < revolutions.Count; r++)
            {
                double[] intervals = revolutions[r].Intervals;
                int[]    first     = attempts.First(a => a.Revolution == r && a.Tier == 'B').Counts;

                (double[,] shift, double sigma) = SequenceDetector.Learn(intervals, first, cell, code);

                int[] counts = new SequenceDetector(code, cell, shift, sigma).Detect(intervals, out double[] aligned);
                Run(r, 'E', counts, aligned, shift, sigma);
                Account();
            }
        }

        // The bitstream: the read with most fields right, the cheapest decoder first
        Attempt best = attempts.OrderByDescending(static a => a.Fields.Count(static f => f.Valid))
                               .ThenBy(static a => a.Tier)
                               .ThenBy(static a => a.Revolution)
                               .First();

        Dictionary<string, RecoveredField> fields = [];

        foreach(Attempt a in attempts.OrderBy(static a => a.Tier).ThenBy(static a => a.Revolution))
        {
            foreach(RecoverableField f in a.Fields.Where(static f => f.Valid))
                fields.TryAdd(f.Key, new RecoveredField(f, f.Bytes, RecoveryMethod.Direct, 0, a.Revolution, a.Tier));
        }

        List<string> failed = seen.Where(k => !fields.ContainsKey(k)).Order().ToList();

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

        return new TrackRecoveryResult
        {
            Statistics = statistics,
            Signal     = signal,
            Decoder    = decoder,
            CellTime   = cell,
            Bitstream  = best.Stream,
            Revolution = best.Revolution,
            Tier       = best.Tier,
            Fields     = fields,
            Failed     = failed
        };
    }

    /// <summary>
    ///     A track no decoder found a mark on. A bitstream needs a clock, not an encoding: if the flux was written by one,
    ///     its cells are counted at the cell time the signal detector measured, which is the longest at which every
    ///     interval is a whole number of cells, not the cell time of a family guessed from the histogram. Without a clock
    ///     there is no bitstream: one made at a guessed cell time would be invented; the flux keeps the track.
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

                if(passing.Count > 0 && passing.Select(static p => Convert.ToHexString(p.bytes)).Distinct().Count() == 1)
                {
                    (double best, byte[] spliced) = passing.MinBy(static p => p.cost);

                    double minimum = tested.Min();
                    double share   = Math.Exp(-(best - minimum)) / (2 * tested.Sum(c => Math.Exp(-(c - minimum))));
                    double risk    = chance / (share + chance);

                    if(risk <= options.RiskThreshold)
                        return new RecoveredField(template, spliced, RecoveryMethod.Spliced, risk, -1, 'S');
                }
            }
        }

        if(!options.Repair) return null;

        // Repair each read whose cells are known with their timing, the most detailed decoders first; two repairs that
        // disagree cancel each other
        RecoveredField repaired = null;

        foreach((Attempt attempt, RecoverableField field) in rows.Where(static r => r.attempt.Tier is 'E' or 'B')
                                                                .OrderByDescending(static r => r.attempt.Tier))
        {
            double[,] shift = attempt.Shift;
            double    sigma = attempt.Sigma;

            if(shift is null)
                (shift, sigma) = SequenceDetector.Learn(attempt.Intervals, attempt.Counts, cell, code);

            (byte[] bytes, double risk)? result = CrcRepair.Repair(revolutions[attempt.Revolution],
                                                                   attempt.Intervals,
                                                                   attempt.Counts,
                                                                   cell,
                                                                   code,
                                                                   shift,
                                                                   sigma,
                                                                   decoder,
                                                                   field);

            if(result is not { } r || r.risk > options.RiskThreshold) continue;

            if(repaired != null && !repaired.Bytes.AsSpan().SequenceEqual(r.bytes)) return null;

            if(repaired == null || r.risk < repaired.Risk)
                repaired = new RecoveredField(field, r.bytes, RecoveryMethod.Repaired, r.risk, attempt.Revolution,
                                              attempt.Tier);
        }

        return repaired;
    }
}