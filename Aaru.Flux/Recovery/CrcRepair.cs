// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : CrcRepair.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Repairs fields that fail their check by the most likely cell errors.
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
///     Repairs a field that fails its check, using the check as a test of candidates. The dominant error of the
///     detectors is one transition decided a cell early or late: two neighbouring runs change, one by +1 and the other by
///     -1, and everything after keeps its place. Each such event gets a cost from the timing model (how much less likely
///     the flux is with it); candidates are tested in order of cost, single events first, then pairs of the cheapest.
/// </summary>
/// <remarks>
///     <para>
///         A check passes by chance: a CRC-16 passes one wrong field in 65536. A repair is only as good as how much
///         more likely the candidate that passed is than all the ones that could pass by chance. The risk reported is
///         p / (pi + p), with p the chance pass rate of the check and pi the share of the candidate in the probability
///         mass of the candidates tested, counted twice (as much mass is assumed to lie in patterns not tried).
///     </para>
///     <para>Recovery design §6; measured in §1.5, where three of four CRC passes on a damaged disk were wrong.</para>
/// </remarks>
public static class CrcRepair
{
    const double NU = 4.0;

    /// <summary>
    ///     How much more often repairs are wrong than their share says. Measured (calibration of 2026-12-13): about 2.2
    ///     times, from reads wrong in several places, which one move cannot fix and two may pass by chance. Applied, a
    ///     repair is kept at the default threshold only with a share of about 0.46 or more, where none were wrong.
    /// </summary>
    const double REPAIR_RISK_FACTOR = 3;

    /// <summary>
    ///     Mass of every candidate of up to two changes, relative to a cost: each single change, and each pair as the
    ///     product of its two, as their costs add. Tested or not: a candidate never tried could still be the right one.
    /// </summary>
    /// <param name="costs">Costs of every single change</param>
    /// <param name="reference">Cost the mass is relative to</param>
    /// <returns>The mass</returns>
    public static double AllMass(IEnumerable<double> costs, double reference)
    {
        double single = 0, squares = 0;

        foreach(double cost in costs)
        {
            double e = Math.Exp(-(cost - reference));
            single  += e;
            squares += e * e;
        }

        return single + Math.Exp(-Math.Max(reference, -300)) * (single * single - squares) / 2;
    }

    /// <summary>Chance that a wrong field passes a check of this strength</summary>
    public static double ChancePass(CheckStrength strength) => strength switch
                                                               {
                                                                   CheckStrength.Crc16 => 1.0 / 65536,
                                                                   CheckStrength.Xor32 => 1.0 / 65536,
                                                                   CheckStrength.Bits8 => 1.0 / 256,
                                                                   _                   => 1.0
                                                               };

    /// <summary>Cells from an index within which a candidate's cells are built again, as it may move the index</summary>
    const long NEAR_INDEX = 64;

