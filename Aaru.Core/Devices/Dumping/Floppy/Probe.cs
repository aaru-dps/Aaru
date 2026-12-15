// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Probe.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Measures a floppy disk before dumping it: rotation, write protection, density line, encoding and rate.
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
using Aaru.CommonTypes.Enums;
using Aaru.Devices.Greaseweazle;
using Aaru.Flux;
using Aaru.Flux.Decoders;
using Aaru.Flux.Recovery;
using Aaru.Logging;

namespace Aaru.Core.Devices.Dumping;

/// <summary>What a short read of a track shows</summary>
/// <param name="Rpm">Rotation, from the index pulses</param>
/// <param name="CellTime">Cell time of its encoding, in nanoseconds; 0 if none found</param>
/// <param name="BandFit">Share of the intervals that fit the encoding: the quality of the signal</param>
/// <param name="Sectors">Sectors read right</param>
/// <param name="Family">Family of encodings it is recorded in</param>
/// <param name="SectorHoles">Sector holes a revolution, those of hard-sectored media; 0 for soft-sectored media</param>
public readonly record struct TrackSample(
    double         Rpm,
    double         CellTime,
    double         BandFit,
    int            Sectors,
    EncodingFamily Family,
    int            SectorHoles = 0)
{
    /// <summary>Data rate, in kbit/s: two cells a bit</summary>
    public double RateKbps => CellTime > 0 ? 1e6 / (2 * CellTime) : 0;
}

/// <summary>Why the density line was set as it was</summary>
public enum DensityReason
{
    /// <summary>Reads are the same at both levels: the drive ignores it, and it is kept low</summary>
    DriveIgnoresIt,
    /// <summary>More sectors read right at the level chosen</summary>
    DecodesBetter,
    /// <summary>The drive changes speed with it: the level that turns this media at its own speed</summary>
    NativeSpeed,
    /// <summary>The signal is cleaner at the level chosen</summary>
    CleanerSignal,
    /// <summary>The user asked for the level</summary>
    AsAsked,
    /// <summary>A resumed dump reads at the level the dump was started at</summary>
    Resumed,
    /// <summary>Probed again on a track that read worse than those before it, the other level reading better</summary>
    ProbedAgain
}

/// <summary>Chooses the level of the density line from reads at both (plan §5.1.1): never asked of the user</summary>
public static class DensityProbe
{
    /// <summary>Rotations that differ by more than this share mean a drive that changes speed with the line</summary>
    const double SPEED_CHANGE = 0.05;

    /// <summary>A difference in signal quality worth choosing by</summary>
    const double BAND_FIT_DIFFERENCE = 0.05;

    /// <summary>
    ///     Data rates disks are recorded at, in kbit/s: a disk read at another speed than its own gives another rate,
    ///     as a 1.44 MB disk gives 600 at 360 rpm, or a 360 KB one 300
    /// </summary>
    static readonly double[] _nativeRates = [125, 250, 500, 1000];

    /// <summary>How far a rate is from the nearest rate disks are recorded at, as a share of it</summary>
    static double FromNative(double rate) =>
        rate <= 0 ? double.MaxValue : _nativeRates.Min(n => Math.Abs(rate - n) / n);

    /// <summary>Chooses the level</summary>
    /// <param name="low">Tracks read with the line low</param>
    /// <param name="high">The same tracks read with the line high</param>
    /// <returns>Whether to drive it high, and why</returns>
    public static (bool High, DensityReason Reason) Choose(IReadOnlyList<TrackSample> low,
                                                          IReadOnlyList<TrackSample> high)
    {
        int lowSectors  = low.Sum(static s => s.Sectors);
        int highSectors = high.Sum(static s => s.Sectors);

        double lowRpm  = low.Where(static s => s.Rpm  > 0).Select(static s => s.Rpm).DefaultIfEmpty().Average();
        double highRpm = high.Where(static s => s.Rpm > 0).Select(static s => s.Rpm).DefaultIfEmpty().Average();

        // A dual-speed drive, as 5.25" high density and Japanese 3.5" ones are: the disk's own speed is the one it
        // gives the rate it was recorded at (a 1.44 MB disk 500 kbit/s at 300 rpm, a PC-98 1.2 MB one 500 at 360)
        if(lowRpm > 0 && highRpm > 0 && Math.Abs(lowRpm - highRpm) > SPEED_CHANGE * Math.Max(lowRpm, highRpm))
        {
            if(lowSectors != highSectors) return (highSectors > lowSectors, DensityReason.DecodesBetter);

            double lowRate  = low.Select(static s => s.RateKbps).DefaultIfEmpty().Max();
            double highRate = high.Select(static s => s.RateKbps).DefaultIfEmpty().Max();

            return (FromNative(highRate) < FromNative(lowRate), DensityReason.NativeSpeed);
        }

        if(lowSectors != highSectors) return (highSectors > lowSectors, DensityReason.DecodesBetter);

        double lowFit  = low.Select(static s => s.BandFit).DefaultIfEmpty().Average();
        double highFit = high.Select(static s => s.BandFit).DefaultIfEmpty().Average();

        if(highFit - lowFit > BAND_FIT_DIFFERENCE) return (true, DensityReason.CleanerSignal);

        return lowFit - highFit > BAND_FIT_DIFFERENCE
                   ? (false, DensityReason.CleanerSignal)
                   : (false, DensityReason.DriveIgnoresIt);
    }
}

