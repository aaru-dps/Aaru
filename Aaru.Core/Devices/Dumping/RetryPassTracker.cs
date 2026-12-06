// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : RetryPassTracker.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decides which items to retry in each error retry pass and when to stop,
//     either a fixed number of passes or learning from what the passes recover.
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
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Aaru.Logging;

namespace Aaru.Core.Devices.Dumping;

/// <summary>Why the retry passes stopped</summary>
enum RetryStopReason
{
    /// <summary>Retrying has not stopped, or was stopped by the caller (e.g. aborted)</summary>
    None,
    /// <summary>Nothing is left to retry</summary>
    Exhausted,
    /// <summary>The passes to come are not expected to recover enough data to be worth doing</summary>
    NoProgress,
    /// <summary>What the next pass is expected to recover is not worth the drive time and wear it costs</summary>
    TooCostly,
    /// <summary>The fixed number of passes, or the automatic ceiling, was reached</summary>
    MaximumReached
}

/// <summary>What is known about the attempts made to converge a concealed audio sector with C2 pointers</summary>
struct C2AttemptHistory
{
    /// <summary>Attempts done</summary>
    public int    Attempts;
    /// <summary>Which of the last attempts confirmed new bytes, bit 0 is the last one</summary>
    public uint   RecentProgress;
    /// <summary>Attempts that confirmed new bytes</summary>
    public int    ProgressAttempts;
    /// <summary>Bytes confirmed so far</summary>
    public int    ConfirmedBytes;
    /// <summary>Bytes to confirm</summary>
    public int    TotalBytes;
    /// <summary>Milliseconds spent in the attempts</summary>
    public double TotalMs;

    /// <summary>Records an attempt</summary>
    /// <param name="confirmedBytes">Bytes confirmed after the attempt</param>
    /// <param name="durationMs">Milliseconds the attempt took</param>
    public void Record(int confirmedBytes, double durationMs)
    {
        bool progress = confirmedBytes > ConfirmedBytes;

        Attempts++;
        RecentProgress = RecentProgress << 1 | (progress ? 1u : 0u);

        if(progress) ProgressAttempts++;

        ConfirmedBytes =  confirmedBytes;
        TotalMs        += durationMs;
    }
}

/// <summary>
///     Decides which items to retry in each error retry pass and when to stop. With a fixed number of passes it retries
///     every item still bad, alternating direction, exactly that many times. Without one it learns as it goes: it
///     keeps, for each unit (a sector, or the ECC block it belongs to), how its attempts failed and how long they took,
///     and learns from every pass how likely each kind of unit is to come back. Units that are worth less than the rest
///     for their time are retried less often, never dropped, and retrying stops once the passes to come are expected to
///     recover less than half a sector, or once each sector they could recover would cost too much drive time.
/// </summary>
sealed class RetryPassTracker
{
    /// <summary>Default ceiling of automatic retry passes</summary>
    public const    ushort DEFAULT_MAX_PASSES   = Dump.DEFAULT_MAX_RETRY_PASSES;
    /// <summary>Minimum attempts per sector when converging concealed audio sectors with C2 pointers</summary>
    public const    int    C2_MIN_ATTEMPTS      = 8;
    /// <summary>Minimum automatic passes, one forward and one reverse, as many drives read differently on each</summary>
    public const    ushort ADAPTIVE_MIN_PASSES  = 2;
    /// <summary>Expected recovered sectors below which retrying is not worth another pass</summary>
    public const    double MIN_EXPECTED_SECTORS = 0.5;
    /// <summary>Passes the recovery rates are learnt from</summary>
    const           int    WINDOW               = 3;
    /// <summary>Weight, in attempts, given to what is expected of a kind of unit before seeing how it does</summary>
    const           double PRIOR_STRENGTH       = 10;
    /// <summary>Chance of recovering a unit whose drive answers keep changing, before seeing how they do</summary>
    const double VOLATILE_PRIOR = 0.1;
    /// <summary>Chance of recovering a unit next to a recovered one, before seeing how they do</summary>
    const double NEIGHBOUR_PRIOR = 0.25;
    /// <summary>Recoveries needed before telling one direction recovers more than the other</summary>
    const long DIRECTION_MIN_RECOVERIES = 10;
    /// <summary>Highest chance of recovering a unit in one attempt</summary>
    const           double MAX_PROBABILITY      = 0.95;
    /// <summary>Units, on each side, that count as neighbours of a recovered one</summary>
    const           ulong  NEIGHBOURHOOD        = 2;
    /// <summary>Longest interval between retries of a unit, odd so it alternates direction</summary>
    const           int    MAX_INTERVAL         = 17;
    /// <summary>Attempts of a concealed audio sector the C2 progress is measured over</summary>
    const           int    C2_WINDOW            = 8;
    /// <summary>Chance of an attempt confirming new bytes below which C2 convergence stops</summary>
    const           double C2_MIN_PROGRESS      = 0.1;
    const           string MODULE_NAME          = "Media dumping";
    static readonly int    CLASSES              = Enum.GetValues<RetryUnitClass>().Length;

