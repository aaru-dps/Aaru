// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : RetryUnitState.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     What the error retry passes learn about each retried unit, and how a
//     read error is classified.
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
using Aaru.Decoders.SCSI;

namespace Aaru.Core.Devices.Dumping;

/// <summary>What happened when an item was retried</summary>
enum RetryOutcome : byte
{
    /// <summary>Nothing is known about the attempt</summary>
    None,
    /// <summary>The item was read correctly</summary>
    Good,
    /// <summary>The drive returned data, but not good enough to recover the item</summary>
    Partial,
    /// <summary>Unrecovered read error, the data is there but cannot be corrected</summary>
    HardMedium,
    /// <summary>The item could not be found: ID not found, positioning or seek errors</summary>
    NotFound,
    /// <summary>The command took (almost) as long as the timeout allows</summary>
    Timeout,
    /// <summary>Any other error</summary>
    Other
}

/// <summary>Behaviour of a retry unit, from the outcome of its previous attempts</summary>
enum RetryUnitClass : byte
{
    /// <summary>Not enough attempts to tell, or nothing remarkable</summary>
    Normal,
    /// <summary>The drive answers differently each time, or returns partial data</summary>
    Volatile,
    /// <summary>The same hard error, several times in a row</summary>
    ConsistentHard,
    /// <summary>The last attempts timed out</summary>
    Timeouts
}

/// <summary>What the retry passes know about a unit (a sector, or an ECC block of them)</summary>
struct RetryUnitState
{
    /// <summary>Passes in which the unit was retried</summary>
    public int Attempts;
    /// <summary>Passes retrying forward in which the unit was retried</summary>
    public int ForwardAttempts;
    /// <summary>Passes retrying in reverse in which the unit was retried</summary>
    public int ReverseAttempts;
    /// <summary>Outcome of the last attempt</summary>
    public RetryOutcome LastOutcome;
    /// <summary>Attempts in a row with the same failed outcome</summary>
    public int SameOutcomeStreak;
    /// <summary>Times the failed outcome changed from one attempt to the next</summary>
    public int OutcomeChanges;
    /// <summary>Attempts in which the drive returned partial data</summary>
    public int PartialCount;
    /// <summary>Attempts in a row that timed out</summary>
    public int TimeoutStreak;
    /// <summary>Milliseconds spent retrying the items of the unit</summary>
    public double TotalMs;
    /// <summary>Item attempts whose time is in <see cref="TotalMs" /></summary>
    public int TimedItems;
    /// <summary>Pass in which the unit was last retried, 0 if never</summary>
    public int LastPass;
    /// <summary>Passes between retries of this unit, 1 to retry it in every pass</summary>
    public int Interval;
    /// <summary>A unit close to this one was recovered in the last pass</summary>
    public bool NeighbourRecovered;

    /// <summary>Behaviour of the unit from its history</summary>
    public readonly RetryUnitClass Class
    {
        get
        {
            if(Attempts < 2) return RetryUnitClass.Normal;

            if(TimeoutStreak >= 2) return RetryUnitClass.Timeouts;

            if(OutcomeChanges > 0 || LastOutcome is RetryOutcome.Partial or RetryOutcome.Good)
                return RetryUnitClass.Volatile;

            return SameOutcomeStreak >= 3 ? RetryUnitClass.ConsistentHard : RetryUnitClass.Normal;
        }
    }

    /// <summary>Mean milliseconds an item of the unit takes to retry, or a negative number if never timed</summary>
    public readonly double MeanItemMs => TimedItems > 0 ? TotalMs / TimedItems : -1;
}

/// <summary>Classifies the result of retrying an item</summary>
static class RetryClassifier
{
    /// <summary>Fraction of the command timeout from which an attempt is considered to have timed out</summary>
    const double TIMEOUT_FRACTION = 0.9;

    /// <summary>Classifies a failed SCSI read from its sense</summary>
    /// <param name="sense">Sense returned by the drive, may be empty</param>
    /// <param name="durationMs">Milliseconds the command took</param>
    /// <param name="timeoutSeconds">Command timeout, in seconds</param>
    /// <param name="partial">If the drive returned some data</param>
    /// <returns>Outcome of the attempt</returns>
    public static RetryOutcome Scsi(ReadOnlySpan<byte> sense, double durationMs, uint timeoutSeconds,
                                    bool               partial = false)
    {
        if(TimedOut(durationMs, timeoutSeconds)) return RetryOutcome.Timeout;

        if(partial) return RetryOutcome.Partial;

        DecodedSense? decoded = sense.IsEmpty ? null : Sense.Decode(sense);

        if(decoded is null) return RetryOutcome.Other;

        switch(decoded.Value.SenseKey)
        {
            case SenseKeys.MediumError:
                // No seek complete, recorded entity not found, positioning error, no reference position
                return decoded.Value.ASC is 0x02 or 0x06 or 0x14 or 0x15
                           ? RetryOutcome.NotFound
                           : RetryOutcome.HardMedium;
            case SenseKeys.HardwareError:
                // Positioning or tracking errors
                return decoded.Value.ASC is 0x02 or 0x09 or 0x15 ? RetryOutcome.NotFound : RetryOutcome.Other;
            default:
                return RetryOutcome.Other;
        }
    }

    /// <summary>Classifies a failed ATA read from its registers</summary>
    /// <param name="status">Status register</param>
    /// <param name="error">Error register</param>
    /// <param name="durationMs">Milliseconds the command took</param>
    /// <param name="timeoutSeconds">Command timeout, in seconds</param>
    /// <param name="partial">If the drive returned some data</param>
    /// <returns>Outcome of the attempt</returns>
    public static RetryOutcome Ata(byte status, byte error, double durationMs, uint timeoutSeconds,
                                   bool partial = false)
    {
        if(TimedOut(durationMs, timeoutSeconds)) return RetryOutcome.Timeout;

        if(partial) return RetryOutcome.Partial;

        // Uncorrectable data
        if((error & 0x40) != 0) return RetryOutcome.HardMedium;

        // ID not found, address mark not found, track 0 not found
        if((error & 0x13) != 0) return RetryOutcome.NotFound;

        return RetryOutcome.Other;
    }

    /// <summary>Classifies a failed read when the device does not say why</summary>
    /// <param name="durationMs">Milliseconds the command took</param>
    /// <param name="timeoutSeconds">Command timeout, in seconds</param>
    /// <param name="partial">If the device returned some data</param>
    /// <returns>Outcome of the attempt</returns>
    public static RetryOutcome Generic(double durationMs, uint timeoutSeconds, bool partial = false)
    {
        if(TimedOut(durationMs, timeoutSeconds)) return RetryOutcome.Timeout;

        return partial ? RetryOutcome.Partial : RetryOutcome.Other;
    }

    static bool TimedOut(double durationMs, uint timeoutSeconds) =>
        timeoutSeconds > 0 && durationMs >= timeoutSeconds * 1000.0 * TIMEOUT_FRACTION;
}