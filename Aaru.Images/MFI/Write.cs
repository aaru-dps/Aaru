// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Write.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Writes MAME floppy images (MFI).
//
// --[ License ] --------------------------------------------------------------
//
//     Permission is hereby granted, free of charge, to any person obtaining a
//     copy of this software and associated documentation files (the
//     "Software"), to deal in the Software without restriction, including
//     without limitation the rights to use, copy, modify, merge, publish,
//     distribute, sublicense, and/or sell copies of the Software, and to
//     permit persons to whom the Software is furnished to do so, subject to
//     the following conditions:
//
//     The above copyright notice and this permission notice shall be included
//     in all copies or substantial portions of the Software.
//
//     THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS
//     OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF
//     MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT.
//     IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY
//     CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT,
//     TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE
//     SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using Aaru.CommonTypes;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Flux;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Images;

[SuppressMessage("ReSharper", "UnusedType.Global")]
public sealed partial class MFI
{
#region IWritableFluxImage Members

    /// <inheritdoc />
    public bool Create(string path, MediaType mediaType, Dictionary<string, string> options, ulong sectors,
                       uint   negativeSectors, uint overflowSectors, uint sectorSize)
    {
        try
        {
            _writingStream = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
        }
        catch(IOException ex)
        {
            ErrorMessage = string.Format(Localization.Could_not_create_new_image_file_exception_0, ex.Message);
            AaruLogging.Exception(ex, Localization.Could_not_create_new_image_file_exception_0, ex.Message);

            return false;
        }

        _tracks.Clear();
        _writingMedia        = MediaTypeToCode(mediaType);
        _imageInfo.MediaType = mediaType;
        IsWriting            = true;
        ErrorMessage         = null;

        return true;
    }

