// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : SequenceDetector.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decides the cells of a revolution by sequence detection.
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
using System.Runtime.Intrinsics;

namespace Aaru.Flux.Recovery;

/// <summary>
///     Sequence detection: instead of deciding each interval alone, as a phase-locked loop does, it keeps the most likely
///     sequences of cells for the whole revolution (a beam), each with its own timing, and decides at the end. Besides
///     the run lengths of the code, every transition may be a code violation, a transition after a dropped one, a
///     spurious one, or the start of a damaged stretch the timing has to resync after.
/// </summary>
/// <remarks>
///     Observation model: t(n) = tau(n) + shift(k(n), k(n+1)) + noise, tau(n) = tau(n-1) + k(n) * period. The shift of a
///     transition depends on the interval after it, so it is applied one step late. Noise is Student-t (4 degrees of
///     freedom): real flux has more large errors than a Gaussian. Recovery design §4; measured on real disks in §1.3.
/// </remarks>
public sealed class SequenceDetector
{
    const double NU = 4.0;

    readonly double   _alpha;
    readonly double   _beta;
    readonly int      _beam;
    readonly double   _cellTime;
    readonly CellCode _code;
    readonly double   _lpDrop;
    readonly double   _lpReal;
    readonly double   _lpResync;
    readonly double   _lpSpur;
    readonly double   _lpViolation;
    readonly double[,] _shift;
    readonly double   _sigma;
    readonly (int first, int second)[] _drops;

    /// <summary>Creates a detector</summary>
    /// <param name="code">Code of the encoding</param>
    /// <param name="cellTime">Nominal cell time, in nanoseconds</param>
    /// <param name="shift">Shift of a transition by the classes of the intervals before and after it, nanoseconds</param>
    /// <param name="sigma">Scale of the timing noise, in nanoseconds</param>
    /// <param name="beam">Sequences kept</param>
    /// <param name="alpha">How much of the timing error a sequence's phase follows</param>
    /// <param name="beta">How much of the timing error a sequence's period follows</param>
    /// <param name="dropProbability">Prior of a transition lost</param>
    /// <param name="spuriousProbability">Prior of a transition that is not real</param>
    public SequenceDetector(CellCode code, double cellTime, double[,] shift, double sigma, int beam = 24,
                            double alpha = 0.25, double beta = 0.004, double dropProbability = 1e-4,
                            double spuriousProbability = 1e-4)
    {
        _code     = code;
        _cellTime = cellTime;
        _shift    = shift;
        _sigma    = sigma;
        _beam     = beam;
        _alpha    = alpha;
        _beta     = beta;

        _drops = (from a in code.Classes from b in code.Classes select (a, b)).ToArray();

        _lpDrop      = Math.Log(dropProbability / _drops.Length);
        _lpSpur      = Math.Log(spuriousProbability) - Math.Log(4 * cellTime);
        _lpReal      = Math.Log(1 - dropProbability - spuriousProbability);
        _lpResync    = Math.Log(1e-6) - 8.0;
        _lpViolation = Math.Log(1e-3);
    }

    /// <summary>Learns the shift table and the noise scale of a revolution, from the cells a first decode gives</summary>
    /// <param name="intervals">Intervals, in nanoseconds</param>
    /// <param name="counts">Cells of each interval, from a first decode</param>
    /// <param name="cellTime">Nominal cell time, in nanoseconds</param>
    /// <param name="code">Code of the encoding</param>
    /// <returns>Shift table by class indexes, and noise scale</returns>
    public static (double[,] shift, double sigma) Learn(double[] intervals, int[] counts, double cellTime,
                                                        CellCode code)
    {
        int n = intervals.Length;

        // Deviation of each transition from its ideal time, less the slow drift (spindle speed)
        double[] deviation = new double[n];
        double   t         = 0;
        double   ideal     = 0;

        for(int i = 0; i < n; i++)
        {
            t            += intervals[i];
            ideal        += counts[i] * cellTime;
            deviation[i] =  t - ideal;
        }

        const int window   = 64;
        double[]  residual = new double[n];
        double[]  prefix   = new double[n + 1];

        for(int i = 0; i < n; i++) prefix[i + 1] = prefix[i] + deviation[i];

        for(int i = 0; i < n; i++)
        {
            int lo = Math.Max(0, i - window / 2);
            int hi = Math.Min(n, i + window / 2);
            residual[i] = deviation[i] - (prefix[hi] - prefix[lo]) / (hi - lo);
        }

        int       classes = code.Classes.Length;
        double[,] shift   = new double[classes, classes];
        double    sum     = 0;
        int       learned = 0;

        for(int a = 0; a < classes; a++)
        {
            for(int b = 0; b < classes; b++)
            {
                List<double> samples = [];

                for(int i = 0; i + 1 < n; i++)
                    if(counts[i] == code.Classes[a] && counts[i + 1] == code.Classes[b])
                        samples.Add(residual[i]);

                if(samples.Count <= 30) continue;

                shift[a, b] =  Median(samples);
                sum         += shift[a, b];
                learned++;
            }
        }

        // Shifts are relative to each other
        double mean = learned > 0 ? sum / learned : 0;

        for(int a = 0; a < classes; a++)
            for(int b = 0; b < classes; b++)
                shift[a, b] -= mean;

        double   median     = Median(residual);
        double[] deviations = residual.Select(r => Math.Abs(r - median)).ToArray();
        double   sigma      = Math.Max(1.4826 * Median(deviations), 0.02 * cellTime);

        return (shift, sigma);
    }

