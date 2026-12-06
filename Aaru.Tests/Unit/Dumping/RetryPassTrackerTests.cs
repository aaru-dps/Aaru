// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : RetryPassTrackerTests.cs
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
using System.Collections.Generic;
using System.Linq;
using Aaru.Core.Devices.Dumping;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Dumping;

[TestFixture]
public class RetryPassTrackerTests
{
    const ushort NO_TIME_LIMIT = 0;

    /// <summary>Simulated drive: tells whether an attempt brings the item back, why not and how long it took</summary>
    delegate (bool Recovered, RetryOutcome Outcome, double Ms) Drive(int pass, bool forward, ulong item, int attempt);

    sealed class Simulation
    {
        public readonly Dictionary<ulong, int> Attempts  = [];
        public readonly List<ulong[]>          Passes    = [];
        public readonly List<bool>             Forwards  = [];
        public readonly List<int>              BackedOff = [];
        public readonly HashSet<ulong>         Recovered = [];
        public          int                    PassCount;
    }

    static ulong[] Range(int start, int count) => [..Enumerable.Range(start, count).Select(static i => (ulong)i)];

    /// <summary>Runs a retry loop the way the dumpers do</summary>
    static Simulation Run(RetryPassTracker tracker, IEnumerable<ulong> items, Drive drive)
    {
        var            sim     = new Simulation();
        HashSet<ulong> pending = [..items];

        while(true)
        {
            sim.PassCount++;
            sim.Passes.Add(tracker.PassItems);
            sim.Forwards.Add(tracker.Forward);
            sim.BackedOff.Add(tracker.BackedOffItems);

            long previous = -1;

            for(var i = 0; i < tracker.PassItems.Length; i++)
            {
                ulong item    = tracker.PassItems[i];
                int   attempt = sim.Attempts[item] = sim.Attempts.GetValueOrDefault(item) + 1;

                (bool recovered, RetryOutcome outcome, double ms) = drive(tracker.Pass, tracker.Forward, item, attempt);

                if(recovered)
                {
                    pending.Remove(item);
                    sim.Recovered.Add(item);
                }

                tracker.Record(item, recovered ? RetryOutcome.Good : outcome, ms);

                long current = tracker.ProgressCurrent(i, pending.Count);
                current.Should().BeInRange(0, tracker.ProgressMaximum);
                current.Should().BeGreaterThanOrEqualTo(previous);
                previous = current;
            }

            if(!tracker.NextPass(pending)) return sim;

            tracker.Pass.Should().Be(sim.PassCount + 1);
        }
    }

    static (bool Recovered, RetryOutcome Outcome, double Ms) Dead(int pass, bool forward, ulong item, int attempt) =>
        (false, RetryOutcome.HardMedium, 0);

    static RetryPassTracker Adaptive(IEnumerable<ulong> items, uint unitSize = 1,
                                     ushort minutesPerSector = NO_TIME_LIMIT,
                                     ushort maxPasses = Dump.DEFAULT_MAX_RETRY_PASSES) =>
        new(null, maxPasses, minutesPerSector, unitSize, items);

    [Test]
    public void FixedStopsExactlyAtPassesAlternatingDirection()
    {
        ulong[] items   = Range(0, 100);
        var     tracker = new RetryPassTracker(5, Dump.DEFAULT_MAX_RETRY_PASSES, 10, 1, items);

        Simulation sim = Run(tracker, items, Dead);

        sim.PassCount.Should().Be(5);
        tracker.StopReason.Should().Be(RetryStopReason.MaximumReached);
        tracker.Adaptive.Should().BeFalse();
        sim.Forwards.Should().Equal(true, false, true, false, true);
        sim.Passes[0].Should().Equal(items);
        sim.Passes[1].Should().Equal(items.Reverse());
        sim.Passes.Should().AllSatisfy(p => p.Should().HaveCount(100));
    }

    [Test]
    public void FixedIgnoresProgressAndTime()
    {
        ulong[] items   = Range(0, 1000);
        var     tracker = new RetryPassTracker(3, Dump.DEFAULT_MAX_RETRY_PASSES, 1, 1, items);

        Run(tracker, items, static (_, _, item, _) => (item % 100 == 0, RetryOutcome.Timeout, 30000)).PassCount.
            Should().
            Be(3);
    }

