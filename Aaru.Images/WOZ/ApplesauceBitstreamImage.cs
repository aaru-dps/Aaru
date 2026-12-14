// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : ApplesauceBitstreamImage.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Manages Applesauce WOZ and MOOF bitstream images.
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

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using Aaru.CommonTypes;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Structs;

namespace Aaru.Images;

/// <summary>
///     Reads and writes the bitstream images of the Applesauce floppy disk controller: WOZ for Apple II disks and MOOF
///     for Macintosh and Lisa disks, both made of the same chunks
/// </summary>
/// <remarks>
///     A 12-byte header (signature, high bit and line ending tests, CRC32 of the rest of the file), then chunks of an
///     identifier and a size: INFO describes the disk, TMAP maps each quarter track (5.25") or each track and side
///     (3.5") to an entry of TRKS, which holds the cells of each track, most significant bit first and normalised to
///     the disk's bit timing. WOZ 2.1 and MOOF may store tracks as flux instead, mapped by a FLUX chunk like TMAP, one
///     byte per transition counting ticks of 125 ns, 255 adding to the next. WRIT holds how to write each track back to
///     a disk, META tab-separated metadata. Every quarter track a track is read from is mapped to the same entry: a
///     track is listed once, at its whole track when it is read there, and read at the others too.
/// </remarks>
[SuppressMessage("ReSharper", "UnusedType.Global")]
public abstract partial class ApplesauceBitstreamImage
{
    /// <summary>Quarter tracks or tracks and sides other than its own a bitstream is read at, to its own</summary>
    readonly Dictionary<(uint head, ushort track, byte subTrack), (uint head, ushort track, byte subTrack)> _aliases =
        [];
    /// <summary>Positions other than its own a flux track is read at, to its own</summary>
    readonly Dictionary<(uint head, ushort track, byte subTrack), (uint head, ushort track, byte subTrack)>
        _fluxAliases = [];
    /// <summary>Flux tracks, by their own position</summary>
    readonly SortedDictionary<(uint head, ushort track, byte subTrack), StoredFlux> _fluxTracks = new();
    /// <summary>Index streams given apart from their data streams while writing, until both are</summary>
    readonly Dictionary<(uint head, ushort track, byte subTrack), (ulong resolution, byte[] buffer)> _pendingIndex =
        [];
    /// <summary>Data streams given apart from their index streams while writing, until both are</summary>
    readonly Dictionary<(uint head, ushort track, byte subTrack), (ulong resolution, byte[] buffer)> _pendingData = [];
    /// <summary>Bitstreams, by their own position</summary>
    readonly SortedDictionary<(uint head, ushort track, byte subTrack), Track> _tracks = new();
    /// <summary>Whether the CRC of the image is right, null if it has none</summary>
    bool? _crcOk;
    ImageInfo _imageInfo;
    InfoChunk _info;
    Metadata  _metadata;
    /// <summary>Version of the format: 1 or 2 for WOZ, 1 for MOOF</summary>
    int _version;
    /// <summary>Media type the image is being written for</summary>
    MediaType  _writingMediaType;
    FileStream _writingStream;

    /// <summary>Sets up an empty image</summary>
    protected ApplesauceBitstreamImage() => _imageInfo = new ImageInfo
    {
        ReadableSectorTags    = [],
        ReadableMediaTags     = [],
        HasPartitions         = false,
        HasSessions           = false,
        Version               = null,
        Application           = null,
        ApplicationVersion    = null,
        Creator               = null,
        Comments              = null,
        MediaManufacturer     = null,
        MediaModel            = null,
        MediaSerialNumber     = null,
        MediaBarcode          = null,
        MediaPartNumber       = null,
        MediaSequence         = 0,
        LastMediaSequence     = 0,
        DriveManufacturer     = null,
        DriveModel            = null,
        DriveSerialNumber     = null,
        DriveFirmwareRevision = null
    };

    /// <summary>Which of the two formats the plugin reads and writes</summary>
    protected abstract ApplesauceFamily Family { get; }
}