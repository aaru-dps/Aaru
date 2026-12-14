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
//     Reads FluxCopy flux stream sets.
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

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class FluxCopy
{
#region IFluxImage Members

    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        if(!Identify(imageFilter)) return ErrorNumber.InvalidArgument;

        // Every stream of the folder, by track and side; the same stream compressed and not taken once
        SortedDictionary<(int track, int side), string> files = new();

        foreach(string file in Directory.EnumerateFiles(imageFilter.ParentFolder))
        {
            Match match = _fileName.Match(Path.GetFileName(file));

            if(!match.Success || !int.TryParse(match.Groups["track"].Value, out int track) ||
               track > ushort.MaxValue)
                continue;

            files.TryAdd((track, int.Parse(match.Groups["side"].Value) - 1), file);
        }

        if(files.Count == 0) return ErrorNumber.NoSuchFile;

        _captures = new FluxCaptureStore();

        foreach(KeyValuePair<(int track, int side), string> file in files)
        {
            IFilter filter = PluginRegister.Singleton.GetFilter(file.Value);

            if(filter is null) return ErrorNumber.InvalidArgument;

            Stream stream       = filter.GetDataForkStream();
            int    headerLength = HeaderLength(stream);

            if(headerLength < 0) return ErrorNumber.InvalidArgument;

            byte[] bytes = new byte[stream.Length];
            stream.Position = 0;
            stream.EnsureRead(bytes, 0, bytes.Length);

            string header = Encoding.Latin1.GetString(bytes, 0, headerLength).Trim();

            AaruLogging.Debug(MODULE_NAME, "Track {0}, side {1}, header: {2}", file.Key.track, file.Key.side, header);

            if(_imageInfo.Comments is null && header.Length > 0) _imageInfo.Comments = header;

            CaptureTicks? ticks = Decode(bytes.AsSpan(headerLength + 1));

            if(ticks is null)
            {
                AaruLogging.Error(Localization.FluxCopy_unknown_opcode_in_0, Path.GetFileName(file.Value));

                return ErrorNumber.NotSupported;
            }

            AaruLogging.Debug(MODULE_NAME, "{0} transitions, {1} index or sector holes", ticks.Value.Data.Length,
                              ticks.Value.Index.Length);

            CaptureTicks captured = ticks.Value;
            _captures.Add((uint)file.Key.side, (ushort)file.Key.track, RESOLUTION, () => captured);
        }

        _imageInfo.Cylinders            = (uint)(_captures.MaxTrack + 1);
        _imageInfo.Heads                = (uint)(_captures.MaxHead  + 1);
        _imageInfo.MediaType            = MediaType.Unknown;
        _imageInfo.MetadataMediaType    = MetadataMediaType.BlockMedia;
        _imageInfo.CreationTime         = imageFilter.CreationTime;
        _imageInfo.LastModificationTime = imageFilter.LastWriteTime;

        return ErrorNumber.NoError;
    }

#endregion

    /// <summary>Gets the ticks of a stream, after its header</summary>
    /// <remarks>
    ///     A byte from <see cref="MIN_INTERVAL" /> up is a flux interval of that many ticks; <see cref="OP_INDEX" /> is
    ///     an index or sector hole, at the time of the transition before; <see cref="OP_STOP" /> ends the stream. The
    ///     index hole of a hard-sectored disk is told from its sector holes by where it is, as FluxTrack does.
    /// </remarks>
    /// <returns>The ticks, <c>null</c> if the stream has a byte whose meaning is not known</returns>
    static CaptureTicks? Decode(ReadOnlySpan<byte> stream)
    {
        List<uint> data      = new(stream.Length);
        List<uint> index     = [];
        ulong      time      = 0;
        ulong      lastIndex = 0;

        foreach(byte b in stream)
        {
            switch(b)
            {
                case OP_STOP:
                    return new CaptureTicks(data.ToArray(), index.ToArray());
                case OP_INDEX:
                    index.Add((uint)(time - lastIndex));
                    lastIndex = time;

                    break;
                case < MIN_INTERVAL:
                    return null;
                default:
                    data.Add(b);
                    time += b;

                    break;
            }
        }

        return new CaptureTicks(data.ToArray(), index.ToArray());
    }
}