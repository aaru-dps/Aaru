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
        double[] sorted = values.Order().ToArray();

        if(sorted.Length == 0) return 0;

        int mid = sorted.Length / 2;

        return sorted.Length % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2;
    }

    double LogPdf(double x, double scale)
    {
        double z = x / scale;

        return -0.5 * (NU + 1) * Math.Log(1 + z * z / NU) - Math.Log(scale);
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
    public int[] Detect(double[] intervals, out double[] aligned)
    {
        int n = intervals.Length;

        double[] times = new double[n];
        double   t     = 0;

        for(int i = 0; i < n; i++)
        {
            t        += intervals[i];
            times[i] =  t;
        }

        int[] allRuns = _code.Classes.Concat(_code.Violations).ToArray();

        List<Survivor> beam =
        [
            new()
            {
                Ideal         = -_cellTime / 2,
                Period        = _cellTime,
                PreviousClass = _code.Classes.Length / 2
            }
        ];

        List<(int parent, Kind kind, int first, int second)[]> trace = new(n);
        List<Candidate> candidates = new(beam.Count * (allRuns.Length + _drops.Length + 2));
        double          minPeriod  = _cellTime * 0.97;
        double          maxPeriod  = _cellTime * 1.03;

        for(int i = 0; i < n; i++)
        {
            double ti = times[i];
            candidates.Clear();

            for(int s = 0; s < beam.Count; s++)
            {
                Survivor sv = beam[s];

                foreach(int k in allRuns)
                {
                    bool   legal = Array.IndexOf(_code.Classes, k) >= 0;
                    int    cls   = _code.ClassOf(k);
                    double corr  = _shift[sv.PreviousClass, cls];
                    double adj   = LogPdf(sv.PreviousResidual - corr, _sigma) - LogPdf(sv.PreviousResidual, _sigma);
                    double pred  = sv.Ideal - _alpha * corr + k * sv.Period;
                    double r     = ti - pred;

                    candidates.Add(new Candidate
                    {
                        State = new Survivor
                        {
                            Score            = sv.Score + adj + (legal ? _lpReal : _lpViolation) + LogPdf(r, _sigma),
                            Ideal            = pred + _alpha * r,
                            Period           = Math.Clamp(sv.Period + _beta * r / k, minPeriod, maxPeriod),
                            PreviousClass    = cls,
                            PreviousResidual = r
                        },
                        Parent = s,
                        Kind   = Kind.Real,
                        First  = k
                    });
                }

                foreach((int a, int b) in _drops)
                {
                    int    clsA = _code.ClassOf(a);
                    double corr = _shift[sv.PreviousClass, clsA];
                    double adj  = LogPdf(sv.PreviousResidual - corr, _sigma) - LogPdf(sv.PreviousResidual, _sigma);
                    double pred = sv.Ideal - _alpha * corr + (a + b) * sv.Period;
                    double r    = ti - pred;

                    candidates.Add(new Candidate
                    {
                        State = new Survivor
                        {
                            Score            = sv.Score + adj + _lpDrop + LogPdf(r, _sigma * 1.5),
                            Ideal            = pred + _alpha * r,
                            Period           = sv.Period,
                            PreviousClass    = _code.ClassOf(b),
                            PreviousResidual = r
                        },
                        Parent = s,
                        Kind   = Kind.Drop,
                        First  = a,
                        Second = b
                    });
                }

                int cells = Math.Clamp((int)Math.Round((ti - sv.Ideal) / sv.Period), 1, 255);

                candidates.Add(new Candidate
                {
                    State = new Survivor
                    {
                        Score         = sv.Score + _lpResync,
                        Ideal         = ti,
                        Period        = sv.Period,
                        PreviousClass = _code.ClassOf(cells)
                    },
                    Parent = s,
                    Kind   = Kind.Resync,
                    First  = cells
                });

                // At most two transitions in a row are spurious
                if(sv.Skips < 2)
                {
                    Survivor skipped = sv;
                    skipped.Score += _lpSpur;
                    skipped.Skips++;

                    candidates.Add(new Candidate
                    {
                        State  = skipped,
                        Parent = s,
                        Kind   = Kind.Spurious
                    });
                }
            }

            // Keep the best of each distinct state (phase to a tenth of a cell, last class, kind), then the best of
            // those; and one resync, so a damaged stretch can always be left behind
            candidates.Sort(static (x, y) => y.State.Score.CompareTo(x.State.Score));

            HashSet<long>                                     seen     = [];
            List<Survivor>                                    next     = new(_beam);
            List<(int parent, Kind kind, int first, int second)> decision = new(_beam);
            int                                               resync   = -1;

            for(int c = 0; c < candidates.Count; c++)
            {
                Candidate cand = candidates[c];

                if(double.IsNegativeInfinity(cand.State.Score)) continue;

                long phase = (long)Math.Round((cand.State.Ideal - ti) / (0.1 * _cellTime));
                long key   = ((phase + 100_000) * 16 + cand.State.PreviousClass) * 4 + (int)cand.Kind;

                if(!seen.Add(key)) continue;

                if(next.Count < _beam)
                {
                    next.Add(cand.State);
                    decision.Add((cand.Parent, cand.Kind, cand.First, cand.Second));

                    if(cand.Kind == Kind.Resync && resync < 0) resync = next.Count - 1;
                }
                else if(resync < 0 && cand.Kind == Kind.Resync)
                {
                    next[^1]     = cand.State;
                    decision[^1] = (cand.Parent, cand.Kind, cand.First, cand.Second);
                    resync       = next.Count - 1;

                    break;
                }
                else if(resync >= 0)
                    break;
            }

            double best = next.Max(static x => x.Score);

            for(int s = 0; s < next.Count; s++)
            {
                Survivor x = next[s];
                x.Score -= best;
                next[s] =  x;
            }

            trace.Add(decision.ToArray());
            beam = next;
        }

        // Back from the most likely sequence
        int        j      = 0;
        double     top    = double.NegativeInfinity;

        for(int s = 0; s < beam.Count; s++)
        {
            if(beam[s].Score <= top) continue;

            top = beam[s].Score;
            j   = s;
        }

        List<int>    counts = new(n + 16);
        List<double> when   = new(n + 16);

        for(int i = n - 1; i >= 0; i--)
        {
            (int parent, Kind kind, int first, int second) = trace[i][j];

            switch(kind)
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

            j = parent;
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