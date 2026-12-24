// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Read.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Reads Catweasel raw capture sets.
//
// --[ License ] --------------------------------------------------------------
//
//     This library is free software; you can redistribute it and/or modify
//     it under the terms of the GNU Lesser General Public License as
//     published by the Free Software Foundation; either version 2.1 of the
//     License, or (at your option) any later version.
//
//     This library is distributed in the hope that it will be useful, but
//     WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU
//     Lesser General Public License for more details.
//
//     You should have received a copy of the GNU Lesser General Public
//     License along with this library; if not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class CatweaselRaw
{
#region IFluxImage Members

    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        if(!Identify(imageFilter)) return ErrorNumber.InvalidArgument;

        // Every capture of the folder, by track, side and read; the same capture compressed and not taken once
        SortedDictionary<(int track, int side, int read), string> files = new();

        foreach(string file in Directory.EnumerateFiles(imageFilter.ParentFolder))
        {
            Match match = _fileName.Match(Path.GetFileName(file));

            if(!match.Success) continue;

            files.TryAdd((int.Parse(match.Groups["track"].Value), int.Parse(match.Groups["side"].Value),
                          int.Parse(match.Groups["read"].Value)), file);
        }

        if(files.Count == 0) return ErrorNumber.NoSuchFile;

        List<(int track, int side, CaptureTicks ticks)> captures = [];

        foreach(KeyValuePair<(int track, int side, int read), string> file in files)
        {
            IFilter filter = PluginRegister.Singleton.GetFilter(file.Value);

            if(filter is null) return ErrorNumber.InvalidArgument;

            Stream stream  = filter.GetDataForkStream();
            byte[] samples = new byte[stream.Length];
            stream.Position = 0;
            stream.EnsureRead(samples, 0, samples.Length);

            CaptureTicks ticks = CatweaselSamples.Decode(samples);

            AaruLogging.Debug(MODULE_NAME, "Track {0}, side {1}, read {2}: {3} transitions, {4} index pulses",
                              file.Key.track, file.Key.side, file.Key.read, ticks.Data.Length, ticks.Index.Length);

            captures.Add((file.Key.track, file.Key.side, ticks));
        }

        // The files do not say the sample clock, that cw2dmk lets choose: the one that makes the revolutions turn as
        // drives do, FluxEngine's 7.0805 MHz if none was captured whole
        double clock = CatweaselSamples.GuessClock(captures.SelectMany(static c => c.ticks.Index.Skip(1))
                                                           .Select(static t => (ulong)t)) ??
                       CatweaselSamples.CLOCK_1X;

        ulong resolution = CatweaselSamples.Resolution(clock);

        AaruLogging.Debug(MODULE_NAME, "Sample clock {0} Hz, {1} ps", clock, resolution);

        _captures = new FluxCaptureStore();

        foreach((int track, int side, CaptureTicks ticks) in captures)
            _captures.Add((uint)side, (ushort)track, resolution, () => ticks);

        _imageInfo.Cylinders            = (uint)(_captures.MaxTrack + 1);
        _imageInfo.Heads                = (uint)(_captures.MaxHead  + 1);
        _imageInfo.MediaType            = MediaType.Unknown;
        _imageInfo.MetadataMediaType    = MetadataMediaType.BlockMedia;
        _imageInfo.CreationTime         = imageFilter.CreationTime;
        _imageInfo.LastModificationTime = imageFilter.LastWriteTime;

        return ErrorNumber.NoError;
    }

#endregion
}