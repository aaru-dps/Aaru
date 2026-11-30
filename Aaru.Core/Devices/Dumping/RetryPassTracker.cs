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
//     Decides how many error retry passes to do, either a fixed number or
//     automatically from how much data each pass recovers.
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
using Aaru.Logging;

namespace Aaru.Core.Devices.Dumping;

/// <summary>Why the retry passes stopped</summary>
enum RetryStopReason
{
    /// <summary>Retrying has not stopped, or was stopped by the caller (e.g. aborted)</summary>
    None,
    /// <summary>Nothing is left to retry</summary>
    Exhausted,
    /// <summary>The last passes did not recover enough data to be worth another one</summary>
    NoProgress,
    /// <summary>The fixed number of passes, or the automatic ceiling, was reached</summary>
    MaximumReached
}

/// <summary>
///     Decides whether to do another error retry pass. With a fixed number of passes it does exactly that many. Without
///     one it looks at how much each pass recovered: it always does one pass in each direction, keeps going while passes
///     recover data, and stops once several passes in a row recovered nothing worth mentioning, or at a ceiling.
/// </summary>
sealed class RetryPassTracker
{
    /// <summary>Default ceiling of automatic retry passes</summary>
    public const ushort DEFAULT_MAX_PASSES = Dump.DEFAULT_MAX_RETRY_PASSES;
    /// <summary>Minimum attempts per sector when converging concealed audio sectors with C2 pointers</summary>
    public const int C2_MIN_ATTEMPTS = 8;
    /// <summary>Minimum automatic passes, one forward and one reverse, as many drives read differently on each</summary>
    public const ushort ADAPTIVE_MIN_PASSES = 2;
    /// <summary>Fraction of the attempted items a pass must recover to count as productive</summary>
    const double ADAPTIVE_MIN_YIELD = 0.001;
    /// <summary>Unproductive passes in a row that stop retrying when no pass has ever been productive</summary>
    const int PATIENCE_NEVER_PRODUCTIVE = 2;
    /// <summary>Unproductive passes in a row that stop retrying once a pass has been productive</summary>
    const int PATIENCE_PRODUCTIVE = 3;
    /// <summary>C2 attempts in a row without newly confirmed bytes that stop converging a sector</summary>
    const int C2_PATIENCE = 3;
    const string MODULE_NAME = "Media dumping";

    readonly ushort? _fixedPasses;
    readonly long    _initialStillBad;
    readonly ushort  _maxPasses;
    bool             _everProductive;
    long             _previousStillBad;

    /// <summary>Initializes the tracker for a retry loop</summary>
    /// <param name="fixedPasses">Number of passes to do, or <c>null</c> to decide automatically</param>
    /// <param name="maxPasses">Ceiling of passes when deciding automatically, raised to the minimum when below it</param>
    /// <param name="initialStillBad">Number of items to retry when retrying starts</param>
    public RetryPassTracker(ushort? fixedPasses, ushort maxPasses, long initialStillBad)
    {
        _fixedPasses      = fixedPasses;
        _maxPasses        = Math.Max(maxPasses, ADAPTIVE_MIN_PASSES);
        _initialStillBad  = Math.Max(initialStillBad, 0);
        _previousStillBad = _initialStillBad;
        Pass              = 1;

        PlannedPasses = fixedPasses ??
                        (ushort)Math.Min(_maxPasses, Math.Max((int)ADAPTIVE_MIN_PASSES, PATIENCE_NEVER_PRODUCTIVE));
    }

    /// <summary>If the number of passes is decided automatically</summary>
    public bool Adaptive => _fixedPasses is null;

    /// <summary>Current pass, starting at 1</summary>
    public int Pass { get; private set; }

    /// <summary>Passes expected to be done, never decreases, used for the progress</summary>
    public ushort PlannedPasses { get; private set; }

    /// <summary>Maximum of the progress, every item retried in every planned pass</summary>
    public long ProgressMaximum => _initialStillBad * PlannedPasses;

    /// <summary>Why retrying stopped</summary>
    public RetryStopReason StopReason { get; private set; }

    /// <summary>Unproductive passes in a row</summary>
    public int DryStreak { get; private set; }

    /// <summary>Ceiling of passes when deciding automatically</summary>
    public ushort MaxPasses => _maxPasses;

    /// <summary>Unproductive passes in a row that stop retrying</summary>
    int Patience => _everProductive ? PATIENCE_PRODUCTIVE : PATIENCE_NEVER_PRODUCTIVE;

