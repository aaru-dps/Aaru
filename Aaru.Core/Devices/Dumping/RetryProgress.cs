// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : RetryProgress.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Computes the progress of the error retry passes.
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
using Aaru.CommonTypes;

namespace Aaru.Core.Devices.Dumping;

partial class Dump
{
    /// <summary>Default maximum retry passes when deciding automatically</summary>
    public const ushort DEFAULT_MAX_RETRY_PASSES = 32;
    /// <summary>Default most minutes of drive time worth spending to recover a sector in automatic retries</summary>
    public const ushort DEFAULT_RETRY_MINUTES_PER_SECTOR = 10;

    /// <summary>
    ///     Computes the current progress of the retry passes. The maximum is the worst case, every block that was bad
    ///     when retrying started being retried in every pass. Every block still bad can be retried once in each of the
    ///     passes left, so recovering a block advances the progress by the passes it will not need. Blocks that are not
    ///     retried must be left out of every count, or the progress jumps by their share as the pass goes over them.
    /// </summary>
    /// <param name="maximum">Blocks to retry when retrying started multiplied by number of passes</param>
    /// <param name="passes">Number of retry passes</param>
    /// <param name="pass">Current pass, starting at 1</param>
    /// <param name="index">Index of the block being retried in the current pass, starting at 0</param>
    /// <param name="passLength">Number of blocks to retry in the current pass</param>
    /// <param name="stillBad">Number of blocks to retry still bad</param>
    /// <returns>Current progress, between 0 and <paramref name="maximum" /></returns>
    internal static long RetryProgressCurrent(long maximum, ushort passes, int pass, int index, int passLength,
                                              int  stillBad)
    {
        long remaining = passLength - index + (long)(passes - pass) * stillBad;

        return Math.Clamp(maximum - remaining, 0, maximum);
    }

    /// <summary>If error retrying is enabled, either a fixed number of passes or automatically</summary>
    bool RetryEnabled => _retryPasses != 0;

    /// <summary>Creates the tracker that decides the retry passes of a retry loop</summary>
    /// <param name="items">Items to retry</param>
    /// <param name="unitSize">Items the drive reads and corrects together, as the sectors of an ECC block</param>
    /// <returns>Retry pass tracker</returns>
    RetryPassTracker NewRetryTracker(IEnumerable<ulong> items, uint unitSize = 1) =>
        new(_retryPasses, _maxRetryPasses, _retryMinutesPerSector, unitSize, items, _startReverse);

    /// <summary>Sectors a drive reads and corrects together for a medium, the ECC block of DVDs and Blu-rays</summary>
    /// <param name="mediaType">Medium being dumped</param>
    /// <returns>Sectors in a retry unit</returns>
    internal static uint RetryUnitSize(MediaType mediaType)
    {
        (string type, _) = CommonTypes.Metadata.MediaType.MediaTypeToString(mediaType);

        return type switch
               {
                   "DVD" or "HD DVD" => 16,
                   "Blu-ray"         => 32,
                   _                 => 1
               };
    }

    /// <summary>Learns from the retry pass just finished, decides on another one and tells the user</summary>
    /// <param name="tracker">Retry pass tracker of the retry loop</param>
    /// <param name="stillBad">Items to retry still bad</param>
    /// <returns><c>true</c> to do another pass</returns>
    bool NextRetryPass(RetryPassTracker tracker, IEnumerable<ulong> stillBad)
    {
        if(!tracker.NextPass(stillBad)) return false;

        if(tracker.Adaptive && tracker.BackedOffItems > 0)
        {
            UpdateStatus?.Invoke(string.Format(Localization.Core.Retry_pass_0_retrying_1_items_2_left_for_later_passes,
                                               tracker.Pass,
                                               tracker.PassItems.Length,
                                               tracker.BackedOffItems));
        }

        return true;
    }

    /// <summary>Tells the user why automatic retrying stopped</summary>
    /// <param name="tracker">Retry pass tracker of the finished retry loop</param>
    void ReportRetryStop(RetryPassTracker tracker)
    {
        if(!tracker.Adaptive) return;

        string message = tracker.StopReason switch
                         {
                             RetryStopReason.NoProgress =>
                                 string.Format(Localization.Core.Retries_stopped_expected_to_recover_only_0_sectors,
                                               tracker.ExpectedSectors.ToString("0.##")),
                             RetryStopReason.TooCostly =>
                                 string.Format(Localization.Core.Retries_stopped_0_minutes_per_sector_above_limit_of_1,
                                               tracker.MinutesPerExpectedSector.ToString("0.#"),
                                               tracker.MinutesPerSectorLimit),
                             RetryStopReason.MaximumReached =>
                                 string.Format(Localization.Core.Retries_stopped_maximum_of_0_automatic_passes_reached,
                                               tracker.MaxPasses),
                             _ => null
                         };

        if(message is null) return;

        UpdateStatus?.Invoke(message);
    }
}