    readonly ushort?                                              _fixedPasses;
    readonly long                                                 _initialStillBad;
    readonly ushort                                               _maxPasses;
    readonly ushort                                               _minutesPerSector;
    readonly Dictionary<ulong, (RetryOutcome Outcome, double Ms)> _records            = [];
    readonly long[]                                               _directionAttempts  = new long[2];
    readonly long[]                                               _directionSuccesses = new long[2];
    readonly SortedSet<ulong>                                     _pending;
    readonly Dictionary<ulong, RetryUnitState>                    _units = [];
    readonly uint                                                 _unitSize;
    readonly Queue<PassStatistics>                                _window = new();
    long                                                          _attemptsBefore;
    long                                                          _recoveredItems;
    double                                                        _timedMs;
    long                                                          _timedItems;
    long                                                          _unitSuccesses;
    Dictionary<ulong, (RetryUnitClass Class, bool Neighbour)>     _scheduledClasses = [];

    /// <summary>Initializes the tracker for a retry loop</summary>
    /// <param name="fixedPasses">Number of passes to do, or <c>null</c> to decide automatically</param>
    /// <param name="maxPasses">Ceiling of passes when deciding automatically, raised to the minimum when below it</param>
    /// <param name="minutesPerSector">
    ///     Most minutes of drive time worth spending to recover a sector when deciding automatically, 0 to not
    ///     consider drive time
    /// </param>
    /// <param name="unitSize">Items the drive reads and corrects together, as the sectors of an ECC block</param>
    /// <param name="items">Items to retry</param>
    /// <param name="startReverse">Do the first pass in reverse</param>
    public RetryPassTracker(ushort?            fixedPasses, ushort maxPasses, ushort minutesPerSector, uint unitSize,
                            IEnumerable<ulong> items,       bool   startReverse = false)
    {
        _fixedPasses      = fixedPasses;
        _maxPasses        = Math.Max(maxPasses, ADAPTIVE_MIN_PASSES);
        _minutesPerSector = minutesPerSector;
        _unitSize         = Math.Max(unitSize, 1);
        _pending          = [.. items];
        _initialStillBad  = _pending.Count;
        Forward           = !startReverse;
        Pass              = 1;

        foreach(ulong unit in _pending.Select(UnitOf).Distinct())
            _units[unit] = new RetryUnitState
            {
                Interval = 1
            };

        Schedule(_units.Keys);
        UpdateProgressMaximum();
    }

    /// <summary>If the passes are decided automatically</summary>
    public bool Adaptive => _fixedPasses is null;

    /// <summary>Current pass, starting at 1</summary>
    public int Pass { get; private set; }

    /// <summary>If the current pass goes forward</summary>
    public bool Forward { get; private set; }

    /// <summary>Items to retry in the current pass, in the order to retry them</summary>
    public ulong[] PassItems { get; private set; } = [];

    /// <summary>Maximum of the progress</summary>
    public long ProgressMaximum { get; private set; }

