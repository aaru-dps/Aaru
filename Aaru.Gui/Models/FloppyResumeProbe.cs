// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FloppyResumeProbe.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI models.
//
// --[ Description ] ----------------------------------------------------------
//
//     Looks for the resume file of a floppy dump.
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
using System.IO;
using File = System.IO.File;
using System.Text.Json;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Metadata;

namespace Aaru.Gui.Models;

/// <summary>What the resume file next to an image holds</summary>
internal enum FloppyResumeState
{
    /// <summary>There is no resume file</summary>
    None,
    /// <summary>A resume file of a floppy dump that has dumped, or failed to dump, tracks</summary>
    Floppy,
    /// <summary>A resume file of a floppy dump that has not got anywhere yet</summary>
    FloppyEmpty,
    /// <summary>A resume file of something else than a floppy dump</summary>
    Other,
    /// <summary>A resume file that cannot be read</summary>
    Invalid
}

/// <summary>Looks for the resume file of a floppy dump</summary>
internal static class FloppyResumeProbe
{
    /// <summary>Tells what the resume file of an image holds</summary>
    /// <param name="outputPrefix">Path of the image without its extension</param>
    /// <returns>What the resume file holds</returns>
    public static FloppyResumeState Probe(string outputPrefix)
    {
        if(string.IsNullOrEmpty(outputPrefix)) return FloppyResumeState.None;

        string path = outputPrefix + ".resume.json";

        if(!File.Exists(path)) return FloppyResumeState.None;

        try
        {
            using FileStream fs = new(path, FileMode.Open, FileAccess.Read);

            FloppyResume floppy = (JsonSerializer.Deserialize(fs, typeof(ResumeJson), ResumeJsonContext.Default) as
                                       ResumeJson)?.Resume?.Floppy;

            if(floppy is null) return FloppyResumeState.Other;

            return floppy.Dumped is { Count: > 0 } || floppy.Failed is { Count: > 0 }
                       ? FloppyResumeState.Floppy
                       : FloppyResumeState.FloppyEmpty;
        }
        catch(Exception)
        {
            return FloppyResumeState.Invalid;
        }
    }
}