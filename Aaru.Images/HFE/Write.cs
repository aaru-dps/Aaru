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
//     Writes HxC Floppy Emulator (HFE) images.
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
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Images;

[SuppressMessage("ReSharper", "UnusedType.Global")]
public sealed partial class HFE
{
#region IWritableBitstreamImage Members

    /// <inheritdoc />
    public bool Create(string path,            MediaType mediaType,       Dictionary<string, string> options, ulong sectors,
                       uint   negativeSectors, uint      overflowSectors, uint                       sectorSize)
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
        _imageInfo.MediaType = mediaType;
        IsWriting            = true;
        ErrorMessage         = null;

        return true;
    }

    /// <inheritdoc />
    /// <remarks>
    ///     HFE version 1 stores whole tracks of heads 0 and 1, from the index, at one bit rate for the whole disk, and
    ///     at most 32767 bytes a side: an extra-density track does not fit and is refused. It has no place for weak
    ///     masks, sources or provenance, which are not kept.
    /// </remarks>
    public ErrorNumber WriteBitstream(BitstreamInfo info, byte[] bits, uint[] indexOffsets, byte[] weakMask,
                                      BitstreamCellRun[] cellTimes, BitstreamSource[] sources, string provenance)
    {
        if(!IsWriting)
        {
            ErrorMessage = Localization.Image_is_not_opened_for_writing;

            return ErrorNumber.WriteError;
        }

        if(info.BitLength == 0 || bits is null || (ulong)bits.Length * 8 < info.BitLength)
        {
            ErrorMessage = Localization.Bitstream_has_fewer_bytes_than_its_length_needs;

            return ErrorNumber.InvalidArgument;
        }

        if(info.Head > 1)
        {
            ErrorMessage = Localization.HFE_stores_heads_0_and_1_only;

            return ErrorNumber.NotSupported;
        }

        if(info.SubTrack != 0)
        {
            ErrorMessage = Localization.HFE_stores_whole_tracks_only;

            return ErrorNumber.NotSupported;
        }

        if(info.Track > 255)
        {
            ErrorMessage = Localization.HFE_stores_at_most_256_tracks;

            return ErrorNumber.NotSupported;
        }

        if(indexOffsets?.Length > 1)
        {
            ErrorMessage = Localization.HFE_cannot_store_the_sector_holes_of_hard_sectored_tracks;

            return ErrorNumber.NotSupported;
        }

        if(cellTimes?.Select(static r => r.CellTime).Distinct().Count() > 1)
        {
            ErrorMessage = Localization.HFE_cannot_store_tracks_whose_cell_time_changes;

            return ErrorNumber.NotSupported;
        }

        ulong cellTime = info.NominalCellTime != 0 ? info.NominalCellTime : cellTimes?.FirstOrDefault().CellTime ?? 0;

        if(cellTime == 0)
        {
            ErrorMessage = Localization.HFE_needs_the_cell_time_of_the_track;

            return ErrorNumber.NotSupported;
        }

        uint sideLength = (info.BitLength + 7) / 8;

        if(sideLength > MAX_SIDE_LENGTH)
        {
            ErrorMessage = string.Format(Localization.HFE_track_0_head_1_needs_2_bytes_but_stores_at_most_3,
                                         info.Track,
                                         info.Head,
                                         sideLength,
                                         MAX_SIDE_LENGTH);

            return ErrorNumber.NotSupported;
        }

        ulong bitRate = (PICOSECONDS_PER_KBPS_CELL + cellTime / 2) / cellTime;

        if(bitRate is 0 or > ushort.MaxValue)
        {
            ErrorMessage = Localization.HFE_needs_the_cell_time_of_the_track;

            return ErrorNumber.NotSupported;
        }

        // One bit rate for the whole disk: tracks within 1% of the first one's
        if(_tracks.Count > 0)
        {
            ulong first = _tracks.Values.First().Info.NominalCellTime;

            if(Math.Abs((double)cellTime - first) > first / 100.0)
            {
                ErrorMessage = string.Format(Localization.HFE_stores_one_bit_rate_0_kbps_differs_from_1_kbps,
                                             bitRate,
                                             (PICOSECONDS_PER_KBPS_CELL + first / 2) / first);

                return ErrorNumber.NotSupported;
            }
        }

        // HFE tracks start at the index
        uint   index  = indexOffsets?.Length == 1 ? indexOffsets[0] : 0;
        byte[] stored = index == 0 ? bits[..(int)sideLength] : Rotate(bits, info.BitLength, index);

        // Cells past the bitstream's length are stored as no flux
        if(info.BitLength % 8 != 0) stored[^1] &= (byte)(0xFF << (int)(8 - info.BitLength % 8));

        BitstreamInfo kept = info;
        kept.NominalCellTime = cellTime;
        kept.IndexCount      = 1;
        kept.CellRunCount    = 0;
        kept.SourceCount     = 0;
        kept.Flags           = BitstreamFlags.None;
        kept.WriteSplice     = 0;

        _tracks[(info.Head, info.Track)] = new Track
        {
            Info       = kept,
            Bits       = stored,
            Provenance = provenance
        };

        ErrorMessage = null;

        return ErrorNumber.NoError;
    }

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

        int tracks = _tracks.Keys.Max(static k => k.track) + 1;
        int sides  = (int)_tracks.Keys.Max(static k => k.head) + 1;

        // Bytes of each side of each track; a missing side or track is as long as the most common one, and empty
        int common = _tracks.Values.GroupBy(static t => t.Bits.Length)
                            .OrderByDescending(static g => g.Count())
                            .First()
                            .Key;

        int[] lengths = new int[tracks];

        for(int t = 0; t < tracks; t++)
        {
            int length = 0;

            for(uint h = 0; h < sides; h++)
                if(_tracks.TryGetValue((h, (ushort)t), out Track track))
                    length = Math.Max(length, track.Bits.Length);

            lengths[t] = length == 0 ? common : length;
        }

        Track         reference = _tracks.Values.First();
        ulong         cellTime  = reference.Info.NominalCellTime;
        ushort        bitRate   = (ushort)((PICOSECONDS_PER_KBPS_CELL + cellTime / 2) / cellTime);
        double        period    = reference.Info.BitLength * (double)cellTime / 1e12;
        ushort        rpm       = period > 0 && 60 / period is >= 1 and <= 1000 ? (ushort)Math.Round(60 / period) : (ushort)0;
        HfeEncoding[] encodings = _tracks.Values.Select(static t => ToHfeEncoding(t.Info.Encoding)).ToArray();

        HfeEncoding encoding = encodings.GroupBy(static e => e).OrderByDescending(static g => g.Count()).First().Key;

        _header = new Header
        {
            signature              = _signature,
            formatRevision         = REVISION_1,
            numberOfTracks         = (byte)tracks,
            numberOfSides          = (byte)sides,
            trackEncoding          = encoding,
            bitRate                = bitRate,
            rpm                    = rpm,
            interfaceMode          = InterfaceModeFor(encoding, bitRate),
            writeProtected         = 1,
            trackListOffset        = 1,
            writeAllowed           = 0xFF,
            singleStep             = 0xFF,
            track0Side0AltEncoding = 0xFF,
            track0Side0Encoding    = HfeEncoding.Unknown,
            track0Side1AltEncoding = 0xFF,
            track0Side1Encoding    = HfeEncoding.Unknown
        };

        // Bitstreams imported from an HFE image get its header back, as far as it agrees with them
        ushort firstBlock = 0;

        if(HeaderFromProvenance(reference.Provenance, out _, out ushort originalFirst) is { } original &&
           original.bitRate == bitRate)
        {
            _header.rpm             = original.rpm;
            _header.interfaceMode   = original.interfaceMode;
            _header.writeProtected  = original.writeProtected;
            _header.writeAllowed    = original.writeAllowed;
            _header.singleStep      = original.singleStep;
            firstBlock              = originalFirst;

            if(original.numberOfSides is > 0 and <= 2 && original.numberOfSides > sides)
            {
                sides                  = original.numberOfSides;
                _header.numberOfSides = original.numberOfSides;
            }

            // HxC numbers some encodings Aaru does not tell apart: keep the original number when it means the same
            if(ToFloppyEncoding(original.trackEncoding) == ToFloppyEncoding(encoding))
                _header.trackEncoding = original.trackEncoding;
        }

        // Track 0 may use another encoding, as PC-98 and other disks do
        for(uint h = 0; h < sides; h++)
        {
            if(!_tracks.TryGetValue((h, 0), out Track track0)) continue;

            HfeEncoding track0Encoding = ToHfeEncoding(track0.Info.Encoding);

            if(track0Encoding == encoding) continue;

            if(h == 0)
            {
                _header.track0Side0AltEncoding = 0;
                _header.track0Side0Encoding    = track0Encoding;
            }
            else
            {
                _header.track0Side1AltEncoding = 0;
                _header.track0Side1Encoding    = track0Encoding;
            }
        }

        // HxC's reader takes the tracks to start this many blocks after the list, even when it fills its last block
        int listBlocks = tracks * 4 / BLOCK_SIZE + 1;
        int next       = Math.Max(1 + listBlocks, firstBlock);
        int start      = next;

        byte[] list = new byte[listBlocks * BLOCK_SIZE];
        Array.Fill(list, (byte)0xFF);

        for(int t = 0; t < tracks; t++)
        {
            int blocks = (lengths[t] + SIDE_CHUNK - 1) / SIDE_CHUNK;

            if(next > ushort.MaxValue)
            {
                ErrorMessage = Localization.Image_is_too_large_for_HFE;

                return false;
            }

            BitConverter.GetBytes((ushort)next).CopyTo(list, t * 4);
            BitConverter.GetBytes((ushort)(lengths[t] * 2)).CopyTo(list, t * 4 + 2);
            next += blocks;
        }

        byte[] headerBlock = new byte[BLOCK_SIZE];
        Array.Fill(headerBlock, (byte)0xFF);
        Marshal.StructureToByteArrayLittleEndian(_header).CopyTo(headerBlock, 0);

        _writingStream.Seek(0, SeekOrigin.Begin);
        _writingStream.Write(headerBlock, 0, headerBlock.Length);
        _writingStream.Write(list, 0, list.Length);

        // The list runs up to where the image the bitstreams came from had its first track
        byte[] unused = new byte[BLOCK_SIZE];
        Array.Fill(unused, (byte)0xFF);

        for(int b = 1 + listBlocks; b < start; b++) _writingStream.Write(unused, 0, BLOCK_SIZE);

        for(int t = 0; t < tracks; t++)
        {
            int    blocks = (lengths[t] + SIDE_CHUNK - 1) / SIDE_CHUNK;
            byte[] data   = new byte[blocks * BLOCK_SIZE];

            for(uint h = 0; h < sides; h++)
            {
                if(!_tracks.TryGetValue((h, (ushort)t), out Track track)) continue;

                // A side shorter than the track is made as long inside its longest gap, not padded at its end, so
                // fields across the index read across the join
                uint   cells = (uint)lengths[t] * 8;
                byte[] side  = track.Info.BitLength < cells ? Fit(track.Bits, track.Info.BitLength, cells)
                                                            : (byte[])track.Bits.Clone();

                ReverseBits(side);

                // Each side pads as the side it was imported from did, else as HxC does
                int sidePad = HeaderFromProvenance(track.Provenance, out int trackPad, out _) is not null ? trackPad : -1;

                for(int k = 0; k * SIDE_CHUNK < lengths[t]; k++)
                {
                    int count = Math.Clamp(side.Length - k * SIDE_CHUNK, 0, SIDE_CHUNK);
                    int at    = k * BLOCK_SIZE + (int)h * SIDE_CHUNK;

                    if(count > 0) Array.Copy(side, k * SIDE_CHUNK, data, at, count);

                    // As HxC does, the rest of the side repeats its last two bytes, the gap that ends the track, unless the
                    // image it came from filled it with one byte
                    for(int p = count; p < SIDE_CHUNK && side.Length >= 2; p++)
                        data[at + p] = sidePad >= 0
                                           ? (byte)(sidePad >> 8 * ((p - count) % 2))
                                           : side[side.Length - 2 + (k * SIDE_CHUNK + p - side.Length) % 2];
                }
            }

            _writingStream.Write(data, 0, data.Length);
        }

        _writingStream.SetLength(_writingStream.Position);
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

    /// <summary>The interface the emulator presents for a disk of that encoding and bit rate.</summary>
    static HfeInterfaceMode InterfaceModeFor(HfeEncoding encoding, ushort bitRate) => encoding switch
    {
        HfeEncoding.AmigaMfm => bitRate > 400 ? HfeInterfaceMode.AmigaHd : HfeInterfaceMode.AmigaDd,
        _ => bitRate switch
             {
                 >= 800 => HfeInterfaceMode.IbmPcEd,
                 >= 400 => HfeInterfaceMode.IbmPcHd,
                 _      => HfeInterfaceMode.IbmPcDd
             }
    };
}