partial class Dump
{
    /// <summary>Revolutions read of each track the probe looks at</summary>
    const ushort PROBE_REVOLUTIONS = 2;

    /// <summary>
    ///     Measures the disk before dumping it: whether there is one, its rotation, write protection, the level of the
    ///     density line, and the encoding and data rate it is recorded at. Tells the user, and leaves the density line
    ///     set for the dump.
    /// </summary>
    /// <returns><c>false</c> if there is no disk to dump</returns>
    bool ProbeDisk(ulong resolution)
    {
        TellWriteProtection();

        // Track 0 and one in the middle: a disk may change density after its first tracks
        ushort[] tracks = [_floppy.FirstTrack, (ushort)((_floppy.FirstTrack + _floppy.LastTrack) / 2)];

        List<TrackSample> low  = [];
        List<TrackSample> high = [];

        // A level asked for is the only one read; otherwise both are, to choose
        bool[] levels = _floppy.Density switch
                        {
                            FloppyDensityLine.Low  => [false],
                            FloppyDensityLine.High => [true],
                            _                      => [false, true]
                        };

        foreach(bool level in levels)
        {
            _board.SetPin(Pins.DENSITY, level, out _);

            foreach(ushort track in tracks.Distinct())
            {
                if(Sample(track, 0, level, resolution, out _, out _) is not { } sample)
                {
                    StoppingErrorMessage?.Invoke(string.Format(Localization
                                                              .Core.No_index_on_track_0_of_head_1_no_disk_WithMarkup,
                                                               track, 0));

                    return false;
                }

                (level ? high : low).Add(sample);
            }
        }

        (bool densityHigh, DensityReason reason) = _floppy.Density == FloppyDensityLine.Auto
                                                       ? DensityProbe.Choose(low, high)
                                                       : (_floppy.Density == FloppyDensityLine.High,
                                                          DensityReason.AsAsked);
        _densityHigh   = densityHigh;
        _densityReason = reason;
        _board.SetPin(Pins.DENSITY, densityHigh, out _);

        IReadOnlyList<TrackSample> chosen = densityHigh ? high : low;

        // A track a decoder read sectors from tells the encoding; one with none, as a blank side 0 of track 0, only
        // the shape of its intervals, which blank or filler tracks give wrong
        TrackSample first = chosen.FirstOrDefault(static s => s.Sectors > 0, chosen[0]);
        _probed = first;
        string line = densityHigh ? Localization.Core.Density_high : Localization.Core.Density_low;

        TellRotation(first.Rpm);

        // Every track has the same holes: the most any sample saw, as a revolution cut short shows fewer
        int holes = chosen.Max(static s => s.SectorHoles);

        if(holes > 0)
            UpdateStatus?.Invoke(string.Format(Localization.Core.Disk_is_hard_sectored_0_sectors_WithMarkup, holes));

        UpdateStatus?.Invoke(reason switch
                             {
                                 DensityReason.DriveIgnoresIt =>
                                     Localization.Core.Density_line_kept_low_drive_ignores_it_WithMarkup,
                                 DensityReason.DecodesBetter =>
                                     string.Format(Localization.Core.Density_line_0_disk_decodes_better_WithMarkup,
                                                   line),
                                 DensityReason.AsAsked =>
                                     string.Format(Localization.Core.Density_line_0_as_asked_WithMarkup, line),
                                 DensityReason.NativeSpeed =>
                                     string.Format(Localization.Core
                                                               .Density_line_0_drive_turns_media_at_1_rpm_WithMarkup,
                                                   line,
                                                   first.Rpm),
                                 _ => string.Format(Localization.Core.Density_line_0_signal_cleaner_WithMarkup, line)
                             });

        TellRecording(first);

        _heads = _floppy.Heads > 0 ? _floppy.Heads : Sides(tracks, densityHigh, resolution);

        DoubleStepping(densityHigh, resolution);

        return true;
    }