    static double Median(IEnumerable<double> values)
    {
        double[] sorted = values.ToArray();

        Array.Sort(sorted);

        if(sorted.Length == 0) return 0;

        int mid = sorted.Length / 2;

        return sorted.Length % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2;
    }

    /// <summary>Candidates found and sorted first at each step: the beam, with room for the ones dropped as repeats</summary>
    const int SELECTED = 48;

    /// <summary>The k-th smallest of the first values of an array, which it reorders</summary>
    static double Select(double[] values, int count, int k)
    {
        int left  = 0;
        int right = count - 1;

        while(left < right)
        {
            double pivot = values[(left + right) >>> 1];
            int    a     = left;
            int    b     = right;

            while(a <= b)
            {
                while(values[a] < pivot) a++;
                while(values[b] > pivot) b--;

                if(a > b) continue;

                (values[a], values[b]) = (values[b], values[a]);
                a++;
                b--;
            }

            if(k - 1 <= b)
                right = b;
            else if(k - 1 >= a)
                left = a;
            else
                break;
        }

        return values[k - 1];
    }

    /// <summary>
    ///     Puts the best few of the candidates from an index on, in order, first: the <see cref="SELECTED" /> of lowest
    ///     key, ties in the order they were made, found in linear time; the others after them in any order
    /// </summary>
    /// <returns>Index after the ones put in order</returns>
    static int NextFew(double[] keys, int[] order, int from, int count, double[] scratch, int[] spare)
    {
        int left = count - from;

        // Each time more than the last: where the first few were not enough, most are repeats
        int wanted = Math.Max(SELECTED, from);

        if(left <= wanted)
        {
            SortRange(keys, order, from, left);

            return count;
        }

        for(int c = 0; c < left; c++) scratch[c] = keys[order[from + c]];

        double threshold = Select(scratch, left, wanted);
        int    few       = 0;
        int    rest      = 0;

        for(int c = from; c < count; c++)
        {
            if(keys[order[c]] <= threshold)
                order[from + few++] = order[c];
            else
                spare[rest++] = order[c];
        }

        Array.Copy(spare, 0, order, from + few, rest);
        SortRange(keys, order, from, few);

        return from + few;
    }

    /// <summary>Sorts candidates by key, ties in the order they were made</summary>
    static void SortRange(double[] keys, int[] order, int start, int length)
    {
        if(length < 2) return;

        order.AsSpan(start, length).Sort(new ByKey(keys));
    }

    /// <summary>Orders candidates by key, ties in the order they were made; a structure, so the sort inlines it</summary>
    readonly struct ByKey(double[] keys) : IComparer<int>
    {
        public int Compare(int x, int y)
        {
            int c = keys[x].CompareTo(keys[y]);

            return c != 0 ? c : x.CompareTo(y);
        }
    }

