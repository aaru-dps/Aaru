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
//     Reads Catweasel flux files.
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

using System.IO;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class Catweasel
{
#region IFluxImage Members

    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();

        if(!ReadHeader(stream, out Header header)) return ErrorNumber.InvalidArgument;

        AaruLogging.Debug(MODULE_NAME, "header.creator = {0}",   header.creator);
        AaruLogging.Debug(MODULE_NAME, "header.fileType = {0}",  header.fileType);
        AaruLogging.Debug(MODULE_NAME, "header.version = {0}",   header.version);
        AaruLogging.Debug(MODULE_NAME, "header.clockRate = {0}", header.clockRate);
        AaruLogging.Debug(MODULE_NAME, "header.driveType = {0}", header.driveType);
        AaruLogging.Debug(MODULE_NAME, "header.cylinders = {0}", header.cylinders);
        AaruLogging.Debug(MODULE_NAME, "header.heads = {0}",     header.heads);
        AaruLogging.Debug(MODULE_NAME, "header.indexMark = {0}", header.indexMark);
        AaruLogging.Debug(MODULE_NAME, "header.step = {0}",      header.step);

        ulong resolution =
            CatweaselSamples.Resolution(header.clockRate == CLOCK_14MHZ
                                            ? CatweaselSamples.CLOCK_2X
                                            : CatweaselSamples.CLOCK_4X);

        _captures = new FluxCaptureStore();

        // A track for each cylinder and head, one read each, the cylinder in steps of the header's step
        long   position = HEADER_SIZE;
        byte[] buffer   = new byte[TRACK_HEADER_SIZE];

        for(int i = 0; i < header.cylinders * header.heads; i++)
        {
            if(position + TRACK_HEADER_SIZE > stream.Length)
            {
                AaruLogging.Error(Localization.Catweasel_file_is_truncated);

                return ErrorNumber.InvalidArgument;
            }

            stream.Position = position;
            stream.EnsureRead(buffer, 0, TRACK_HEADER_SIZE);
            TrackHeader track = Marshal.ByteArrayToStructureLittleEndian<TrackHeader>(buffer);

            if(track.length < TRACK_HEADER_SIZE || position + track.length > stream.Length)
            {
                AaruLogging.Error(Localization.Catweasel_file_is_truncated);

                return ErrorNumber.InvalidArgument;
            }

            byte[] samples = new byte[track.length - TRACK_HEADER_SIZE];
            stream.EnsureRead(samples, 0, samples.Length);

            ushort       physical = (ushort)(track.cylinder * header.step);
            CaptureTicks ticks    = CatweaselSamples.Decode(samples);

            AaruLogging.Debug(MODULE_NAME, "Cylinder {0} (track {1}), head {2}: {3} transitions, {4} index pulses",
                              track.cylinder, physical, track.head, ticks.Data.Length, ticks.Index.Length);

            _captures.Add(track.head, physical, resolution, () => ticks);
            position += track.length;
        }

        _imageInfo.Comments = StringHandlers.CToString(header.comment)?.Trim();

        if(string.IsNullOrEmpty(_imageInfo.Comments)) _imageInfo.Comments = null;

        _imageInfo.Version              = header.version.ToString();
        _imageInfo.Cylinders            = (uint)(_captures.MaxTrack + 1);
        _imageInfo.Heads                = header.heads;
        _imageInfo.MediaType            = MediaType.Unknown;
        _imageInfo.MetadataMediaType    = MetadataMediaType.BlockMedia;
        _imageInfo.CreationTime         = imageFilter.CreationTime;
        _imageInfo.LastModificationTime = imageFilter.LastWriteTime;

        return ErrorNumber.NoError;
    }

#endregion
}