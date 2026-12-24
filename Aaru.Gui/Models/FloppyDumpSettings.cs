// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FloppyDumpSettings.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI models.
//
// --[ Description ] ----------------------------------------------------------
//
//     What the floppy dump window asks for, and the options of the floppy dumper made from it.
//
// --[ License ] --------------------------------------------------------------
//
//     This program is free software: you can redistribute it and/or modify
//     it under the terms of the GNU General public License as
//     published by the Free Software Foundation, either version 3 of the
//     License, or (at your option) any later version.
//
//     This program is distributed in the hope that it will be useful,
//     but WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//     GNU General public License for more details.
//
//     You should have received a copy of the GNU General public License
//     along with this program.  If not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/
using System;
using System.Collections.Generic;
using System.IO;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Core.Devices.Dumping;
using Aaru.Core.Devices.FloppyBoards;
using Aaru.Core.Logging;
using Aaru.Flux.Recovery;
using Aaru.Images;
using Aaru.Localization;
using Spectre.Console;
using Resume = Aaru.CommonTypes.Metadata.Resume;

namespace Aaru.Gui.Models;

/// <summary>
///     What the floppy dump window asks for: every floppy option of the <c>media dump</c> command, with the
///     command's defaults and checks, and the options the floppy dumper takes made from them
/// </summary>
internal sealed class FloppyDumpSettings
{
    /// <summary>Path of the output image</summary>
    public string OutputPath { get; set; }

    /// <summary>Whether the output image is AaruFormat, which holds flux, bitstreams and sectors at once</summary>
    public bool AaruFormat { get; set; } = true;

    /// <summary>Whether the output image can hold flux, which a floppy dump always keeps</summary>
    public bool FormatHoldsFlux { get; set; } = true;

    /// <summary>Options of the output image, as the command's <c>-O</c> takes them</summary>
    public string FormatOptions { get; set; }

    /// <summary>Drive of the board to dump, -1 for the one holding a disk</summary>
    public int Drive { get; set; } = -1;

    /// <summary>First physical track</summary>
    public int FirstTrack { get; set; }

    /// <summary>Last physical track, -1 to find it</summary>
    public int LastTrack { get; set; } = -1;

    /// <summary>Heads to read, 0 for as many as the disk is recorded on</summary>
    public int Heads { get; set; }

    /// <summary>Revolutions captured of each track</summary>
    public int Revolutions { get; set; } = 5;

    /// <summary>Reads tried of a track whose flux comes too fast</summary>
    public int Tries { get; set; } = 3;

    /// <summary>Retry passes, <c>null</c> to decide them automatically</summary>
    public int? RetryPasses { get; set; }

    /// <summary>Most retry passes when they are decided automatically</summary>
    public int MaxRetryPasses { get; set; } = Dump.DEFAULT_MAX_RETRY_PASSES;

    /// <summary>How the head steps</summary>
    public FloppyStepping Step { get; set; } = FloppyStepping.Auto;

    /// <summary>Level of the density line</summary>
    public FloppyDensityLine Density { get; set; } = FloppyDensityLine.Auto;

    /// <summary>When the board sends flux in Ma'at's packed encoding</summary>
    public FloppyFluxPacking Packed { get; set; } = FloppyFluxPacking.Auto;

    /// <summary>Manufacturer of the drive, to record with the dump</summary>
    public string DriveManufacturer { get; set; }

    /// <summary>Model of the drive, to record with the dump</summary>
    public string DriveModel { get; set; }

    /// <summary>Serial number of the drive, to record with the dump</summary>
    public string DriveSerial { get; set; }

    /// <summary>Size of the drive</summary>
    public FloppyDriveType DriveType { get; set; } = FloppyDriveType.Unknown;

    /// <summary>Decode the flux into bitstreams after dumping</summary>
    public bool DecodeBitstreams { get; set; } = true;

    /// <summary>Decode the flux into sectors after dumping</summary>
    public bool DecodeSectors { get; set; } = true;

    /// <summary>Reconstruct sectors no read gets right: voting, splicing and repair</summary>
    public bool Reconstruct { get; set; }

    /// <summary>Vote sectors across revolutions</summary>
    public bool Voting { get; set; }

    /// <summary>Splice sectors from parts of several revolutions</summary>
    public bool Splice { get; set; }

    /// <summary>Repair sectors with their check</summary>
    public bool Repair { get; set; }

    /// <summary>Also repair sectors whose check is weak; implies repair</summary>
    public bool RepairWeakChecks { get; set; }

    /// <summary>Do not use sequence detection</summary>
    public bool NoSequenceDetection { get; set; }

    /// <summary>Highest chance of a reconstructed sector being wrong that is accepted as data</summary>
    public double RiskThreshold { get; set; } = 1e-4;

    /// <summary>Resume a previous dump, if there is a resume file</summary>
    public bool Resume { get; set; } = true;

    /// <summary>Continue the dump whenever possible</summary>
    public bool Force { get; set; }

    /// <summary>Create the disc view of the dumped disk</summary>
    public bool CreateGraph { get; set; } = true;

    /// <summary>Height of the disc view, in pixels</summary>
    public int Dimensions { get; set; } = 1080;

    /// <summary>Play a sound when finished</summary>
    public bool Sound { get; set; } = true;