    /// <summary>Computes the current progress of the retry passes</summary>
    /// <param name="index">Index of the item being retried in the current pass, starting at 0</param>
    /// <param name="passLength">Number of items to retry in the current pass</param>
    /// <param name="stillBad">Number of items to retry still bad</param>
    /// <returns>Current progress, between 0 and <see cref="ProgressMaximum" /></returns>
    public long ProgressCurrent(int index, int passLength, int stillBad) =>
        Dump.RetryProgressCurrent(ProgressMaximum, PlannedPasses, Pass, index, passLength, stillBad);

    /// <summary>Evaluates the pass just finished and decides whether to do another one</summary>
    /// <param name="passLength">Number of items retried in the pass just finished</param>
    /// <param name="stillBad">Number of items to retry still bad after the pass</param>
    /// <returns><c>true</c> to do another pass, in which case <see cref="Pass" /> has been advanced</returns>
    public bool NextPass(int passLength, long stillBad)
    {
        long recovered = Math.Max(_previousStillBad - stillBad, 0);
        _previousStillBad = stillBad;

        // Recovering the minimum yield of what was attempted, but never less than one item, makes a pass productive
        long threshold  = Math.Max(1, (long)Math.Ceiling(passLength * ADAPTIVE_MIN_YIELD));
        bool productive = recovered >= threshold;

        if(productive)
        {
            DryStreak       = 0;
            _everProductive = true;
        }
        else
            DryStreak++;

        StopReason = Decide(stillBad);

        AaruLogging.Debug(MODULE_NAME,
                          "Retry pass {0}: attempted {1}, recovered {2}, still bad {3}, productive {4}, decision {5}",
                          Pass,
                          passLength,
                          recovered,
                          stillBad,
                          productive,
                          StopReason == RetryStopReason.None ? "continue" : StopReason.ToString());

        if(StopReason != RetryStopReason.None) return false;

        Pass++;

        if(Adaptive)
        {
            // Passes still guaranteed if all the coming ones are unproductive
            int planned = Math.Max(ADAPTIVE_MIN_PASSES, Pass - 1 + Patience - DryStreak);
            planned = Math.Max(planned, Pass);

            PlannedPasses = (ushort)Math.Min(_maxPasses, Math.Max(PlannedPasses, planned));
        }

        return true;
    }

    RetryStopReason Decide(long stillBad)
    {
        if(stillBad <= 0) return RetryStopReason.Exhausted;

        if(_fixedPasses is not null) return Pass >= _fixedPasses ? RetryStopReason.MaximumReached : RetryStopReason.None;

        if(Pass >= _maxPasses) return RetryStopReason.MaximumReached;

        if(Pass >= ADAPTIVE_MIN_PASSES && DryStreak >= Patience) return RetryStopReason.NoProgress;

        return RetryStopReason.None;
    }

    /// <summary>Attempts expected per sector when converging concealed audio sectors, used for the progress</summary>
    /// <param name="fixedPasses">Number of passes to do, or <c>null</c> to decide automatically</param>
    /// <returns>Planned attempts per sector</returns>
    public static int C2PlannedAttempts(ushort? fixedPasses) => Math.Max((int)(fixedPasses ?? 0), C2_MIN_ATTEMPTS);

    /// <summary>Decides whether to read a concealed audio sector once more to converge it with C2 pointers</summary>
    /// <param name="fixedPasses">Number of passes to do, or <c>null</c> to decide automatically</param>
    /// <param name="maxPasses">Ceiling of passes when deciding automatically</param>
    /// <param name="attemptsRun">Attempts already done on this sector</param>
    /// <param name="lastProgressAttempt">Attempt, starting at 1, that last confirmed new bytes, 0 if none did</param>
    /// <returns><c>true</c> to read the sector again</returns>
    public static bool ContinueC2Attempts(ushort? fixedPasses, ushort maxPasses, int attemptsRun,
                                          int lastProgressAttempt)
    {
        if(fixedPasses is not null) return attemptsRun < C2PlannedAttempts(fixedPasses);

        if(attemptsRun < C2_MIN_ATTEMPTS) return true;

        if(attemptsRun >= Math.Max((int)maxPasses, C2_MIN_ATTEMPTS)) return false;

        // Past the minimum, keep reading only while the last attempts are still confirming new bytes
        return attemptsRun - lastProgressAttempt < C2_PATIENCE;
    }
}