    [Test]
    public void StartReverse()
    {
        ulong[] items   = Range(0, 10);
        var     tracker = new RetryPassTracker(null, Dump.DEFAULT_MAX_RETRY_PASSES, 0, 1, items, true);

        Simulation sim = Run(tracker, items, Dead);

        sim.Forwards[0].Should().BeFalse();
        sim.Passes[0].Should().Equal(items.Reverse());
        sim.Passes[1].Should().Equal(items);
    }

    [TestCase(50)]
    [TestCase(10000)]
    public void DeadItemsStopAfterOnePassInEachDirection(int count)
    {
        ulong[]          items   = Range(0, count);
        RetryPassTracker tracker = Adaptive(items);

        Run(tracker, items, Dead).PassCount.Should().Be(2);
        tracker.StopReason.Should().Be(RetryStopReason.NoProgress);
        tracker.ExpectedSectors.Should().BeLessThan(RetryPassTracker.MIN_EXPECTED_SECTORS);
    }

    [Test]
    public void SteadyRecoveryReachesCeiling()
    {
        ulong[]          items   = Range(0, 1000);
        RetryPassTracker tracker = Adaptive(items);

        // Every pass the drive gives back 20 more sectors
        Simulation sim = Run(tracker,
                             items,
                             static (pass, _, item, _) => (item < (ulong)(pass * 20), RetryOutcome.HardMedium, 0));

        sim.PassCount.Should().Be(Dump.DEFAULT_MAX_RETRY_PASSES);
        tracker.StopReason.Should().Be(RetryStopReason.MaximumReached);
    }

    [TestCase((ushort)5)]
    [TestCase((ushort)100)]
    public void StopsAtCustomCeiling(ushort ceiling)
    {
        ulong[]          items   = Range(0, 1000);
        RetryPassTracker tracker = Adaptive(items, maxPasses: ceiling);

        Run(tracker, items, static (pass, _, item, _) => (item < (ulong)(pass * 5), RetryOutcome.HardMedium, 0)).
            PassCount.Should().
            Be(ceiling);

        tracker.StopReason.Should().Be(RetryStopReason.MaximumReached);
        tracker.MaxPasses.Should().Be(ceiling);
    }

    [Test]
    public void CeilingBelowMinimumIsRaised()
    {
        ulong[]          items   = Range(0, 1000);
        RetryPassTracker tracker = Adaptive(items, maxPasses: 1);

        tracker.MaxPasses.Should().Be(RetryPassTracker.ADAPTIVE_MIN_PASSES);
        Run(tracker, items, static (pass, _, item, _) => (item < (ulong)pass, RetryOutcome.HardMedium, 0)).PassCount.
            Should().
            Be(2);
    }

    [Test]
    public void StopsWhenNothingIsLeft()
    {
        ulong[]          items   = Range(0, 10);
        RetryPassTracker tracker = Adaptive(items);

        Run(tracker, items, static (_, _, _, _) => (true, RetryOutcome.Good, 0)).PassCount.Should().Be(1);
        tracker.StopReason.Should().Be(RetryStopReason.Exhausted);

        tracker = new RetryPassTracker(5, Dump.DEFAULT_MAX_RETRY_PASSES, 0, 1, items);

        Run(tracker, items, static (_, _, _, _) => (true, RetryOutcome.Good, 0)).PassCount.Should().Be(1);
        tracker.StopReason.Should().Be(RetryStopReason.Exhausted);
    }

    [Test]
    public void DecayingYieldStopsBeforeCeiling()
    {
        ulong[]          items   = Range(0, 1000);
        RetryPassTracker tracker = Adaptive(items);

        // Recoveries halve every pass: 64, 32, 16, 8, 4, 2, 1, then nothing
        ulong[] recoveredBy = [0, 64, 96, 112, 120, 124, 126, 127];

        Simulation sim =
            Run(tracker,
                items,
                (pass, _, item, _) => (item < recoveredBy[Math.Min(pass, recoveredBy.Length - 1)],
                                       RetryOutcome.HardMedium, 0));

        tracker.StopReason.Should().Be(RetryStopReason.NoProgress);
        sim.PassCount.Should().BeInRange(8, 12);
        sim.Recovered.Should().HaveCount(127);
    }