    /// <summary>Tells whether the disk is write-protected, and to protect it when it is not</summary>
    void TellWriteProtection()
    {
        _board.GetPin(Pins.WRITE_PROTECT, out bool writable, out _);

        UpdateStatus?.Invoke(writable
                                 ? Localization.Core.Disk_not_write_protected_consider_protecting_it_WithMarkup
                                 : Localization.Core.Disk_is_write_protected_WithMarkup);
    }

    /// <summary>Tells how fast the disk turns, and when the drive is away from the standard speed</summary>
    /// <param name="rpm">Speed measured, in revolutions per minute</param>
    void TellRotation(double rpm)
    {
        UpdateStatus?.Invoke(string.Format(Localization.Core.Disk_rotates_at_0_rpm_WithMarkup, rpm));

        if(DriveSpeedWarning(rpm) is { } speed) ErrorMessage?.Invoke(speed);
    }

    /// <summary>Tells the encoding family and data rate a track was recorded at, when its cells were found</summary>
    /// <param name="sample">The track, as sampled</param>
    void TellRecording(TrackSample sample)
    {
        if(sample.CellTime <= 0) return;

        UpdateStatus?.Invoke(string.Format(Localization.Core.Recorded_in_0_at_1_kbps_WithMarkup,
                                           sample.Family.ToString().ToUpperInvariant(), sample.RateKbps));
    }

    /// <summary>Most a drive's speed can be from the standard one, as a share of it, before the user is told</summary>
    const double SPEED_TOLERANCE = 0.02;

    /// <summary>Standard speeds of floppy drives, in revolutions per minute</summary>
    static readonly double[] _driveSpeeds = [300, 360];

    /// <summary>
    ///     What to tell of a drive turning the disk away from the standard speed nearest to it (plan §4.3): slow or
    ///     fast by how much, and what to check
    /// </summary>
    /// <param name="rpm">Speed measured, in revolutions per minute</param>
    /// <returns>The warning, <c>null</c> if the speed is standard or not known</returns>
    internal static string DriveSpeedWarning(double rpm)
    {
        if(rpm <= 0) return null;

        double standard = _driveSpeeds.MinBy(s => Math.Abs(rpm - s));
        double off      = (rpm - standard) / standard;

        if(Math.Abs(off) <= SPEED_TOLERANCE) return null;

        return string.Format(off < 0
                                 ? Localization.Core.Drive_speed_0_rpm_1_slower_than_2_WithMarkup
                                 : Localization.Core.Drive_speed_0_rpm_1_faster_than_2_WithMarkup,
                             rpm,
                             Math.Abs(off) * 100,
                             standard);
    }

    /// <summary>Physical tracks read to tell a disk recorded on every other one (plan R12)</summary>
    const ushort STEP_PROBE_TRACKS = 6;

    /// <summary>
    ///     Whether the disk was recorded on every other track, a 40-track disk in an 80-track drive: only the even
    ///     physical tracks hold sectors, and their IDs say cylinder = track / 2. Only those are dumped then (user,
    ///     2026-12-14): a 40-track drive could have written nothing between them; the user is told.
    /// </summary>
    void DoubleStepping(bool densityHigh, ulong resolution)
    {
        switch(_floppy.Step)
        {
            // As asked: every track, nothing looked for
            case FloppyStepping.Single:
                return;

            // As asked: every other track only
            case FloppyStepping.Double:
                _doubleStepped = true;
                UpdateStatus?.Invoke(Localization.Core.Disk_read_on_every_other_track_as_asked_WithMarkup);

                return;
        }

        if(_floppy.FirstTrack != 0 || _floppy.LastTrack < STEP_PROBE_TRACKS - 1) return;

        // Proven by an even track past 0 whose sectors say half its number
        bool halves = false;

        for(ushort track = 0; track < STEP_PROBE_TRACKS; track++)
        {
            Sample(track, 0, densityHigh, resolution, out _, out int[] cylinders);

            // Twice its number: an 80-track disk in a 40-track drive, which steps two of its tracks at a time (R46)
            if(track > 0 && cylinders.Length > 0 && cylinders.All(c => c == track * 2))
            {
                ErrorMessage?.Invoke(Localization.Core.Floppy_80_track_disk_in_40_track_drive_WithMarkup);

                return;
            }

            if(track % 2 == 0)
            {
                if(cylinders.Any(c => c != track / 2)) return;

                if(track > 0 && cylinders.Contains(track / 2)) halves = true;
            }

            // An odd track may hold what the wider head left of its neighbours, nothing else
            else if(cylinders.Any(c => c != track / 2 && c != (track + 1) / 2))
                return;
        }

        if(!halves) return;

        _doubleStepped = true;
        UpdateStatus?.Invoke(Localization.Core.Disk_recorded_on_every_other_track_WithMarkup);
    }

