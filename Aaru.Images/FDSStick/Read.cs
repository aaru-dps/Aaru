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
//     Reads FDSStick flux dumps of Famicom Disk System disks.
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
using System.Linq;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Flux;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class FdsStick
{
#region IFluxImage Members

    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        _sides = [];

        _imageInfo.CreationTime         = imageFilter.CreationTime;
        _imageInfo.LastModificationTime = imageFilter.LastWriteTime;
        _imageInfo.ImageSize            = 0;

        foreach((int side, string path) in FamicomDiskSide.SideFiles(imageFilter))
        {
            // Through the filter its compression needs
            IFilter sideFilter = path is null ? imageFilter : PluginRegister.Singleton.GetFilter(path);

            if(sideFilter is null) continue;

            string extension = Path.GetExtension(sideFilter.Filename ?? "");
            Stream stream    = sideFilter.GetDataForkStream();

            if(stream.Length is < MIN_SIDE_SIZE or > MAX_SIDE_SIZE) continue;

            byte[] bytes = new byte[stream.Length];
            stream.Seek(0, SeekOrigin.Begin);
            stream.EnsureRead(bytes, 0, bytes.Length);

            SideCapture capture = Decode(bytes, extension.Equals(".raw03", StringComparison.OrdinalIgnoreCase));

            if(capture is null)
            {
                AaruLogging.Debug(MODULE_NAME, Localization.FdsStick_side_0_holds_no_block_that_checks, side);

                continue;
            }

            AaruLogging.Debug(MODULE_NAME, Localization.FdsStick_side_0_1_intervals_2_ps_per_tick, side,
                              capture.Ticks.Length, capture.Resolution);

            _sides[side]          =  capture;
            _imageInfo.ImageSize  += (ulong)bytes.Length;
        }

        if(_sides.Count == 0) return ErrorNumber.InvalidArgument;

        int sides = _sides.Keys.Max() + 1;

        _imageInfo.Application       = "FDSStick";
        _imageInfo.MediaType         = MediaType.QuickDisk;
        _imageInfo.MetadataMediaType = MetadataMediaType.BlockMedia;
        _imageInfo.Heads             = (uint)Math.Min(2, sides);
        _imageInfo.Cylinders         = (uint)(sides + 1) / 2;
        _imageInfo.MediaTitle        = Path.GetFileNameWithoutExtension(imageFilter.Filename);

        return ErrorNumber.NoError;
    }

    /// <summary>The side of a head and track: side A is head 0 of track 0, B head 1, a second disk track 1</summary>
    static int SideOf(uint head, ushort track) => head > 1 ? -1 : track * 2 + (int)head;

    /// <summary>The flux of a capture, if the image has it</summary>
    SideCapture Capture(uint head, ushort track, byte subTrack, uint captureIndex) =>
        subTrack == 0 && captureIndex == 0 && _sides is not null &&
        _sides.TryGetValue(SideOf(head, track), out SideCapture capture)
            ? capture
            : null;

    /// <inheritdoc />
    public ErrorNumber CapturesLength(uint head, ushort track, byte subTrack, out uint length)
    {
        length = Capture(head, track, subTrack, 0) is null ? 0u : 1u;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxIndexResolution(uint      head, ushort track, byte subTrack, uint captureIndex,
                                               out ulong resolution) =>
        ReadFluxDataResolution(head, track, subTrack, captureIndex, out resolution);

    /// <inheritdoc />
    public ErrorNumber ReadFluxDataResolution(uint      head, ushort track, byte subTrack, uint captureIndex,
                                              out ulong resolution)
    {
        SideCapture capture = Capture(head, track, subTrack, captureIndex);
        resolution = capture?.Resolution ?? 0;

        return capture is null ? ErrorNumber.OutOfRange : ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxResolution(uint      head, ushort track, byte subTrack, uint captureIndex,
                                          out ulong indexResolution, out ulong dataResolution)
    {
        ErrorNumber errno = ReadFluxDataResolution(head, track, subTrack, captureIndex, out dataResolution);
        indexResolution = dataResolution;

        return errno;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxCapture(uint       head,            ushort    track, byte subTrack, uint captureIndex,
                                       out ulong  indexResolution, out ulong dataResolution, out byte[] indexBuffer,
                                       out byte[] dataBuffer)
    {
        indexBuffer = dataBuffer = null;

        ErrorNumber errno =
            ReadFluxResolution(head, track, subTrack, captureIndex, out indexResolution, out dataResolution);

        if(errno != ErrorNumber.NoError) return errno;

        errno = ReadFluxIndexCapture(head, track, subTrack, captureIndex, out indexBuffer);

        return errno != ErrorNumber.NoError
                   ? errno
                   : ReadFluxDataCapture(head, track, subTrack, captureIndex, out dataBuffer);
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxIndexCapture(uint       head, ushort track, byte subTrack, uint captureIndex,
                                            out byte[] buffer)
    {
        SideCapture capture = Capture(head, track, subTrack, captureIndex);
        buffer = null;

        if(capture is null) return ErrorNumber.OutOfRange;

        // A side has no index hole: it is read once, from where the drive starts reading to where it stops
        ulong total = 0;

        foreach(uint t in capture.Ticks) total += t;

        buffer = FluxCodec.Encode([0, (uint)Math.Min(total, uint.MaxValue)]);

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxDataCapture(uint head, ushort track, byte subTrack, uint captureIndex, out byte[] buffer)
    {
        SideCapture capture = Capture(head, track, subTrack, captureIndex);
        buffer = capture is null ? null : FluxCodec.Encode(capture.Ticks);

        return capture is null ? ErrorNumber.OutOfRange : ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber SubTrackLength(uint head, ushort track, out byte length)
    {
        length = Capture(head, track, 0, 0) is null ? (byte)0 : (byte)1;

        return length == 0 ? ErrorNumber.OutOfRange : ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber GetAllFluxCaptures(out List<FluxCapture> captures)
    {
        captures = [];

        if(_sides is null) return ErrorNumber.NotOpened;

        foreach(KeyValuePair<int, SideCapture> side in _sides)
        {
            captures.Add(new FluxCapture
            {
                Head            = (uint)(side.Key % 2),
                Track           = (ushort)(side.Key / 2),
                SubTrack        = 0,
                CaptureIndex    = 0,
                IndexResolution = side.Value.Resolution,
                DataResolution  = side.Value.Resolution
            });
        }

        return ErrorNumber.NoError;
    }

#endregion
}