    /// <summary>Why retrying stopped</summary>
    public RetryStopReason StopReason { get; private set; }

    /// <summary>Ceiling of passes when deciding automatically</summary>
    public ushort MaxPasses => _maxPasses;

    /// <summary>Most minutes of drive time worth spending to recover a sector, 0 if not considered</summary>
    public ushort MinutesPerSectorLimit => _minutesPerSector;

    /// <summary>Sectors a pass over every unit still bad is expected to recover, from the last decision</summary>
    public double ExpectedSectors { get; private set; }

    /// <summary>
    ///     Minutes of drive time each sector the next pass is expected to recover would cost, from the last decision,
    ///     negative if unknown
    /// </summary>
    public double MinutesPerExpectedSector { get; private set; } = -1;

    /// <summary>Items still bad that are left out of the current pass, to be retried in a later one</summary>
    public int BackedOffItems { get; private set; }

    /// <summary>Items still bad</summary>
    public int StillBad => _pending.Count;

    /// <summary>Computes the current progress of the retry passes</summary>
    /// <param name="index">Index of the item being retried in the current pass, starting at 0</param>
    /// <param name="stillBad">Number of items to retry still bad</param>
    /// <returns>Current progress, between 0 and <see cref="ProgressMaximum" /></returns>
    public long ProgressCurrent(int index, long stillBad)
    {
        if(!Adaptive)
            return Dump.RetryProgressCurrent(ProgressMaximum,
                                             _fixedPasses ?? 0,
                                             Pass,
                                             index,
                                             PassItems.Length,
                                             (int)Math.Min(stillBad, int.MaxValue));

        return Math.Clamp(_attemptsBefore + index, 0, ProgressMaximum);
    }

    /// <summary>Records why retrying an item in the current pass failed and how long it took</summary>
    /// <param name="item">Item retried</param>
    /// <param name="outcome">Outcome of the attempt, ignored if the item is no longer bad when the pass ends</param>
    /// <param name="durationMs">Milliseconds the attempt took</param>
    public void Record(ulong item, RetryOutcome outcome, double durationMs)
    {
        if(_records.TryGetValue(item, out (RetryOutcome Outcome, double Ms) previous)) durationMs += previous.Ms;

        _records[item] = (outcome, Math.Max(durationMs, 0));
    }

    /// <summary>Learns from the pass just finished and decides whether to do another one</summary>
    /// <param name="stillBad">Items to retry still bad after the pass</param>
    /// <returns>
    ///     <c>true</c> to do another pass, in which case <see cref="Pass" />, <see cref="Forward" /> and
    ///     <see cref="PassItems" /> describe it
    /// </returns>
    public bool NextPass(IEnumerable<ulong> stillBad)
    {
        HashSet<ulong> bad       = [.. stillBad];
        int            attempted = PassItems.Length;

        Dictionary<ulong, int> recoveredPerUnit = [];

        foreach(ulong item in PassItems.Where(item => !bad.Contains(item)))
        {
            ulong unit = UnitOf(item);
            recoveredPerUnit[unit] = recoveredPerUnit.GetValueOrDefault(unit) + 1;
        }

        Learn(recoveredPerUnit);

        // The caller is the authority on what is still bad, items may also come and go outside the pass
        _pending.Clear();
        _pending.UnionWith(bad);

        foreach(ulong unit in _units.Keys.ToArray().Where(unit => !HasPending(unit))) _units.Remove(unit);

        foreach(ulong unit in _pending.Select(UnitOf).Where(unit => !_units.ContainsKey(unit)).Distinct().ToArray())
            _units[unit] = new RetryUnitState
            {
                Interval = 1
            };

        MarkNeighbours(recoveredPerUnit.Keys);

        _attemptsBefore += attempted;
        _records.Clear();

        StopReason = Decide(out List<ulong> nextUnits);

        AaruLogging.Debug(MODULE_NAME,
                          "Retry pass {0} ({1}): attempted {2}, recovered {3}, still bad {4}, expected {5:0.###} " +
                          "sectors, {6:0.##} min/sector, next pass {7} items, {8} backed off, decision {9}",
                          Pass,
                          Forward ? "forward" : "reverse",
                          attempted,
                          recoveredPerUnit.Values.Sum(),
                          _pending.Count,
                          ExpectedSectors,
                          MinutesPerExpectedSector,
                          nextUnits?.Sum(PendingCount) ?? 0,
                          BackedOffItems,
                          StopReason == RetryStopReason.None ? "continue" : StopReason.ToString());

        if(StopReason != RetryStopReason.None) return false;

        Pass++;
        Forward = !Forward;
        Schedule(nextUnits);
        UpdateProgressMaximum();

        return true;
    }