    /// <summary>Tries to repair a field</summary>
    /// <param name="revolution">Revolution the field was read from</param>
    /// <param name="intervals">Intervals of the transitions of <paramref name="counts" />, in nanoseconds</param>
    /// <param name="counts">Cells per transition, as decided</param>
    /// <param name="cellTime">Nominal cell time, in nanoseconds</param>
    /// <param name="code">Code of the encoding</param>
    /// <param name="shift">Shift table, by class indexes</param>
    /// <param name="sigma">Noise scale, in nanoseconds</param>
    /// <param name="decoder">Decoder that reads and checks the field</param>
    /// <param name="field">The field, as read</param>
    /// <param name="timing">Intervals the counts' transitions are placed by, as for <see cref="Pll.ToStream" /></param>
    /// <param name="skipped">Cells before the stream the field was read from starts: those of the lead-in</param>
    /// <param name="maxSingles">Single events tested</param>
    /// <param name="pairsOf">Pairs tested among the cheapest events</param>
    /// <returns>Repaired bytes and the risk they are wrong, or <c>null</c> if no candidate passed or two passed with
    /// different bytes</returns>
    public static (byte[] bytes, double risk)? Repair(Revolution revolution, double[] intervals, int[] counts,
                                                      double cellTime, CellCode code, double[,] shift, double sigma,
                                                      IRecoverableDecoder decoder, RecoverableField field,
                                                      double[] timing, long skipped, int maxSingles = 96,
                                                      int pairsOf = 20)
    {
        int n = counts.Length;

        if(n < 8 || intervals.Length != n) return null;

        // Transitions that the field's cells span: from its mark to the end of its check
        long[] cumulative = new long[n];
        long   cells      = 0;

        for(int i = 0; i < n; i++)
        {
            cells         += counts[i];
            cumulative[i] =  cells;
        }

        long fromCell = skipped + field.DataCell - field.ByteCells;
        long toCell   = skipped + field.DataCell + (long)field.Bytes.Length * field.ByteCells;
        int  first    = Math.Max(2, LowerBound(cumulative, fromCell));
        int  last     = Math.Min(n - 4, LowerBound(cumulative, toCell) + 1);

        if(first >= last) return null;

        double[] period  = LocalPeriod(intervals, counts, 32);
        int      longest = code.Longest + 2;

        int Class(int k) => code.ClassOf(k);

        double Likelihood(int i, int k, int previous, int next)
        {
            double expected = k * period[i] + shift[Class(k), Class(next)] - shift[Class(previous), Class(k)];
            double z        = (intervals[i] - expected) / sigma;

            return -0.5 * (NU + 1) * Math.Log(1 + z * z / NU) - Math.Log(sigma);
        }

        // Likelihood of intervals i-1 .. i+2, given cells for i-2 .. i+3
        double Window(int i, int[] seq)
        {
            double sum = 0;

            for(int j = i - 1; j <= i + 2; j++) sum += Likelihood(j, seq[j - i + 2], seq[j - i + 1], seq[j - i + 3]);

            return sum;
        }

        List<(double cost, int at, int delta)> events = [];
        double                                 violation = Math.Log(1e3);

        for(int i = first; i < last; i++)
        {
            int[] seq = [counts[i - 2], counts[i - 1], counts[i], counts[i + 1], counts[i + 2], counts[i + 3]];

            foreach(int d in (int[])[1, -1])
            {
                int k1 = counts[i] + d;
                int k2 = counts[i + 1] - d;

                if(k1 < 1 || k2 < 1 || k1 > longest || k2 > longest) continue;

                int[] alt = (int[])seq.Clone();
                alt[2] = k1;
                alt[3] = k2;

                int illegal = (Array.IndexOf(code.Classes, k1) < 0 ? 1 : 0) + (Array.IndexOf(code.Classes, k2) < 0 ? 1 : 0);

                events.Add((Window(i, seq) - Window(i, alt) + illegal * violation, i, d));
            }
        }

        if(events.Count == 0) return null;

        events.Sort(static (x, y) => x.cost.CompareTo(y.cost));

        List<double>                  tested  = [];
        List<(double cost, byte[] b)> passing = [];

        // A candidate moves the transition between the two intervals it changes, by as many cells, and nothing else: the
        // cells are those of the read with that transition moved. Only near an index, whose place depends on the cells
        // of the intervals around it, are they built again.
        CellStream read = Pll.ToStream(counts, timing, revolution, cellTime);

        void Test(params (double cost, int at, int delta)[] candidate)
        {
            double cost = candidate.Sum(static e => e.cost);
            tested.Add(cost);

            byte[] bits = null;

            if(candidate.All(e => cumulative[e.at] - 1 - read.Skipped - Math.Abs(e.delta) > NEAR_INDEX &&
                                  cumulative[e.at] - 1 - read.Skipped + Math.Abs(e.delta) <
                                  read.Length - NEAR_INDEX))
            {
                bits = (byte[])read.Bits.Clone();

                foreach((double _, int at, int _) in candidate)
                {
                    long c = cumulative[at] - 1 - read.Skipped;
                    bits[c >> 3] &= (byte)~(0x80 >> (int)(c & 7));
                }

                foreach((double _, int at, int delta) in candidate)
                {
                    long c = cumulative[at] - 1 - read.Skipped + delta;
                    bits[c >> 3] |= (byte)(0x80 >> (int)(c & 7));
                }
            }

            CellStream stream = read;

            if(bits is null)
            {
                int[] trial = (int[])counts.Clone();

                foreach((double _, int at, int delta) in candidate)
                {
                    trial[at]     += delta;
                    trial[at + 1] -= delta;
                }

                stream = Pll.ToStream(trial, timing, revolution, cellTime);
                bits   = stream.Bits;
            }

            byte[] bytes = decoder.ReadField(bits, stream.Length, field, stream.Available);

            if(decoder.Verify(field, bytes)) passing.Add((cost, bytes));
        }

        foreach((double cost, int at, int delta) e in events.Take(maxSingles)) Test(e);

        if(passing.Count == 0)
        {
            List<(double cost, int at, int delta)> top = events.Take(pairsOf).ToList();

            for(int x = 0; x < top.Count; x++)
                for(int y = x + 1; y < top.Count; y++)
                    if(Math.Abs(top[x].at - top[y].at) >= 2)
                        Test(top[x], top[y]);
        }

        if(passing.Count == 0) return null;

        // Two different answers: no way to tell which is right
        if(passing.Select(static p => Convert.ToHexString(p.b)).Distinct().Count() > 1) return null;

        (double best, byte[] repaired) = passing.MinBy(static p => p.cost);

        double minimum = tested.Min();
        double mass    = 2 * tested.Sum(c => Math.Exp(-(c - minimum)));
        double share   = Math.Exp(-(best - minimum)) / mass;
        double chance  = ChancePass(decoder.Strength);

        return (repaired, Math.Min(1, REPAIR_RISK_FACTOR * chance / (share + chance)));
    }

    static int LowerBound(long[] sorted, long value)
    {
        int lo = 0;
        int hi = sorted.Length;

        while(lo < hi)
        {
            int mid = (lo + hi) / 2;

            if(sorted[mid] < value)
                lo = mid + 1;
            else
                hi = mid;
        }

        return lo;
    }

    /// <summary>Cell time around each transition: the mean of interval / cells over a window</summary>
    static double[] LocalPeriod(double[] intervals, int[] counts, int window)
    {
        int      n      = counts.Length;
        double[] prefix = new double[n + 1];

        for(int i = 0; i < n; i++) prefix[i + 1] = prefix[i] + intervals[i] / Math.Max(1, counts[i]);

        double[] period = new double[n];

        for(int i = 0; i < n; i++)
        {
            int lo = Math.Max(0, i - window);
            int hi = Math.Min(n, i + window + 1);
            period[i] = (prefix[hi] - prefix[lo]) / (hi - lo);
        }

        return period;
    }
}