    [Test]
    public void DeadSectorsBackOffWhileMarginalOnesRecover()
    {
        // 190 sectors fail the same way every time; 10 marginal ones answer differently and come back eventually
        ulong[]          items   = Range(0, 200);
        RetryPassTracker tracker = Adaptive(items);

        Simulation sim = Run(tracker,
                             items,
                             static (_, _, item, attempt) =>
                             {
                                 if(item < 190) return (false, RetryOutcome.HardMedium, 1000);

                                 bool recovered = attempt >= 3 + (int)(item % 5) * 2;

                                 return (recovered, attempt % 2 == 0 ? RetryOutcome.NotFound : RetryOutcome.HardMedium,
                                         1000);
                             });

        sim.Recovered.Should().BeEquivalentTo(Range(190, 10));
        sim.BackedOff.Should().Contain(b => b > 0);

        // The hopeless sectors are still retried now and then, never dropped
        foreach(ulong dead in Range(0, 190)) sim.Attempts[dead].Should().BeGreaterThanOrEqualTo(2);

        sim.Attempts[0].Should().BeLessThan(sim.PassCount);
        tracker.StopReason.Should().NotBe(RetryStopReason.MaximumReached);
    }

    [Test]
    public void ClusteredDamageFollowsRecoveredNeighbours()
    {
        // A scratch: sector k comes back once sector k - 1 has, far from 500 dead sectors
        ulong[]        items     = [..Range(0, 20), ..Range(10000, 500)];
        HashSet<ulong> recovered = [];

        RetryPassTracker tracker = Adaptive(items);

        Run(tracker,
            items,
            (_, _, item, attempt) =>
            {
                bool ok = item < 20 && (item == 0 ? attempt >= 2 : recovered.Contains(item - 1));

                if(ok) recovered.Add(item);

                return (ok, RetryOutcome.HardMedium, 500);
            });

        recovered.Should().BeEquivalentTo(Range(0, 20));
    }

    [Test]
    public void SlowFailuresStopWhenTooCostly()
    {
        // Every attempt takes 20 seconds, and the drive gives back five scattered sectors of a thousand per pass
        ulong[] items = Range(0, 1000);

        static (bool Recovered, RetryOutcome Outcome, double Ms) Slow(int pass, bool forward, ulong item,
                                                                      int attempt) =>
            ((item * 7 + (ulong)pass * 13) % 200 == 0, RetryOutcome.Timeout, 20000);

        RetryPassTracker tracker = Adaptive(items, minutesPerSector: 10);

        Simulation sim = Run(tracker, items, Slow);

        tracker.StopReason.Should().Be(RetryStopReason.TooCostly);
        tracker.MinutesPerExpectedSector.Should().BeGreaterThan(10);
        sim.PassCount.Should().BeInRange(2, 4);

        // Without a limit on drive time the cost never stops it
        tracker = Adaptive(items);
        Run(tracker, items, Slow);
        tracker.StopReason.Should().NotBe(RetryStopReason.TooCostly);
    }

    [Test]
    public void EccBlocksAreRetriedWhole()
    {
        // Two DVD ECC blocks, the first one recovers in the third pass, the second one never
        ulong[]          items   = Range(0, 32);
        RetryPassTracker tracker = Adaptive(items, 16);

        Simulation sim = Run(tracker,
                             items,
                             static (pass, _, item, _) => (item < 16 && pass >= 3, RetryOutcome.HardMedium, 0));

        foreach(ulong[] pass in sim.Passes)
        {
            // A block is never split between passes
            foreach(IGrouping<ulong, ulong> block in pass.GroupBy(static i => i / 16)) block.Count().Should().Be(16);
        }

        sim.Recovered.Should().BeEquivalentTo(Range(0, 16));
    }

    [Test]
    public void AllDeadEccBlocksStopSoon()
    {
        // A recovered block brings back its 16 sectors, so few dead blocks get a little more patience than few sectors
        ulong[]          items   = Range(0, 64);
        RetryPassTracker tracker = Adaptive(items, 16);

        Run(tracker, items, Dead).PassCount.Should().BeInRange(2, 5);
        tracker.StopReason.Should().Be(RetryStopReason.NoProgress);
    }

    [Test]
    public void ItemsRemovedOutsideThePassAreForgotten()
    {
        ulong[]          items   = Range(0, 10);
        RetryPassTracker tracker = Adaptive(items);

        foreach(ulong item in tracker.PassItems) tracker.Record(item, RetryOutcome.HardMedium, 0);

        tracker.NextPass(Range(0, 5)).Should().BeTrue();
        tracker.PassItems.Should().BeEquivalentTo(Range(0, 5));
        tracker.StillBad.Should().Be(5);
    }