    /// <inheritdoc />
    /// <remarks>
    ///     MFI stores one turn per track, from the index, as angles: the first whole turn of the first capture is kept,
    ///     its reversals placed in it by their time from its start, and other captures of the track are refused. A
    ///     hard-sectored turn starts at the sector hole after the index hole.
    /// </remarks>
    public ErrorNumber WriteFluxCapture(ulong  indexResolution, ulong  dataResolution, byte[] indexBuffer,
                                        byte[] dataBuffer,      uint   head,           ushort track, byte subTrack,
                                        uint   captureIndex)
    {
        if(!IsWriting)
        {
            ErrorMessage = Localization.Tried_to_write_on_a_non_writable_image;

            return ErrorNumber.WriteError;
        }

        if(head >= MAX_HEADS || track >= MAX_CYLINDERS || subTrack > 3)
        {
            ErrorMessage = string.Format(Localization.MFI_cannot_store_track_0_head_1_sub_track_2,
                                         track,
                                         head,
                                         subTrack);

            return ErrorNumber.NotSupported;
        }

        if(_tracks.ContainsKey((head, track, subTrack)))
        {
            ErrorMessage = string.Format(Localization.MFI_stores_one_turn_per_track_0_head_1_sub_track_2,
                                         track,
                                         head,
                                         subTrack);

            return ErrorNumber.NotSupported;
        }

        if(dataResolution == 0 || indexResolution == 0)
        {
            ErrorMessage = Localization.MFI_flux_resolution_cannot_be_zero;

            return ErrorNumber.InvalidArgument;
        }

        double[] pulses      = Times(FluxCodec.Decode(indexBuffer ?? []), indexResolution);
        double[] transitions = Times(FluxCodec.Decode(dataBuffer  ?? []), dataResolution);

        if(!FindTurn(pulses, out double start, out double end, out uint sectors))
        {
            ErrorMessage = string.Format(Localization.MFI_needs_a_whole_turn_track_0_head_1_sub_track_2,
                                         track,
                                         head,
                                         subTrack);

            return ErrorNumber.NotSupported;
        }

        List<uint> positions = [];
        double     turn      = end - start;

        foreach(double time in transitions)
        {
            if(time < start) continue;

            if(time >= end) break;

            uint position = (uint)Math.Round((time - start) * TURN / turn);

            // Two reversals rounded to the same place are kept apart
            if(positions.Count > 0 && position <= positions[^1]) position = positions[^1] + 1;

            if(position >= TURN) break;

            positions.Add(position);
        }

        _tracks[(head, track, subTrack)] = new Track
        {
            Positions = positions.ToArray(),
            Sectors   = sectors
        };

        ErrorMessage = null;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber WriteFluxIndexCapture(ulong resolution, byte[] index, uint head, ushort track, byte subTrack,
                                             uint  captureIndex) => ErrorNumber.NotImplemented;

    /// <inheritdoc />
    public ErrorNumber WriteFluxDataCapture(ulong resolution, byte[] data, uint head, ushort track, byte subTrack,
                                            uint  captureIndex) => ErrorNumber.NotImplemented;

    /// <inheritdoc />
    public bool Close()
    {
        if(!IsWriting)
        {
            ErrorMessage = Localization.Image_is_not_opened_for_writing;

            return false;
        }

        if(_tracks.Count == 0)
        {
            ErrorMessage = Localization.There_are_no_tracks_to_write;

            return false;
        }

        uint cylinders = (uint)_tracks.Keys.Max(static k => k.track) + 1;
        uint heads     = _tracks.Keys.Max(static k => k.head)        + 1;

        // Quarter tracks if any is at a quarter step, half tracks if any is at a half step
        int resolution = _tracks.Keys.Any(static k => k.subTrack % 2 == 1) ? 2
                         : _tracks.Keys.Any(static k => k.subTrack == 2)    ? 1
                                                                            : 0;

        uint variant = _writingMedia.Variant;
        uint holes   = _tracks.Values.Max(static t => t.Sectors);

        if(holes > 1) variant = HardSectoredVariant(holes, heads, variant);

        _header = new Header
        {
            signature  = _signature,
            cylinders  = cylinders | (uint)resolution << RESOLUTION_SHIFT,
            heads      = heads,
            formFactor = _writingMedia.FormFactor,
            variant    = variant
        };

        int    entries = (int)((cylinders << resolution) * heads);
        byte[] table   = new byte[entries * ENTRY_SIZE];
        long   offset  = HEADER_SIZE + table.Length;
        int    e       = 0;

        _writingStream.Seek(offset, SeekOrigin.Begin);

        for(uint quarter = 0; quarter < cylinders << 2; quarter += 4u >> resolution)
        {
            for(uint head = 0; head < heads; head++, e++)
            {
                if(!_tracks.TryGetValue((head, (ushort)(quarter >> 2), (byte)(quarter & 3)), out Track track) ||
                   track.Positions.Length == 0)
                    continue;

                // Each word is the position's delta from the previous one, the type 0 of a flux reversal
                uint[] words      = Deltas(track.Positions);
                byte[] compressed = Compress(words);

                Entry entry = new()
                {
                    offset           = (uint)offset,
                    compressedSize   = (uint)compressed.Length,
                    uncompressedSize = (uint)words.Length * 4,
                    writeSplice      = 0
                };

                Marshal.StructureToByteArrayLittleEndian(entry).CopyTo(table, e * ENTRY_SIZE);
                _writingStream.Write(compressed, 0, compressed.Length);
                offset += compressed.Length;
            }
        }

        _writingStream.Seek(0, SeekOrigin.Begin);
        _writingStream.Write(Marshal.StructureToByteArrayLittleEndian(_header), 0, HEADER_SIZE);
        _writingStream.Write(table, 0, table.Length);
        _writingStream.SetLength(offset);
        _writingStream.Flush();
        _writingStream.Close();

        IsWriting    = false;
        ErrorMessage = null;

        return true;
    }

    /// <inheritdoc />
    public bool SetImageInfo(ImageInfo imageInfo) => true;

    /// <inheritdoc />
    public bool SetDumpHardware(List<DumpHardware> dumpHardware) => false;

    /// <inheritdoc />
    public bool SetMetadata(Metadata metadata) => false;

#endregion

    /// <summary>Times, in picoseconds from the capture start, of a stream of tick counts</summary>
    static double[] Times(uint[] ticks, ulong resolution)
    {
        double[] times = new double[ticks.Length];
        double   time  = 0;

        for(int i = 0; i < ticks.Length; i++)
        {
            time     += ticks[i] * (double)resolution;
            times[i] =  time;
        }

        return times;
    }
}