    /// <summary>
    ///     Scores the lanes of a survivor: for each, the predicted time of the transition, its residual and the log
    ///     density of it, four lanes at a time where the processor can
    /// </summary>
    void ScoreLanes(double[] correction, double[] mul, double[] inv, double[] logs, double ideal, double period,
                    double time, double[] pred, double[] residual, double[] lp)
    {
        int j = 0;

        if(Vector256.IsHardwareAccelerated)
        {
            Vector256<double> vIdeal  = Vector256.Create(ideal);
            Vector256<double> vPeriod = Vector256.Create(period);
            Vector256<double> vTime   = Vector256.Create(time);
            Vector256<double> vAlpha  = Vector256.Create(_alpha);

            for(; j + 4 <= pred.Length; j += 4)
            {
                Vector256<double> p = vIdeal - vAlpha * Vector256.Create(correction, j) +
                                      Vector256.Create(mul, j) * vPeriod;

                Vector256<double> r = vTime - p;

                p.CopyTo(pred, j);
                r.CopyTo(residual, j);
                LogPdf(r, Vector256.Create(inv, j), Vector256.Create(logs, j)).CopyTo(lp, j);
            }
        }

        for(; j < pred.Length; j++)
        {
            pred[j]     = ideal - _alpha * correction[j] + mul[j] * period;
            residual[j] = time  - pred[j];
            lp[j]       = LogPdfInverse(residual[j], inv[j], logs[j]);
        }
    }

    /// <summary>Log densities of the previous transition's residual, corrected for each class and not</summary>
    static void ScoreAdjustments(double[] residuals, double[] lp, double inverseScale, double logScale)
    {
        int j = 0;

        if(Vector256.IsHardwareAccelerated)
        {
            Vector256<double> vInv = Vector256.Create(inverseScale);
            Vector256<double> vLog = Vector256.Create(logScale);

            for(; j + 4 <= residuals.Length; j += 4)
                LogPdf(Vector256.Create(residuals, j), vInv, vLog).CopyTo(lp, j);
        }

        for(; j < residuals.Length; j++) lp[j] = LogPdfInverse(residuals[j], inverseScale, logScale);
    }

    /// <summary>Log density of the timing noise, four at a time</summary>
    static Vector256<double> LogPdf(Vector256<double> x, Vector256<double> inverseScale, Vector256<double> logScale)
    {
        Vector256<double> z = x * inverseScale;

        return Vector256.Create(-0.5 * (NU + 1)) *
               Vector256.Log(Vector256<double>.One + z * z * Vector256.Create(1 / NU)) -
               logScale;
    }

    /// <summary>Log density of the timing noise, with the inverse of its scale and the log of it given</summary>
    static double LogPdfInverse(double x, double inverseScale, double logScale)
    {
        double z = x * inverseScale;

        return -0.5 * (NU + 1) * Math.Log(1 + z * z * (1 / NU)) - logScale;
    }

    /// <summary>Log density of the timing noise, with the log of its scale given</summary>
    static double LogPdf(double x, double scale, double logScale)
    {
        double z = x / scale;

        return -0.5 * (NU + 1) * Math.Log(1 + z * z / NU) - logScale;
    }

    /// <summary>What a decision did with an observed transition</summary>
    enum Kind : byte
    {
        /// <summary>A transition after a run of the code, or a violation of it</summary>
        Real,
        /// <summary>A transition after one that was lost: two runs</summary>
        Drop,
        /// <summary>Not a transition</summary>
        Spurious,
        /// <summary>A transition after a damaged stretch: any number of cells, timing restarted</summary>
        Resync
    }

    struct Survivor
    {
        public double Score;
        public double Ideal;
        public double Period;
        public int    PreviousClass;
        public double PreviousResidual;
        public int    Skips;
    }

    struct Candidate
    {
        public Survivor State;
        public int      Parent;
        public Kind     Kind;
        public int      First;
        public int      Second;
    }

    /// <summary>Decides the cells of a revolution</summary>
    /// <param name="intervals">Intervals, the first from the index, in nanoseconds</param>
    /// <returns>Cells per transition of the result: dropped transitions are put back, spurious ones taken out</returns>
    public int[] Detect(double[] intervals) => Detect(intervals, out _);

    /// <summary>Decides the cells of a revolution, with the interval of each transition of the result</summary>
    /// <param name="intervals">Intervals, the first from the index, in nanoseconds</param>
    /// <param name="aligned">
    ///     Interval of each transition of the result: a spurious transition's time joins the next interval, and a dropped
    ///     one is put back in proportion to the cells on each side
    /// </param>
    /// <returns>Cells per transition of the result</returns>
    public int[] Detect(double[] intervals, out double[] aligned) => Detect(intervals, intervals.Length, out aligned);