    /// <summary>Whether the flux is decoded into bitstreams: only AaruFormat holds them with the flux</summary>
    public bool Bitstreams => AaruFormat && DecodeBitstreams;

    /// <summary>Whether the flux is decoded into sectors: only AaruFormat holds them with the flux</summary>
    public bool Sectors => AaruFormat && DecodeSectors;

    /// <summary>The last track the dump starts with: the standard one if it is to be found</summary>
    public ushort LastTrackResolved =>
        (ushort)(LastTrack < 0 ? Math.Max(FloppyDrives.STANDARD_LAST_TRACK, FirstTrack) : LastTrack);

    /// <summary>
    ///     The path of the image without its extension, which the logs and the resume file are named from
    /// </summary>
    public string OutputPrefix => Path.Combine(Path.GetDirectoryName(OutputPath) ?? "",
                                               Path.GetFileNameWithoutExtension(OutputPath) ?? "");

    /// <summary>Checks the options as the command does</summary>
    /// <returns>What is wrong with them, as text for the user; <c>null</c> if nothing is</returns>
    public string Validate()
    {
        if(RetryPasses is < 0 or > ushort.MaxValue)
            return string.Format(UI.Retry_passes_must_be_between_0_and_1, 0, ushort.MaxValue);

        if(MaxRetryPasses is < 2 or > ushort.MaxValue)
            return string.Format(UI.Maximum_retry_passes_must_be_between_0_and_1, 2, ushort.MaxValue);

        if(Drive is < -1 or > 1                                       ||
           Heads is < 0 or > 2                                        ||
           Revolutions is < 1 or > FloppyDrives.MAX_REVOLUTIONS       ||
           Tries is < 1 or > FloppyDrives.MAX_FLOPPY_TRIES            ||
           FirstTrack < 0                                             ||
           LastTrack < -1                                             ||
           LastTrack >= 0 && FirstTrack > LastTrack                   ||
           LastTrack > byte.MaxValue)
            return Markup.Remove(UI.Floppy_dump_options_out_of_range_WithMarkup);

        if(!FormatHoldsFlux) return UI.Decode_output_cannot_hold_flux;

        if((Bitstreams || Sectors) && RiskThreshold is <= 0 or >= 1 or double.NaN)
            return UI.Risk_threshold_must_be_between_0_and_1;

        return null;
    }

    /// <summary>
    ///     The recovery techniques the decoding uses: those that can keep a wrong sector are off unless asked for
    /// </summary>
    /// <returns>The recovery options</returns>
    public RecoveryOptions ToRecovery() => new()
    {
        Voting            = Reconstruct || Voting,
        Splice            = Reconstruct || Splice,
        Repair            = Reconstruct || Repair || RepairWeakChecks,
        RepairWeakChecks  = RepairWeakChecks,
        SequenceDetection = !NoSequenceDetection,
        RiskThreshold     = RiskThreshold
    };

    /// <summary>The options of the floppy dumper</summary>
    /// <param name="unit">Drive to dump</param>
    /// <returns>The floppy dump options</returns>
    public FloppyDumpOptions ToFloppyOptions(byte unit) => new(unit,
                                                                (ushort)FirstTrack,
                                                                LastTrackResolved,
                                                                (byte)Heads,
                                                                (ushort)Revolutions,
                                                                (ushort)Tries,
                                                                LastTrack < 0,
                                                                Bitstreams,
                                                                Sectors,
                                                                ToRecovery(),
                                                                Step,
                                                                Density,
                                                                Packed,
                                                                (ushort?)RetryPasses,
                                                                (ushort)MaxRetryPasses);

    /// <summary>The options of the dump</summary>
    /// <param name="boardPath">Path of the board as opened</param>
    /// <param name="unit">Drive to dump</param>
    /// <param name="formatOptions">Parsed options of the output image</param>
    /// <param name="resume">The resume file, <c>null</c> to start anew</param>
    /// <returns>The dump options</returns>
    public DumpOptions ToDumpOptions(string boardPath, byte unit, Dictionary<string, string> formatOptions,
                                     Resume resume) => new()
    {
        DevicePath        = boardPath,
        Force             = Force,
        CreateGraph       = CreateGraph,
        Dimensions        = (uint)Dimensions,
        OutputPrefix      = OutputPrefix,
        OutputPath        = OutputPath,
        FormatOptions     = formatOptions,
        DriveManufacturer = DriveManufacturer,
        DriveModel        = DriveModel,
        DriveSerial       = DriveSerial,
        DriveType         = DriveType,
        ErrorLog          = new ErrorLog(OutputPrefix + ".error.log"),
        DoResume          = Resume,
        Resume            = resume,
        Floppy            = ToFloppyOptions(unit)
    };

    /// <summary>What the resume file loader needs to know of the dump</summary>
    /// <returns>The request</returns>
    public FloppyResumeRequest ToResumeRequest() => new(OutputPath,
                                                         OutputPrefix,
                                                         Resume,
                                                         Force,
                                                         AaruFormat,
                                                         Drive,
                                                         FirstTrack,
                                                         LastTrack,
                                                         LastTrackResolved,
                                                         Heads,
                                                         Revolutions,
                                                         Step,
                                                         Density,
                                                         Packed,
                                                         Tries);
}