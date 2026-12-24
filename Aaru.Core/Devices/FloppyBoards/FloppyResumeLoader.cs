// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FloppyResumeLoader.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Devices.
//
// --[ Description ] ----------------------------------------------------------
//
//     Reads the resume file of a floppy dump, and checks it matches what is asked for.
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
using System.IO;
using File = System.IO.File;
using System.Text.Json;
using Aaru.CommonTypes;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Metadata;
using Aaru.CommonTypes.Structs;
using Aaru.Images;
using Aaru.Localization;
using Aaru.Logging;
using Sentry;
using SpectreMarkup = global::Spectre.Console.Markup;

namespace Aaru.Core.Devices.FloppyBoards;

/// <summary>What a floppy dump is asked for, as far as its resume file is concerned</summary>
/// <param name="OutputPath">Path of the image</param>
/// <param name="OutputPrefix">Path of the image without its extension, which the resume file is named from</param>
/// <param name="Resume">Whether the dump resumes a previous one</param>
/// <param name="Force">Whether options differing from those of the previous dump are accepted without asking</param>
/// <param name="AaruFormat">Whether the image is AaruFormat, which is appended to; others are copied forward</param>
/// <param name="Drive">Drive asked for, -1 for any</param>
/// <param name="FirstTrack">First track</param>
/// <param name="LastTrack">Last track asked for, -1 to find it</param>
/// <param name="LastTrackResolved">Last track the dump starts with: the standard one if it is to be found</param>
/// <param name="Heads">Heads asked for, 0 for as many as the drive has</param>
/// <param name="Revolutions">Revolutions of each track</param>
/// <param name="Step">Stepping</param>
/// <param name="Density">Density line</param>
/// <param name="Packed">Flux packing</param>
/// <param name="Tries">Reads of each track</param>
public sealed record FloppyResumeRequest(
    string            OutputPath,
    string            OutputPrefix,
    bool              Resume,
    bool              Force,
    bool              AaruFormat,
    int               Drive,
    int               FirstTrack,
    int               LastTrack,
    ushort            LastTrackResolved,
    int               Heads,
    int               Revolutions,
    FloppyStepping    Step,
    FloppyDensityLine Density,
    FloppyFluxPacking Packed,
    int               Tries);

/// <summary>Reads the resume file of a floppy dump, and checks it matches what is asked for</summary>
public static class FloppyResumeLoader
{
    const string MODULE_NAME = "Floppy resume";

    /// <summary>
    ///     Reads the resume file of a floppy dump, if the user resumes one: the image it is for must be there and
    ///     readable, and options differing from those it was dumped with are asked about, unless forced. An image
    ///     with no resume file is not overwritten.
    /// </summary>
    /// <param name="request">What the dump is asked for</param>
    /// <param name="user">Whoever is told what is wrong, and asked about options that differ</param>
    /// <param name="resume">The resume file, <c>null</c> if the dump starts anew</param>
    /// <returns>Error number; the user has been told what went wrong</returns>
    public static ErrorNumber Load(FloppyResumeRequest request, IFloppyBoardUser user, out Resume resume)
    {
        resume = null;
        string resumePath = request.OutputPrefix + ".resume.json";

        if(request.Resume && File.Exists(resumePath))
        {
            try
            {
                using FileStream fs = new(resumePath, FileMode.Open, FileAccess.Read);

                resume = (JsonSerializer.Deserialize(fs, typeof(ResumeJson), ResumeJsonContext.Default) as ResumeJson)
                       ?.Resume;
            }
            catch(Exception ex)
            {
                SentrySdk.CaptureException(ex);
                user.Error(UI.Incorrect_resume_file_not_continuing);

                return ErrorNumber.InvalidResume;
            }

            if(resume?.Floppy is null)
            {
                user.Error(UI.Floppy_resume_file_not_of_a_floppy_dump_WithMarkup);

                return ErrorNumber.InvalidResume;
            }
        }

        FloppyResume floppy = resume?.Floppy;
        bool resuming = floppy is not null && (floppy.Dumped is { Count: > 0 } || floppy.Failed is { Count: > 0 });

        if(!resuming)
        {
            if(!File.Exists(request.OutputPath)) return ErrorNumber.NoError;

            user.Error(UI.Output_file_already_exists);

            return ErrorNumber.FileExists;
        }

        if(!File.Exists(request.OutputPath))
        {
            user.Error(string.Format(UI.Floppy_resume_image_0_missing_WithMarkup,
                                     SpectreMarkup.Escape(request.OutputPath)));

            return ErrorNumber.InvalidResume;
        }

        // AaruFormat appends to the image; other formats copy it forward, so it must be readable
        if(!request.AaruFormat && !FluxImageReadable(request.OutputPath))
        {
            if(!user.Confirm(UI.Floppy_resume_image_unreadable_start_over_Q)) return ErrorNumber.InvalidResume;

            File.Delete(request.OutputPath);
            File.Delete(resumePath);
            resume = null;

            return ErrorNumber.NoError;
        }

        List<(string option, string was, string now)> differences = Differences(request, floppy.Parameters);

        if(differences.Count == 0 || request.Force) return ErrorNumber.NoError;

        user.Status(UI.Floppy_resume_options_differ_WithMarkup);

        foreach((string option, string was, string now) in differences)
        {
            user.Status(string.Format(UI.Floppy_resume_option_0_was_1_now_2_WithMarkup,
                                      option,
                                      SpectreMarkup.Escape(was),
                                      SpectreMarkup.Escape(now)));
        }

        return user.Confirm(UI.Floppy_resume_continue_with_new_options_Q)
                   ? ErrorNumber.NoError
                   : ErrorNumber.InvalidResume;
    }