    /// <summary>Decides the cells of the first intervals of a revolution, from the index</summary>
    /// <param name="intervals">Intervals, the first from the index, in nanoseconds</param>
    /// <param name="length">Intervals decided</param>
    /// <param name="aligned">Interval of each transition of the result</param>
    /// <returns>Cells per transition of the result</returns>
    public int[] Detect(double[] intervals, int length, out double[] aligned) =>
        Detect(intervals, 0, length, -_cellTime / 2, _cellTime, _code.Classes.Length / 2, out aligned);

    /// <summary>
    ///     Decides the cells of a stretch of a revolution that starts at a transition, as when only a damaged field needs
    ///     it: the timing starts there, at the cell time measured just before it
    /// </summary>
    /// <param name="intervals">Intervals of the revolution, in nanoseconds</param>
    /// <param name="start">First interval of the stretch: the one after the transition it starts at</param>
    /// <param name="length">Intervals in the stretch</param>
    /// <param name="period">Cell time where the stretch starts, in nanoseconds</param>
    /// <param name="previousClass">Class of the interval before the stretch</param>
    /// <param name="aligned">Interval of each transition of the result</param>
    /// <returns>Cells per transition of the result</returns>
    public int[] Detect(double[] intervals, int start, int length, double period, int previousClass,
                        out double[] aligned) =>
        Detect(intervals, start, length, 0, period, previousClass, out aligned);