    [Test]
    public void ClassifiesScsiSense()
    {
        byte[] medium   = [0x70, 0, 0x03, 0, 0, 0, 0, 10, 0, 0, 0, 0, 0x11, 0x00, 0, 0, 0, 0];
        byte[] position = [0x70, 0, 0x03, 0, 0, 0, 0, 10, 0, 0, 0, 0, 0x15, 0x01, 0, 0, 0, 0];
        byte[] illegal  = [0x70, 0, 0x05, 0, 0, 0, 0, 10, 0, 0, 0, 0, 0x21, 0x00, 0, 0, 0, 0];

        RetryClassifier.Scsi(medium,   100, 10).Should().Be(RetryOutcome.HardMedium);
        RetryClassifier.Scsi(position, 100, 10).Should().Be(RetryOutcome.NotFound);
        RetryClassifier.Scsi(illegal,  100, 10).Should().Be(RetryOutcome.Other);
        RetryClassifier.Scsi([],       100, 10).Should().Be(RetryOutcome.Other);
        RetryClassifier.Scsi(medium,   9500, 10).Should().Be(RetryOutcome.Timeout);
        RetryClassifier.Scsi(medium,   100, 10, true).Should().Be(RetryOutcome.Partial);
    }

    [Test]
    public void ClassifiesAtaRegisters()
    {
        RetryClassifier.Ata(0x51, 0x40, 100, 10).Should().Be(RetryOutcome.HardMedium);
        RetryClassifier.Ata(0x51, 0x10, 100, 10).Should().Be(RetryOutcome.NotFound);
        RetryClassifier.Ata(0x51, 0x04, 100, 10).Should().Be(RetryOutcome.Other);
        RetryClassifier.Ata(0x51, 0x40, 9500, 10).Should().Be(RetryOutcome.Timeout);
        RetryClassifier.Generic(100, 10).Should().Be(RetryOutcome.Other);
    }

    static C2AttemptHistory C2History(params int[] confirmedAfterEachAttempt)
    {
        C2AttemptHistory history = new()
        {
            TotalBytes = 2352
        };

        foreach(int confirmed in confirmedAfterEachAttempt) history.Record(confirmed, 20);

        return history;
    }

    [Test]
    public void C2FixedAttempts()
    {
        RetryPassTracker.C2PlannedAttempts(5).Should().Be(RetryPassTracker.C2_MIN_ATTEMPTS);
        RetryPassTracker.C2PlannedAttempts(20).Should().Be(20);
        RetryPassTracker.C2PlannedAttempts(null).Should().Be(RetryPassTracker.C2_MIN_ATTEMPTS);

        RetryPassTracker.ContinueC2Attempts(20, 32, 10, C2History(new int[19])).Should().BeTrue();
        RetryPassTracker.ContinueC2Attempts(20, 32, 10, C2History(new int[20])).Should().BeFalse();
        RetryPassTracker.ContinueC2Attempts(1, 32, 10, C2History(new int[7])).Should().BeTrue();
        RetryPassTracker.ContinueC2Attempts(1, 32, 10, C2History(new int[8])).Should().BeFalse();
    }

    [Test]
    public void C2AdaptiveAttempts()
    {
        // Always the minimum
        RetryPassTracker.ContinueC2Attempts(null, 32, 10, C2History(new int[7])).Should().BeTrue();

        // Nothing ever confirmed: stop after the minimum
        RetryPassTracker.ContinueC2Attempts(null, 32, 10, C2History(new int[8])).Should().BeFalse();

        // Still confirming bytes: keep going
        RetryPassTracker.ContinueC2Attempts(null, 32, 10, C2History(0, 0, 0, 0, 100, 200, 300, 400)).Should().BeTrue();

        // Confirmed some bytes long ago, nothing in the last eight attempts
        RetryPassTracker.ContinueC2Attempts(null, 32, 10, C2History(100, 200, 200, 200, 200, 200, 200, 200, 200, 200))
                        .Should()
                        .BeFalse();

        // Never past the ceiling
        int[] growing = [..Enumerable.Range(1, 8).Select(static i => i * 10)];

        RetryPassTracker.ContinueC2Attempts(null, 2, 10, C2History(growing))
                        .Should()
                        .BeFalse();
    }

    [Test]
    public void C2StopsWhenConvergingWouldTakeTooLong()
    {
        // One byte confirmed per attempt, each attempt 20 seconds: thousands of minutes to converge
        C2AttemptHistory history = new()
        {
            TotalBytes = 2352
        };

        for(var i = 1; i <= 8; i++) history.Record(i, 20000);

        RetryPassTracker.ContinueC2Attempts(null, 32, 10, history).Should().BeFalse();
        RetryPassTracker.ContinueC2Attempts(null, 32, 0,  history).Should().BeTrue();
    }
}