    /// <summary>
    ///     How many sides the disk is recorded on: the second head reads the same tracks, and the disk is single-sided
    ///     only if it reads them cleanly and finds nothing recorded there. Anything recorded counts, even in an
    ///     encoding not known; and a read that fails keeps the side, as a damaged one does: unformatted surface reads
    ///     as noise too close for the board to tell apart, and losing a damaged side costs more than dumping a blank
    ///     one.
    /// </summary>
    byte Sides(IEnumerable<ushort> tracks, bool densityHigh, ulong resolution)
    {
        foreach(ushort track in tracks.Distinct())
        {
            if(Sample(track, 1, densityHigh, resolution, out TrackContent content, out _) is not { } sample)
            {
                UpdateStatus?.Invoke(Localization.Core.Second_side_not_read_cleanly_dumping_both_WithMarkup);

                return 2;
            }

            if(sample.Sectors == 0 && content == TrackContent.NoRecordedData) continue;

            UpdateStatus?.Invoke(Localization.Core.Recorded_on_both_sides_WithMarkup);

            return 2;
        }

        UpdateStatus?.Invoke(Localization.Core.Second_side_holds_nothing_dumping_one_WithMarkup);

        return 1;
    }

    /// <summary>A short read of a track, decoded to see what it holds</summary>
    /// <param name="track">Track</param>
    /// <param name="head">Head</param>
    /// <param name="densityHigh">Level the density line is at, for the log</param>
    /// <param name="resolution">Picoseconds per sample tick</param>
    /// <param name="content">Whether anything is recorded on it</param>
    /// <param name="cylinders">Cylinders the IDs read right say they are on, their data read right or not</param>
    /// <returns>What it shows, <c>null</c> if no index pulse came: no disk</returns>
    TrackSample? Sample(ushort track, byte head, bool densityHigh, ulong resolution, out TrackContent content,
                        out int[] cylinders)
    {
        content   = TrackContent.Unclear;
        cylinders = [];

        if(_board.Seek((byte)track, out Ack seek) != ErrorNumber.NoError || seek != Ack.Okay) return null;
        _board.Do(Command.Head, [head], out _);

        // Overflows are retried: the probe needs the index pulses
        for(int attempt = 0; attempt < _floppy.Tries; attempt++)
        {
            if(ReadFlux(PROBE_REVOLUTIONS + 1, out List<uint> flux, out List<ulong> indexes, out Ack status) !=
               ErrorNumber.NoError)
                return null;

            if(status == Ack.FluxOverflow) continue;

            if(status != Ack.Okay) return null;

            List<uint> pulses   = [];
            ulong      previous = 0;

            foreach(ulong pulse in indexes)
            {
                pulses.Add((uint)(pulse - previous));
                previous = pulse;
            }

            List<Revolution> revolutions =
                FluxTrack.Revolutions(resolution, flux.ToArray(), resolution, pulses.ToArray());

            TrackRecoveryResult result = TrackRecovery.Recover(revolutions,
                                                               FloppyDecoders.All(),
                                                               new RecoveryOptions
                                                               {
                                                                   SequenceDetection   = false,
                                                                   ParallelRevolutions = false
                                                               });

            AaruLogging.Debug(MODULE_NAME,
                              "Probe track {0} head {1}, density {2}: {3:F1} rpm, {4} at {5:F0} ns, fit {6:P0}, " +
                              "{7} sectors, {8}",
                              track, head, densityHigh, result.Statistics.Rpm, result.Statistics.Family,
                              result.CellTime, result.Statistics.BandFit, result.Fields.Count, result.Signal.Content);

            content = result.Signal.Content;

            // Keys are cylinder/head/sector/size#copy, of fields whose ID read right: their data need not have, as
            // sectors longer than the track, written over past the index, never do
            cylinders = result.Fields.Keys.Concat(result.Failed)
                              .Concat(result.Overwritten)
                              .Concat(result.Weak.Keys)
                              .Concat(result.Unrecovered.Keys)
                              .Select(static k => int.TryParse(k[..k.IndexOf('/')], out int c) ? c : -1)
                              .Where(static c => c >= 0 && c != HardSectorDecoder.NO_CYLINDER)
                              .Distinct()
                              .ToArray();

            return new TrackSample(result.Statistics.Rpm, result.CellTime, result.Statistics.BandFit,
                                   result.Fields.Count,
                                   result.Decoder?.Code.Family ?? result.Statistics.Family,
                                   revolutions.Count > 0 ? revolutions[0].SectorHoles.Length : 0);
        }

        return null;
    }
}