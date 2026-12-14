// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Decode.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes the tracks of a floppy dump as they are dumped, and writes the
//     bitstreams, sectors or both into the same image when the dump ends,
//     when the user asks for it.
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
using Aaru.CommonTypes;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.Images;
using Aaru.Localization;
using Aaru.Logging;

namespace Aaru.Core.Devices.Dumping;

partial class Dump
{
    /// <summary>The decode of the tracks, as they are dumped; <c>null</c> if decoding was not asked for</summary>
    volatile Image.Decode _floppyDecode;

    /// <summary>Whether the user asked to decode the floppy dump's flux</summary>
    bool FloppyDecodeAsked => _floppy.DecodeBitstreams || _floppy.DecodeSectors;

    /// <summary>
    ///     Starts decoding the tracks as they are dumped, when decoding is asked for: they are decoded in the
    ///     background, and written into the image once the dump ends. Only AaruFormat holds flux, bitstreams and
    ///     sectors at once.
    /// </summary>
    void StartFloppyDecode()
    {
        if(!FloppyDecodeAsked || _outputPlugin is not AaruFormat) return;

        Image.Decode decode   = new(_floppy.DecodeBitstreams, _floppy.DecodeSectors, _floppy.Recovery);
        long         progress = 0;

        decode.UpdateStatus         += text => UpdateStatus?.Invoke(text);
        decode.ErrorMessage         += text => ErrorMessage?.Invoke(text);
        decode.StoppingErrorMessage += text => ErrorMessage?.Invoke(text);
        decode.TrackDecoded         += track => TrackDecoded?.Invoke(track);
        decode.InitProgress         += () => InitProgress?.Invoke();
        decode.EndProgress          += () => EndProgress?.Invoke();

        // Tracks may be decoded many at a time: the progress shown only goes forward
        decode.UpdateProgress += (text, current, maximum) =>
        {
            lock(decode)
            {
                if(current < progress && current > 1) return;

                progress = current;
                UpdateProgress?.Invoke(text, current, maximum);
            }
        };

        _floppyDecode = decode;
    }

    /// <summary>Gives a track just dumped, every capture of it, to be decoded in the background</summary>
    void DecodeFloppyTrack(uint head, ushort track, ulong resolution, List<(byte[] index, byte[] data)> captures)
    {
        // Captures are written numbered in the order they were read
        _floppyDecode?.AddTrack(head, track, 0, resolution,
                                captures.Select(static (c, i) => ((uint)i, c.index, c.data)).ToArray());
    }

    /// <summary>
    ///     Writes what was decoded of the tracks dumped into the image, still open: sectors, bitstreams or both, as
    ///     asked, and the media type they are known as. The flux dumped stays in the image whatever happens.
    /// </summary>
    /// <returns>User sectors written, 0 if none</returns>
    ulong WriteFloppyDecoded()
    {
        if(_floppyDecode is not { } decode || _outputPlugin is not AaruFormat output) return 0;

        UpdateStatus?.Invoke(Localization.Core.Floppy_decoding_flux_dumped_WithMarkup);

        // The drive's size tells apart media types of the same geometry: the first one known, as image decode takes it
        FloppyDriveType driveType = (FloppyResumed is null ? [] : _resume.Tries)
                                   .Select(static h => h.DriveType)
                                   .Append(_drive.Type == FloppyDriveType.Unknown ? null : _drive.Type)
                                   .FirstOrDefault(static t => t is not null) ??
                                    FloppyDriveType.Unknown;

        ErrorNumber errno;
        ulong       userSectors = 0;

        try
        {
            errno = decode.WriteDumped(output, driveType, out userSectors);
        }
        catch(Exception ex)
        {
            ErrorMessage?.Invoke(string.Format(Localization.Core.Error_0, ex.Message));
            AaruLogging.Exception(ex, Localization.Core.Error_0, ex.Message);
            errno = ErrorNumber.UnexpectedException;
        }

        switch(errno)
        {
            case ErrorNumber.NoError:
                UpdateStatus?.Invoke(Localization.Core.Floppy_decoded_into_image_WithMarkup);

                return userSectors;
            case ErrorNumber.Canceled:
                return 0;
            default:
                ErrorMessage?.Invoke(Localization.Core.Floppy_not_decoded_flux_kept_WithMarkup);

                return 0;
        }
    }

    /// <summary>
    ///     Gives the dump hardware that names no sectors the user sectors decoded: the drive read them all, as image
    ///     decode records it
    /// </summary>
    static void SetDecodedExtents(List<DumpHardware> hardware, ulong userSectors)
    {
        if(userSectors == 0) return;

        foreach(DumpHardware entry in hardware.Where(static h => h.Extents is not { Count: > 0 }))
        {
            entry.Extents =
            [
                new Extent
                {
                    Start = 0,
                    End   = userSectors - 1
                }
            ];
        }
    }
}