    int[] Detect(double[] intervals, int start, int n, double ideal, double period, int previousClass,
                 out double[] aligned)
    {
        double[] times = new double[n];
        double   t     = 0;

        for(int i = 0; i < n; i++)
        {
            t        += intervals[start + i];
            times[i] =  t;
        }

        // Everything the loop would look up for each candidate, once
        int[]  allRuns  = _code.Classes.Concat(_code.Violations).ToArray();
        bool[] legal    = allRuns.Select(k => Array.IndexOf(_code.Classes, k) >= 0).ToArray();
        int[]  runClass = allRuns.Select(_code.ClassOf).ToArray();
        int[]  dropA    = _drops.Select(static d => d.first).ToArray();
        int[]  dropB    = _drops.Select(static d => d.second).ToArray();
        int[]  dropClsA = dropA.Select(_code.ClassOf).ToArray();
        int[]  dropClsB = dropB.Select(_code.ClassOf).ToArray();
        int[]  resyncClass = Enumerable.Range(0, 256).Select(_code.ClassOf).ToArray();
        int    classes  = _shift.GetLength(1);

        double logSigma     = Math.Log(_sigma);
        double dropScale    = _sigma * 1.5;
        double logDropScale = Math.Log(dropScale);

        // The candidates of a survivor that are scored alike, side by side, to be scored four at a time: the runs of the
        // code, then the pairs of runs of a dropped transition. Per lane: the cells it adds, the scale of its noise, and
        // for each class of the previous transition, the shift it corrects.
        int      runs  = allRuns.Length;
        int      lanes = (runs + dropA.Length + 3) & ~3;
        double[] mul   = new double[lanes];
        double[] inv   = new double[lanes];
        double[] logs  = new double[lanes];
        double[][] corrections = new double[classes][];

        for(int lane = 0; lane < lanes; lane++)
        {
            bool run  = lane < runs;
            bool drop = lane >= runs && lane < runs + dropA.Length;

            mul[lane]  = run ? allRuns[lane] : drop ? dropA[lane - runs] + dropB[lane - runs] : 1;
            inv[lane]  = 1 / (run || !drop ? _sigma : dropScale);
            logs[lane] = run || !drop ? logSigma : logDropScale;
        }

        for(int c = 0; c < classes; c++)
        {
            corrections[c] = new double[lanes];

            for(int lane = 0; lane < runs + dropA.Length; lane++)
                corrections[c][lane] = _shift[c, lane < runs ? runClass[lane] : dropClsA[lane - runs]];
        }

        double[] lanePred = new double[lanes];
        double[] laneR    = new double[lanes];
        double[] laneLp   = new double[lanes];

        // The previous transition's residual corrected for each class, and not corrected, scored alike too
        int      adjustLanes = (classes + 1 + 3) & ~3;
        double[] adjustIn    = new double[adjustLanes];
        double[] adjustLp    = new double[adjustLanes];

        int perSurvivor = allRuns.Length + _drops.Length + 2;

        Survivor[]  beam       = new Survivor[_beam];
        Survivor[]  next       = new Survivor[_beam];
        Candidate[] candidates = new Candidate[_beam * perSurvivor];
        double[]    keys       = new double[candidates.Length];
        double[]    scratch    = new double[candidates.Length];
        int[]       spare      = new int[candidates.Length];
        int[]       order      = new int[candidates.Length];
        double[]    adjust     = new double[classes];
        long[]      seen       = new long[candidates.Length];

        // Decisions of every step, flat: the survivor each came from and what it did
        int[]  traceParent = new int[n * _beam];
        Kind[] traceKind   = new Kind[n * _beam];
        byte[] traceFirst  = new byte[n * _beam];
        byte[] traceSecond = new byte[n * _beam];

        beam[0] = new Survivor
        {
            Ideal         = ideal,
            Period        = period,
            PreviousClass = previousClass
        };

        int    beamCount = 1;
        double minPeriod = _cellTime * 0.97;
        double maxPeriod = _cellTime * 1.03;

        for(int i = 0; i < n; i++)
        {
            double ti         = times[i];
            int    count      = 0;
            int    bestResync = -1;

            for(int s = 0; s < beamCount; s++)
            {
                Survivor sv = beam[s];

                // The correction of the previous transition's shift depends only on the class of this one
                for(int c = 0; c < classes; c++) adjustIn[c] = sv.PreviousResidual - _shift[sv.PreviousClass, c];

                adjustIn[classes] = sv.PreviousResidual;
                ScoreAdjustments(adjustIn, adjustLp, 1 / _sigma, logSigma);

                for(int c = 0; c < classes; c++) adjust[c] = adjustLp[c] - adjustLp[classes];

                ScoreLanes(corrections[sv.PreviousClass], mul, inv, logs, sv.Ideal, sv.Period, ti, lanePred, laneR,
                           laneLp);

                for(int x = 0; x < runs; x++)
                {
                    int    k   = allRuns[x];
                    int    cls = runClass[x];
                    double r   = laneR[x];

                    candidates[count++] = new Candidate
                    {
                        State = new Survivor
                        {
                            Score            = sv.Score + adjust[cls] + (legal[x] ? _lpReal : _lpViolation) + laneLp[x],
                            Ideal            = lanePred[x] + _alpha * r,
                            Period           = Math.Clamp(sv.Period + _beta * r / k, minPeriod, maxPeriod),
                            PreviousClass    = cls,
                            PreviousResidual = r
                        },
                        Parent = s,
                        Kind   = Kind.Real,
                        First  = k
                    };
                }

                for(int x = 0; x < dropA.Length; x++)
                {
                    int    clsA = dropClsA[x];
                    double r    = laneR[runs + x];

                    candidates[count++] = new Candidate
                    {
                        State = new Survivor
                        {
                            Score            = sv.Score + adjust[clsA] + _lpDrop + laneLp[runs + x],
                            Ideal            = lanePred[runs + x] + _alpha * r,
                            Period           = sv.Period,
                            PreviousClass    = dropClsB[x],
                            PreviousResidual = r
                        },
                        Parent = s,
                        Kind   = Kind.Drop,
                        First  = dropA[x],
                        Second = dropB[x]
                    };
                }

                int cells = Math.Clamp((int)Math.Round((ti - sv.Ideal) / sv.Period), 1, 255);

                candidates[count++] = new Candidate
                {
                    State = new Survivor
                    {
                        Score         = sv.Score + _lpResync,
                        Ideal         = ti,
                        Period        = sv.Period,
                        PreviousClass = resyncClass[cells]
                    },
                    Parent = s,
                    Kind   = Kind.Resync,
                    First  = cells
                };

                if(bestResync < 0 || candidates[count - 1].State.Score > candidates[bestResync].State.Score)
                    bestResync = count - 1;

                // At most two transitions in a row are spurious
                if(sv.Skips >= 2) continue;

                Survivor skipped = sv;
                skipped.Score += _lpSpur;
                skipped.Skips++;

                candidates[count++] = new Candidate
                {
                    State  = skipped,
                    Parent = s,
                    Kind   = Kind.Spurious
                };
            }

            // Keep the best of each distinct state (phase to a tenth of a cell, last class, kind), then the best of
            // those; and one resync, so a damaged stretch can always be left behind. Ties keep the order the candidates
            // were made in, so the result does not depend on the sort.
            for(int c = 0; c < count; c++) keys[c] = -candidates[c].State.Score;

            // Only the best few candidates are ever looked at: they are found in linear time and only they are sorted.
            // Whatever comes after them scores no better, so going on with the next few, if the beam is not full yet,
            // is the order a full sort gives. On noisy flux, where most candidates are repeats, a few more are needed.
            for(int c = 0; c < count; c++) order[c] = c;

            int head = NextFew(keys, order, 0, count, scratch, spare);

            int seenCount = 0;

            int  nextCount = 0;
            int  resync    = -1;
            int  at        = i * _beam;
            bool sortedAll = head == count;
            bool done      = false;

            for(int o = 0; o < count && !done; o++)
            {
                if(o == head && !sortedAll)
                {
                    // The beam is not full with the best few, or has no resync yet: a full beam only waits for the
                    // first resync, which is the best of them all
                    if(nextCount == _beam && resync >= 0) break;

                    if(nextCount == _beam && resync < 0)
                    {
                        if(bestResync >= 0 && !double.IsNegativeInfinity(candidates[bestResync].State.Score))
                        {
                            Place(ref candidates[bestResync], nextCount - 1);
                            resync = nextCount - 1;
                        }

                        break;
                    }

                    head      = NextFew(keys, order, head, count, scratch, spare);
                    sortedAll = head == count;
                }

                ref Candidate cand = ref candidates[order[o]];

                if(double.IsNegativeInfinity(cand.State.Score)) continue;

                long phase = (long)Math.Round((cand.State.Ideal - ti) / (0.1 * _cellTime));
                long key   = ((phase + 100_000) * 16 + cand.State.PreviousClass) * 4 + (int)cand.Kind;

                // A few dozen at most: a vectorised scan is faster than hashing
                if(seen.AsSpan(0, seenCount).Contains(key)) continue;

                seen[seenCount++] = key;

                if(nextCount < _beam)
                {
                    if(cand.Kind == Kind.Resync && resync < 0) resync = nextCount;

                    Place(ref cand, nextCount++);
                }
                else if(resync < 0 && cand.Kind == Kind.Resync)
                {
                    // A full beam with no resync: the best resync takes the last place, and nothing comes in after it
                    resync = nextCount - 1;
                    Place(ref cand, resync);
                    done = true;
                }
                else if(resync >= 0)
                    done = true;
            }

            void Place(ref Candidate cand, int slot)
            {
                next[slot]             = cand.State;
                traceParent[at + slot] = cand.Parent;
                traceKind[at + slot]   = cand.Kind;
                traceFirst[at + slot]  = (byte)cand.First;
                traceSecond[at + slot] = (byte)cand.Second;
            }

            double best = double.NegativeInfinity;

            for(int s = 0; s < nextCount; s++)
                if(next[s].Score > best)
                    best = next[s].Score;

            for(int s = 0; s < nextCount; s++) next[s].Score -= best;

            (beam, next) = (next, beam);
            beamCount    = nextCount;
        }

        // Back from the most likely sequence
        int    j   = 0;
        double top = double.NegativeInfinity;

        for(int s = 0; s < beamCount; s++)
        {
            if(beam[s].Score <= top) continue;

            top = beam[s].Score;
            j   = s;
        }

        List<int>    counts = new(n + 16);
        List<double> when   = new(n + 16);

        for(int i = n - 1; i >= 0; i--)
        {
            int  at     = i * _beam + j;
            int  first  = traceFirst[at];
            int  second = traceSecond[at];

            switch(traceKind[at])
            {
                case Kind.Real:
                case Kind.Resync:
                    counts.Add(first);
                    when.Add(times[i]);

                    break;
                case Kind.Drop:
                    counts.Add(second);
                    when.Add(times[i]);
                    counts.Add(first);
                    when.Add(double.NaN);

                    break;
            }

            j = traceParent[at];
        }

        counts.Reverse();
        when.Reverse();

        // Times of the transitions put back, in proportion to the cells on each side
        aligned = new double[counts.Count];
        double last = 0;

        for(int x = 0; x < counts.Count; x++)
        {
            double time = when[x];

            if(double.IsNaN(time))
            {
                double nextTime = x + 1 < when.Count ? when[x + 1] : last;
                int    nextCells = x + 1 < counts.Count ? counts[x + 1] : counts[x];
                time = last + (nextTime - last) * counts[x] / (counts[x] + nextCells);
            }

            aligned[x] = time - last;
            last       = time;
        }

        return counts.ToArray();
    }
}