    /// <summary>Updates what is known of each unit, and the recovery rates, from the pass just finished</summary>
    void Learn(Dictionary<ulong, int> recoveredPerUnit)
    {
        PassStatistics stats     = new(CLASSES);
        int direction = Forward ? 0 : 1;

        foreach(IGrouping<ulong, ulong> group in PassItems.GroupBy(UnitOf))
        {
            ulong unit = group.Key;

            if(!_units.TryGetValue(unit, out RetryUnitState state)) continue;

            bool success = recoveredPerUnit.TryGetValue(unit, out int recovered);

            (RetryUnitClass unitClass, bool neighbour) =
                _scheduledClasses.GetValueOrDefault(unit, (RetryUnitClass.Normal, false));

            stats.Add(unitClass, neighbour, success);
            _directionAttempts[direction]++;

            if(success)
            {
                _directionSuccesses[direction]++;
                _unitSuccesses++;
                _recoveredItems += recovered;
            }

            RetryOutcome outcome = success ? RetryOutcome.Good : RetryOutcome.None;

            foreach(ulong item in group)
            {
                if(!_records.TryGetValue(item, out (RetryOutcome Outcome, double Ms) record)) continue;

                if(record.Ms > 0)
                {
                    state.TotalMs += record.Ms;
                    state.TimedItems++;
                    _timedMs += record.Ms;
                    _timedItems++;
                }

                if(!success && Priority(record.Outcome) > Priority(outcome)) outcome = record.Outcome;
            }

            if(outcome == RetryOutcome.None) outcome = RetryOutcome.Other;

            if(outcome == state.LastOutcome && outcome != RetryOutcome.Good)
                state.SameOutcomeStreak++;
            else
            {
                if(state.LastOutcome != RetryOutcome.None) state.OutcomeChanges++;

                state.SameOutcomeStreak = outcome == RetryOutcome.Good ? 0 : 1;
            }

            if(outcome == RetryOutcome.Partial) state.PartialCount++;

            state.TimeoutStreak = outcome == RetryOutcome.Timeout ? state.TimeoutStreak + 1 : 0;
            state.LastOutcome   = outcome;
            state.Attempts++;
            state.LastPass = Pass;

            if(Forward)
                state.ForwardAttempts++;
            else
                state.ReverseAttempts++;

            _units[unit] = state;
        }

        _window.Enqueue(stats);

        while(_window.Count > WINDOW) _window.Dequeue();
    }

