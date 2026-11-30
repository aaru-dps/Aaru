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
using Aaru.Core.Devices.Dumping;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Dumping;

[TestFixture]
public class RetryPassTrackerTests
{
    /// <summary>Runs a retry loop recovering, in each pass, what <paramref name="recover" /> says</summary>
    /// <returns>Passes done</returns>
    static int Run(RetryPassTracker tracker, int initialStillBad, Func<int, int, int> recover)
    {
        int stillBad = initialStillBad;

        while(true)
        {
            int passLength = stillBad;
            stillBad -= Math.Min(stillBad, recover(tracker.Pass, stillBad));

            if(!tracker.NextPass(passLength, stillBad)) return tracker.Pass;
        }
    }

    [Test]
    public void FixedStopsExactlyAtPasses()
    {
        var tracker = new RetryPassTracker(5, Dump.DEFAULT_MAX_RETRY_PASSES, 100);

        Run(tracker, 100, static (_, _) => 0).Should().Be(5);
        tracker.StopReason.Should().Be(RetryStopReason.MaximumReached);
        tracker.Adaptive.Should().BeFalse();
    }

    [Test]
    public void FixedIgnoresProgress()
    {
        var tracker = new RetryPassTracker(3, Dump.DEFAULT_MAX_RETRY_PASSES, 1000);

        Run(tracker, 1000, static (_, _) => 10).Should().Be(3);
    }

    [Test]
    public void DeadSectorsStopAfterOnePassInEachDirection()
    {
        var tracker = new RetryPassTracker(null, Dump.DEFAULT_MAX_RETRY_PASSES, 50);

        Run(tracker, 50, static (_, _) => 0).Should().Be(2);
        tracker.StopReason.Should().Be(RetryStopReason.NoProgress);
        tracker.DryStreak.Should().Be(2);
    }

    [Test]
    public void ProductiveThenDryNeedsThreeDryPasses()
    {
        var tracker = new RetryPassTracker(null, Dump.DEFAULT_MAX_RETRY_PASSES, 50);

        // Passes 1 to 4 recover one sector each, then nothing comes back
        Run(tracker, 50, static (pass, _) => pass <= 4 ? 1 : 0).Should().Be(7);
        tracker.StopReason.Should().Be(RetryStopReason.NoProgress);
        tracker.DryStreak.Should().Be(3);
    }

    [Test]
    public void ProductiveInSecondPassContinues()
    {
        var tracker = new RetryPassTracker(null, Dump.DEFAULT_MAX_RETRY_PASSES, 50);

        // Nothing in the first pass, something in the reverse one, then nothing
        Run(tracker, 50, static (pass, _) => pass == 2 ? 1 : 0).Should().Be(5);
    }

    [Test]
    public void LowYieldOnLargeSetIsDry()
    {
        var tracker = new RetryPassTracker(null, Dump.DEFAULT_MAX_RETRY_PASSES, 10000);

        // 5 of 10000 is below the 0.1% yield needed to be worth another pass
        Run(tracker, 10000, static (_, _) => 5).Should().Be(2);
        tracker.StopReason.Should().Be(RetryStopReason.NoProgress);
    }

    [Test]
    public void EnoughYieldOnLargeSetContinues()
    {
        var tracker = new RetryPassTracker(null, Dump.DEFAULT_MAX_RETRY_PASSES, 10000);

        Run(tracker, 10000, static (pass, _) => pass <= 3 ? 10 : 0).Should().Be(6);
    }

    [Test]
    public void StopsAtDefaultCeiling()
    {
        var tracker = new RetryPassTracker(null, Dump.DEFAULT_MAX_RETRY_PASSES, 1000);

        Run(tracker, 1000, static (_, _) => 1).Should().Be(32);
        tracker.StopReason.Should().Be(RetryStopReason.MaximumReached);
    }