    /// <summary>The options a resumed dump is asked for that differ from those it was dumped with</summary>
    /// <param name="request">What the dump is asked for</param>
    /// <param name="saved">What the dump was started with</param>
    /// <returns>The options: their names, their saved values, and the values asked for</returns>
    public static List<(string option, string was, string now)> Differences(
        FloppyResumeRequest request, FloppyResumeParameters saved)
    {
        List<(string option, string was, string now)> differences = [];

        if(request.Drive >= 0 && saved.Unit != request.Drive)
            differences.Add(("--drive", $"{saved.Unit}", $"{request.Drive}"));

        if(saved.FirstTrack != request.FirstTrack)
            differences.Add(("--first-track", $"{saved.FirstTrack}", $"{request.FirstTrack}"));

        if(saved.LastTrack != request.LastTrackResolved || saved.FindLastTrack != request.LastTrack < 0)
        {
            differences.Add(("--last-track", saved.FindLastTrack ? "" : $"{saved.LastTrack}",
                             request.LastTrack < 0 ? "" : $"{request.LastTrack}"));
        }

        if(request.Heads > 0 && saved.Heads != request.Heads)
            differences.Add(("--heads", $"{saved.Heads}", $"{request.Heads}"));

        if(saved.Revolutions != request.Revolutions)
            differences.Add(("--revolutions", $"{saved.Revolutions}", $"{request.Revolutions}"));

        // Resume files of dumps before these options were there have them all as their defaults, and no tries
        if(saved.Step != request.Step)
            differences.Add(("--step", $"{saved.Step}".ToLowerInvariant(), $"{request.Step}".ToLowerInvariant()));

        if(saved.DensityLine != request.Density)
        {
            differences.Add(("--density", $"{saved.DensityLine}".ToLowerInvariant(),
                             $"{request.Density}".ToLowerInvariant()));
        }

        if(saved.PackingMode != request.Packed)
        {
            differences.Add(("--packed", $"{saved.PackingMode}".ToLowerInvariant(),
                             $"{request.Packed}".ToLowerInvariant()));
        }

        if(saved.Tries > 0 && saved.Tries != request.Tries)
            differences.Add(("--tries", $"{saved.Tries}", $"{request.Tries}"));

        return differences;
    }

    /// <summary>Whether an image of flux captures opens and lists them, as copying it forward needs</summary>
    /// <param name="path">Path of the image</param>
    /// <returns><c>true</c> if it does</returns>
    public static bool FluxImageReadable(string path)
    {
        try
        {
            IFilter filter = PluginRegister.Singleton.GetFilter(path);

            return filter is not null                                                     &&
                   ImageFormat.Detect(filter) is IFluxImage image                          &&
                   image.Open(filter) == ErrorNumber.NoError                               &&
                   image.GetAllFluxCaptures(out List<FluxCapture> captures) == ErrorNumber.NoError &&
                   captures is not null;
        }
        catch(Exception ex)
        {
            AaruLogging.Debug(MODULE_NAME, "{0}", SpectreMarkup.Escape(ex.Message));

            return false;
        }
    }
}