    /// <summary>Decides whether to do another pass, and with which units</summary>
    RetryStopReason Decide(out List<ulong> nextUnits)
    {
        nextUnits = null;

        if(_pending.Count == 0) return RetryStopReason.Exhausted;

        int  nextPass    = Pass + 1;
        bool nextForward = !Forward;

        if(!Adaptive)
        {
            nextUnits      = [.. _units.Keys];
            BackedOffItems = 0;

            return Pass >= _fixedPasses ? RetryStopReason.MaximumReached : RetryStopReason.None;
        }

        double rate              = WindowRate();
        double sectorsPerUnit    = _unitSuccesses > 0 ? (double)_recoveredItems / _unitSuccesses : _unitSize;
        double globalItemMs      = _timedItems    > 0 ? _timedMs                / _timedItems : 0;
        double referenceItemCost = globalItemMs   > 0 ? globalItemMs : 1;
        double expectedRound     = 0;
        double expectedNext      = 0;
        double nextMs            = 0;

        nextUnits = [];

        foreach(ulong unit in _units.Keys.ToArray())
        {
            RetryUnitState state       = _units[unit];
            int            pending     = PendingCount(unit);
            double         probability = Probability(state, nextForward, rate);
            double         sectors     = probability * Math.Min(sectorsPerUnit, pending);
            double         itemMs      = state.MeanItemMs >= 0 ? state.MeanItemMs : globalItemMs;

            expectedRound += sectors;

            // Units worth less than the average for the drive time they take are retried less often
            double efficiency = probability / Math.Max(itemMs > 0 ? itemMs : referenceItemCost, 1e-9);
            double reference  = rate        / referenceItemCost;
            state.Interval = state.NeighbourRecovered ? 1 : IntervalFor(reference / Math.Max(efficiency, 1e-12));
            _units[unit]   = state;

            bool missingDirection = nextForward ? state.ForwardAttempts == 0 : state.ReverseAttempts == 0;

            if(!missingDirection && state.LastPass + state.Interval > nextPass) continue;

            nextUnits.Add(unit);
            expectedNext += sectors;
            nextMs       += itemMs * pending;
        }

        // Nobody is due yet, bring forward those due soonest rather than wasting passes
        if(nextUnits.Count == 0)
        {
            int soonest = _units.Values.Min(static s => s.LastPass + s.Interval);

            nextUnits =
            [
                .. _units.Where(u => u.Value.LastPass + u.Value.Interval == soonest).Select(static u => u.Key)
            ];

            foreach(ulong unit in nextUnits)
            {
                RetryUnitState state  = _units[unit];
                double         itemMs = state.MeanItemMs >= 0 ? state.MeanItemMs : globalItemMs;

                expectedNext += Probability(state, nextForward, rate) * Math.Min(sectorsPerUnit, PendingCount(unit));
                nextMs       += itemMs                                * PendingCount(unit);
            }
        }

        BackedOffItems           = _pending.Count - nextUnits.Sum(PendingCount);
        ExpectedSectors          = expectedRound;
        MinutesPerExpectedSector = nextMs > 0 && expectedNext > 0 ? nextMs / 60000.0 / expectedNext : -1;

        if(Pass >= _maxPasses) return RetryStopReason.MaximumReached;

        // One pass in each direction is always done
        if(Pass < ADAPTIVE_MIN_PASSES) return RetryStopReason.None;

        if(expectedRound < MIN_EXPECTED_SECTORS) return RetryStopReason.NoProgress;

        if(_minutesPerSector > 0 && MinutesPerExpectedSector > _minutesPerSector) return RetryStopReason.TooCostly;

        return RetryStopReason.None;
    }

    /// <summary>Chance of recovering a unit in its next attempt, learnt from the recent passes</summary>
    /// <param name="state">What is known of the unit</param>
    /// <param name="forward">If the next attempt goes forward</param>
    /// <param name="rate">Recovery rate of the recent passes</param>
    double Probability(RetryUnitState state, bool forward, double rate)
    {
        RetryUnitClass unitClass = state.Class;

        // What is expected of each kind of unit, before seeing how they do on this medium. A drive that answers
        // differently each time, or returns partial data, is close to reading the unit, however little the rest of the
        // medium recovers
        double prior = unitClass switch
                       {
                           RetryUnitClass.Volatile       => Math.Max(rate * 2, VOLATILE_PRIOR),
                           RetryUnitClass.ConsistentHard => rate * 0.25,
                           RetryUnitClass.Timeouts       => rate * 0.5,
                           _                             => rate
                       };

        long classAttempts = 0, classSuccesses = 0, cellAttempts = 0, cellSuccesses = 0;

        foreach(PassStatistics stats in _window)
        {
            for(var n = 0; n < 2; n++)
            {
                classAttempts  += stats.Attempts[(int)unitClass, n];
                classSuccesses += stats.Successes[(int)unitClass, n];
            }

            int cell = state.NeighbourRecovered ? 1 : 0;
            cellAttempts  += stats.Attempts[(int)unitClass, cell];
            cellSuccesses += stats.Successes[(int)unitClass, cell];
        }

        double classRate = Shrink(classSuccesses, classAttempts, prior);

        // Damage clusters, so a unit next to a recovered one is expected to come back more easily
        double probability = state.NeighbourRecovered
                                 ? Shrink(cellSuccesses,
                                          cellAttempts,
                                          Math.Min(Math.Max(classRate * 2, NEIGHBOUR_PRIOR), MAX_PROBABILITY))
                                 : classRate;

        // Some drives recover more in one direction than in the other
        long allAttempts  = _directionAttempts[0]  + _directionAttempts[1];
        long allSuccesses = _directionSuccesses[0] + _directionSuccesses[1];

        if(allAttempts > 0 && allSuccesses >= DIRECTION_MIN_RECOVERIES)
        {
            int    direction = forward ? 0 : 1;
            double overall   = (allSuccesses + 0.5) / (allAttempts + 1.0);

            double directed = Shrink(_directionSuccesses[direction], _directionAttempts[direction], overall);

            probability *= Math.Clamp(directed / overall, 0.5, 2);
        }

        return Math.Clamp(probability, 0, MAX_PROBABILITY);
    }

