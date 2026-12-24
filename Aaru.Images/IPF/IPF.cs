// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : IPF.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Manages SPS Interchangeable Preservation Format (IPF) images.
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
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;

namespace Aaru.Images;

/// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IBitstreamImage" />
/// <summary>Implements reading the Software Preservation Society's Interchangeable Preservation Format (IPF)</summary>
/// <remarks>
///     <para>
///         An IPF holds no cells: per track it describes the blocks the mastering wrote, each a data stream (marks
///         copied as cells, data MFM-encoded, weak areas) and a gap filled from patterns. The reader builds one
///         revolution of cells from that description, the index at cell 0 and the first block at the track's start
///         bit.
///     </para>
///     <para>
///         The track keeps the exact number of cells its blocks describe, not rounded up to bytes. Weak cells are
///         written as zeros and listed in the weak mask. The cell where the two fills of the track gap meet is the
///         write splice; the cells there are left as described, not disturbed to look like a real splice.
///     </para>
///     <para>
///         Cells are nominally 2 µs, the only signal type there is. The file stores no rotation speed and no absolute
///         timing: the density types of protected tracks (Copylock, Speedlock…) become cell time runs relative to that
///         nominal cell, 1.000 being 2 µs. Unformatted (noise) tracks have no bitstream.
///     </para>
/// </remarks>
[SuppressMessage("ReSharper", "UnusedType.Global")]
public sealed partial class IPF : IBitstreamImage
{
    const string MODULE_NAME = "IPF plugin";

    /// <summary>Bitstreams built from the image, by head and track</summary>
    readonly SortedDictionary<(uint head, ushort track), Track> _tracks = new();
    ImageInfo                                                    _imageInfo;
    Metadata                                                     _metadata;

    public IPF() => _imageInfo = new ImageInfo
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