    [TestCase((ushort)5)]
    [TestCase((ushort)100)]
    public void StopsAtCustomCeiling(ushort ceiling)
    {
        var tracker = new RetryPassTracker(null, ceiling, 1000);

        Run(tracker, 1000, static (_, _) => 1).Should().Be(ceiling);
        tracker.StopReason.Should().Be(RetryStopReason.MaximumReached);
        tracker.MaxPasses.Should().Be(ceiling);
    }

    [Test]
    public void CeilingBelowMinimumIsRaised()
    {
        var tracker = new RetryPassTracker(null, 1, 1000);

        tracker.MaxPasses.Should().Be(RetryPassTracker.ADAPTIVE_MIN_PASSES);
        Run(tracker, 1000, static (_, _) => 1).Should().Be(2);
    }

    [Test]
    public void StopsWhenNothingIsLeft()
    {
        var tracker = new RetryPassTracker(null, Dump.DEFAULT_MAX_RETRY_PASSES, 10);

        Run(tracker, 10, static (_, stillBad) => stillBad).Should().Be(1);
        tracker.StopReason.Should().Be(RetryStopReason.Exhausted);

        tracker = new RetryPassTracker(5, Dump.DEFAULT_MAX_RETRY_PASSES, 10);

        Run(tracker, 10, static (_, stillBad) => stillBad).Should().Be(1);
        tracker.StopReason.Should().Be(RetryStopReason.Exhausted);
    }

    [Test]
    public void ProgressStaysWithinMaximumAndPlanNeverShrinks()
    {
        const int initial  = 100;
        var       tracker  = new RetryPassTracker(null, Dump.DEFAULT_MAX_RETRY_PASSES, initial);
        int       stillBad = initial;
        ushort    planned  = tracker.PlannedPasses;

        while(true)
        {
            int passLength = stillBad;

            for(var i = 0; i < passLength; i++)
            {
                // Every third sector of the first passes comes back
                if(tracker.Pass <= 3 && i % 3 == 0) stillBad--;

                long current = tracker.ProgressCurrent(i, passLength, stillBad);
                current.Should().BeInRange(0, tracker.ProgressMaximum);
            }

            if(!tracker.NextPass(passLength, stillBad)) break;

            tracker.PlannedPasses.Should().BeGreaterThanOrEqualTo(planned);
            tracker.PlannedPasses.Should().BeGreaterThanOrEqualTo((ushort)tracker.Pass);
            planned = tracker.PlannedPasses;
        }
    }

    [Test]
    public void C2FixedAttempts()
    {
        RetryPassTracker.C2PlannedAttempts(5).Should().Be(RetryPassTracker.C2_MIN_ATTEMPTS);
        RetryPassTracker.C2PlannedAttempts(20).Should().Be(20);
        RetryPassTracker.C2PlannedAttempts(null).Should().Be(RetryPassTracker.C2_MIN_ATTEMPTS);

        RetryPassTracker.ContinueC2Attempts(20, 32, 19, 19).Should().BeTrue();
        RetryPassTracker.ContinueC2Attempts(20, 32, 20, 20).Should().BeFalse();
        RetryPassTracker.ContinueC2Attempts(0, 32, 7, 0).Should().BeTrue();
        RetryPassTracker.ContinueC2Attempts(0, 32, 8, 8).Should().BeFalse();
    }

    [Test]
    public void C2AdaptiveAttempts()
    {
        // Always the minimum
        RetryPassTracker.ContinueC2Attempts(null, 32, 7, 0).Should().BeTrue();

        // Past the minimum only while still confirming new bytes
        RetryPassTracker.ContinueC2Attempts(null, 32, 8, 0).Should().BeFalse();
        RetryPassTracker.ContinueC2Attempts(null, 32, 8, 8).Should().BeTrue();
        RetryPassTracker.ContinueC2Attempts(null, 32, 10, 8).Should().BeTrue();
        RetryPassTracker.ContinueC2Attempts(null, 32, 11, 8).Should().BeFalse();

        // Never past the ceiling
        RetryPassTracker.ContinueC2Attempts(null, 32, 32, 32).Should().BeFalse();
        RetryPassTracker.ContinueC2Attempts(null, 2,  8,  8).Should().BeFalse();
    }
}