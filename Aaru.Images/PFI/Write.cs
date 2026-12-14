// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Write.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Writes PCE flux images (PFI).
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
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Aaru.CommonTypes;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Flux;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class Pfi
{
#region IWritableFluxImage Members

    /// <inheritdoc />
    public bool Create(string path, MediaType mediaType, Dictionary<string, string> options, ulong sectors,
                       uint negativeSectors, uint overflowSectors, uint sectorSize)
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

        _capturesToWrite.Clear();
        _imageInfo.MediaType = mediaType;
        _imageInfo.Comments  = null;
        IsWriting            = true;
        ErrorMessage         = null;

        return true;
    }

    /// <inheritdoc />
    /// <remarks>
    ///     PFI holds one capture per track, of any number of revolutions, its flux and index pulses at the same clock:
    ///     index pulses at another resolution are taken to the data's.
    /// </remarks>
    public ErrorNumber WriteFluxCapture(ulong  indexResolution, ulong dataResolution, byte[] indexBuffer,
                                        byte[] dataBuffer, uint head, ushort track, byte subTrack, uint captureIndex)
    {
        if(!IsWriting)
        {
            ErrorMessage = Localization.Tried_to_write_on_a_non_writable_image;

            return ErrorNumber.WriteError;
        }

        if(dataResolution == 0 || indexResolution == 0 && indexBuffer is { Length: > 0 })
        {
            ErrorMessage = Localization.SuperCardPro_flux_resolution_cannot_be_zero;

            return ErrorNumber.InvalidArgument;
        }

        if(subTrack != 0)
        {
            ErrorMessage = string.Format(Localization.PCE_cannot_store_track_0_head_1_sub_track_2,
                                         track,
                                         head,
                                         subTrack);

            return ErrorNumber.NotSupported;
        }

        if(captureIndex != 0 || _capturesToWrite.ContainsKey((head, track)))
        {
            ErrorMessage = string.Format(Localization.PFI_holds_one_capture_per_track_0_head_1, track, head);

            return ErrorNumber.NotSupported;
        }

        // Transitions no time apart are not stored
        uint[] flux = FluxCodec.Decode(dataBuffer ?? []).Where(static t => t != 0).ToArray();

        // The index pulses are stored as their positions, in the data's ticks
        uint[]      ticks = FluxCodec.Decode(indexBuffer ?? []);
        List<uint> index = [];
        UInt128    time  = 0;

        foreach(uint tick in ticks)
        {
            time += (UInt128)tick * indexResolution;

            UInt128 position = (time + dataResolution / 2) / dataResolution;

            if(position > uint.MaxValue)
            {
                ErrorMessage = string.Format(Localization.PFI_capture_of_track_0_head_1_is_too_long, track, head);

                return ErrorNumber.NotSupported;
            }

            index.Add((uint)position);
        }

        _capturesToWrite[(head, track)] = new CaptureToWrite
        {
            Clock = ClockOf(dataResolution),
            Index = index.ToArray(),
            Flux  = flux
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

        if(_capturesToWrite.Count == 0)
        {
            ErrorMessage = Localization.There_are_no_tracks_to_write;

            return false;
        }

        _writingStream.Seek(0, SeekOrigin.Begin);

        PceChunks.Write(_writingStream, CHUNK_PFI, new byte[4]);
        PceChunks.WriteComment(_writingStream, _imageInfo.Comments);

        // By cylinder, then head, as PCE writes them
        foreach(KeyValuePair<(uint head, ushort track), CaptureToWrite> pair in
                _capturesToWrite.OrderBy(static c => c.Key.track).ThenBy(static c => c.Key.head))
        {
            byte[] trak = new byte[12];
            BinaryPrimitives.WriteUInt32BigEndian(trak,            pair.Key.track);
            BinaryPrimitives.WriteUInt32BigEndian(trak.AsSpan(4), pair.Key.head);
            BinaryPrimitives.WriteUInt32BigEndian(trak.AsSpan(8), pair.Value.Clock);
            PceChunks.Write(_writingStream, PceChunks.TRAK, trak);

            if(pair.Value.Index.Length > 0)
            {
                byte[] index = new byte[pair.Value.Index.Length * 4];

                for(int i = 0; i < pair.Value.Index.Length; i++)
                    BinaryPrimitives.WriteUInt32BigEndian(index.AsSpan(i * 4), pair.Value.Index[i]);

                PceChunks.Write(_writingStream, CHUNK_INDX, index);
            }

            if(pair.Value.Flux.Length > 0) PceChunks.Write(_writingStream, PceChunks.DATA, EncodeFlux(pair.Value.Flux));
        }

        PceChunks.Write(_writingStream, PceChunks.END, []);

        _writingStream.SetLength(_writingStream.Position);
        _writingStream.Flush();
        _writingStream.Close();

        IsWriting    = false;
        ErrorMessage = null;

        return true;
    }

    /// <inheritdoc />
    public bool SetImageInfo(ImageInfo imageInfo)
    {
        // The comments are kept as a TEXT chunk
        _imageInfo.Comments = imageInfo.Comments;

        return true;
    }

    /// <inheritdoc />
    public bool SetDumpHardware(List<DumpHardware> dumpHardware) => false;

    /// <inheritdoc />
    public bool SetMetadata(Metadata metadata) => false;

#endregion

    /// <summary>The clock rate of a resolution: a known device's if it has that resolution, else the nearest</summary>
    static uint ClockOf(ulong resolution)
    {
        foreach(uint known in _knownClocks)
            if(Resolution(known) == resolution)
                return known;

        return (uint)Math.Min(uint.MaxValue, (PICOSECONDS_PER_SECOND + resolution / 2) / resolution);
    }

    /// <summary>
    ///     Encodes flux as a DATA chunk: values under 8 and from 256 to 1023 in two bytes, from 8 to 255 in one, and
    ///     larger ones after a byte that gives how many bytes they take
    /// </summary>
    static byte[] EncodeFlux(uint[] flux)
    {
        List<byte> data = new(flux.Length + flux.Length / 8);

        foreach(uint value in flux)
        {
            switch(value)
            {
                case < 8:
                    data.Add(4);
                    data.Add((byte)value);

                    break;
                case < 0x100:
                    data.Add((byte)value);

                    break;
                case < 0x400:
                    data.Add((byte)(4 | value >> 8));
                    data.Add((byte)value);

                    break;
                case < 0x10000:
                    data.Add(1);
                    data.Add((byte)(value >> 8));
                    data.Add((byte)value);

                    break;
                case < 0x1000000:
                    data.Add(2);
                    data.Add((byte)(value >> 16));
                    data.Add((byte)(value >> 8));
                    data.Add((byte)value);

                    break;
                default:
                    data.Add(3);
                    data.Add((byte)(value >> 24));
                    data.Add((byte)(value >> 16));
                    data.Add((byte)(value >> 8));
                    data.Add((byte)value);

                    break;
            }
        }

        return data.ToArray();
    }
}