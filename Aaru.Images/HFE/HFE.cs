// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : HFE.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Manages HxC Floppy Emulator (HFE) version 1 bitstream images.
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
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;

namespace Aaru.Images;

/// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IWritableBitstreamImage" />
/// <summary>Implements reading and writing HxC Floppy Emulator (HFE) version 1 bitstream images</summary>
/// <remarks>
///     A header block, a block with the list of tracks, then each track: its two sides interleaved in chunks of 256
///     bytes, every byte with its first cell in the least significant bit. Cells are recorded at twice the header's
///     bit rate, from the index, one revolution per track.
/// </remarks>
[SuppressMessage("ReSharper", "UnusedType.Global")]
public sealed partial class HFE : IWritableBitstreamImage
{
    const string MODULE_NAME = "HFE plugin";

    /// <summary>Bitstreams read from the image or written to it, by head and track</summary>
    readonly SortedDictionary<(uint head, ushort track), Track> _tracks = new();
    Header                                                       _header;
    ImageInfo                                                    _imageInfo;
    FileStream                                                   _writingStream;

    /// <summary>Version to write, 1 to 3, or 0 to choose</summary>
    int _writeVersion;

    /// <summary>Whether a track written needs version 3: weak cells, sector holes or cell times</summary>
    bool _needsVersion3;

    /// <summary>Whether a track written does not fit in version 3, its cells escaped from opcodes</summary>
    bool _unfitForVersion3;

    public HFE() => _imageInfo = new ImageInfo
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
}