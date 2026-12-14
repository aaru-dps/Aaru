// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DiscView.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Draws the view of a floppy dump once it is done.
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
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Core.Graphics;
using Aaru.Logging;
using Spectre.Console;

namespace Aaru.Core.Devices.Dumping;

partial class Dump
{
    /// <summary>
    ///     Draws the disc view of the floppy just dumped into <c>.graph.png</c>, as the other dumpers name their
    ///     graphs, when graphs are asked for: from the image written, its sectors where they are on the tracks if it
    ///     holds bitstreams, the density of its flux if it holds flux and no bitstreams, nothing if it holds sectors
    ///     alone. Nothing is drawn on screen.
    /// </summary>
    void WriteFloppyDiscView()
    {
        if(!_createGraph || _aborted || !File.Exists(_outputPath)) return;

        string path = $"{_outputPrefix}.graph.png";

        UpdateStatus?.Invoke(string.Format(Localization.Core.Drawing_disc_view_into_0_WithMarkup,
                                           Markup.Escape(path)));

        IBaseImage image = null;

        try
        {
            IFilter filter = PluginRegister.Singleton.GetFilter(_outputPath);
            if(filter is null) return;

            image = ImageFormat.Detect(filter);

            if(image is null || image.Open(filter) != ErrorNumber.NoError) return;

            DiscView view = DiscViewBuilder.FromImage(image);

            if(view is null) return;

            DiscViewPainter.WriteTo(view, (int)_dimensions, path);
        }
        catch(Exception ex)
        {
            ErrorMessage?.Invoke(string.Format(Localization.Core.Error_0, Markup.Escape(ex.Message)));
            AaruLogging.Exception(ex, Localization.Core.Error_0, ex.Message);
        }
        finally
        {
            (image as IBaseWritableImage)?.Close();
        }
    }
}