    /// <summary>Recovery rate of the recent passes, assuming half a recovery so it is never certain nor zero</summary>
    double WindowRate()
    {
        long attempts  = _window.Sum(static s => s.TotalAttempts);
        long successes = _window.Sum(static s => s.TotalSuccesses);

        return (successes + 0.5) / (attempts + 1.0);
    }

    /// <summary>Rate observed, pulled towards the expected one when there are few observations</summary>
    static double Shrink(long successes, long attempts, double expected) =>
        (successes + PRIOR_STRENGTH * expected) / (attempts + PRIOR_STRENGTH);

    /// <summary>Passes between retries of a unit worth <paramref name="ratio" /> times less than the average</summary>
    /// <returns>An odd interval, so the unit is retried in both directions</returns>
    static int IntervalFor(double ratio) => ratio switch
                                            {
                                                < 2  => 1,
                                                < 4  => 3,
                                                < 8  => 5,
                                                < 16 => 9,
                                                _    => MAX_INTERVAL
                                            };

    /// <summary>How telling an outcome is when a unit has several items that failed differently</summary>
    static int Priority(RetryOutcome outcome) => outcome switch
                                                 {
                                                     RetryOutcome.Partial    => 5,
                                                     RetryOutcome.HardMedium => 4,
                                                     RetryOutcome.NotFound   => 3,
                                                     RetryOutcome.Timeout    => 2,
                                                     RetryOutcome.Other      => 1,
                                                     _                       => 0
                                                 };

    void MarkNeighbours(IEnumerable<ulong> recoveredUnits)
    {
        foreach(ulong unit in _units.Keys.ToArray())
        {
            RetryUnitState state = _units[unit];
            state.NeighbourRecovered = false;
            _units[unit]             = state;
        }

        foreach(ulong recovered in recoveredUnits)
        {
            ulong first = recovered >= NEIGHBOURHOOD ? recovered - NEIGHBOURHOOD : 0;

            for(ulong unit = first; unit <= recovered + NEIGHBOURHOOD && unit >= first; unit++)
            {
                if(!_units.TryGetValue(unit, out RetryUnitState state)) continue;

                state.NeighbourRecovered = true;
                state.Interval           = 1;
                _units[unit]             = state;
            }
        }
    }

    /// <summary>Sets the items of the current pass from the units to retry</summary>
    void Schedule(IEnumerable<ulong> units)
    {
        HashSet<ulong> scheduled = [.. units];

        _scheduledClasses = scheduled.Where(_units.ContainsKey)
                                     .ToDictionary(static u => u, u => (_units[u].Class, _units[u].NeighbourRecovered));

        IEnumerable<ulong> items = _pending.Where(item => scheduled.Contains(UnitOf(item)));

        PassItems = Forward ? [.. items] : [.. items.Reverse()];
    }

    void UpdateProgressMaximum()
    {
        if(!Adaptive)
        {
            ProgressMaximum = _initialStillBad * (_fixedPasses ?? 0);

            return;
        }

        // The pass in the other direction is always done, past it only the current pass is known
        long expected = _attemptsBefore + PassItems.Length;

        if(Pass < ADAPTIVE_MIN_PASSES) expected += PassItems.Length;

        ProgressMaximum = Math.Max(expected, 1);
    }

    ulong UnitOf(ulong item) => item / _unitSize;

    bool HasPending(ulong unit) => PendingCount(unit) > 0;

    int PendingCount(ulong unit)
    {
        if(_unitSize == 1) return _pending.Contains(unit) ? 1 : 0;

        ulong first = unit * _unitSize;

        return _pending.GetViewBetween(first, first + _unitSize - 1).Count;
    }

    /// <summary>Attempts expected per sector when converging concealed audio sectors, used for the progress</summary>
    /// <param name="fixedPasses">Number of passes to do, or <c>null</c> to decide automatically</param>
    /// <returns>Planned attempts per sector</returns>
    public static int C2PlannedAttempts(ushort? fixedPasses) => Math.Max((int)(fixedPasses ?? 0), C2_MIN_ATTEMPTS);

    /// <summary>Decides whether to read a concealed audio sector once more to converge it with C2 pointers</summary>
    /// <param name="fixedPasses">Number of passes to do, or <c>null</c> to decide automatically</param>
    /// <param name="maxPasses">Ceiling of passes when deciding automatically</param>
    /// <param name="minutesPerSector">Most minutes of drive time worth spending on a sector, 0 to ignore it</param>
    /// <param name="history">Attempts already done on this sector</param>
    /// <returns><c>true</c> to read the sector again</returns>
    public static bool ContinueC2Attempts(ushort?             fixedPasses, ushort maxPasses, ushort minutesPerSector,
                                          in C2AttemptHistory history)
    {
        if(fixedPasses is not null) return history.Attempts < C2PlannedAttempts(fixedPasses);

        if(history.Attempts < C2_MIN_ATTEMPTS) return true;

        if(history.Attempts >= Math.Max((int)maxPasses, C2_MIN_ATTEMPTS)) return false;

        // Chance of the next attempt confirming new bytes, from the last attempts
        int    window      = Math.Min(history.Attempts, C2_WINDOW);
        int    progressed  = BitOperations.PopCount(history.RecentProgress & ((1u << window) - 1));
        double probability = (progressed + 0.5) / (window + 1.0);

        if(probability < C2_MIN_PROGRESS) return false;

        if(minutesPerSector == 0 || history.TotalMs <= 0 || history.ProgressAttempts == 0) return true;

        // Drive time the sector is still expected to need, at the pace bytes have been confirmed
        double bytesPerProgress = (double)history.ConfirmedBytes / history.ProgressAttempts;
        int    remaining        = history.TotalBytes - history.ConfirmedBytes;
        double attemptsNeeded   = remaining / Math.Max(bytesPerProgress * probability, 1e-9);
        double minutesNeeded    = attemptsNeeded * (history.TotalMs / history.Attempts) / 60000.0;

        return minutesNeeded <= minutesPerSector;
    }

    /// <summary>Attempts and recoveries of one pass, by kind of unit and whether a neighbour was recovered</summary>
    sealed class PassStatistics
    {
        public readonly long[,] Attempts;
        public readonly long[,] Successes;
        public          long    TotalAttempts;
        public          long    TotalSuccesses;

        public PassStatistics(int classes)
        {
            Attempts  = new long[classes, 2];
            Successes = new long[classes, 2];
        }

        public void Add(RetryUnitClass unitClass, bool neighbour, bool success)
        {
            int n = neighbour ? 1 : 0;
            Attempts[(int)unitClass, n]++;
            TotalAttempts++;

            if(!success) return;

            Successes[(int)unitClass, n]++;
            TotalSuccesses++;
        }
    }
}