// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : CTRaw.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Manages SPS CT Raw flux images.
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
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;

namespace Aaru.Images;

/// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IFluxImage" />
/// <summary>Implements reading the Software Preservation Society's CT RAW captures</summary>
/// <remarks>
///     <para>
///         CT RAW shares IPF's chunk container: per track a DATA chunk and a TRCK chunk with its cylinder and head. The
///         data area holds two compressed blocks: the cells of several revolutions as captured, each from the index,
///         and a table with the time each 8 cells of the track took.
///     </para>
///     <para>
///         The table's values add up to the time of a revolution in microseconds (200,000 for a disk at 300 rpm), so
///         each is the microseconds of its 8 cells. The reader gives every cell an eighth of its byte's value and puts
///         a flux transition at the end of each cell that is 1, at a resolution of 125 ns: one tick per unit of the
///         table per cell. The table is the track's, used for every revolution as SPS's library does; bytes past its
///         end take its mean. All the revolutions make one capture, an index at its start and at the end of each.
///     </para>
///     <para>
///         The cells are already quantised by the capture: the flux rebuilt from them is exact only to the table's
///         resolution. Runs of zeros the capture could not resolve stay as long intervals.
///     </para>
/// </remarks>
[SuppressMessage("ReSharper", "UnusedType.Global")]
public sealed partial class CTRaw : IFluxImage
{
    const string MODULE_NAME = "CT Raw plugin";

    /// <summary>The DATA chunk of each track, by head and track</summary>
    readonly SortedDictionary<(uint head, ushort track), SpsChunk> _tracks = new();
    /// <summary>Flux of the last track read, by head and track</summary>
    (uint head, ushort track) _cachedKey;
    /// <summary>Data stream of the last track read, null if none</summary>
    byte[] _cachedData;
    /// <summary>Index stream of the last track read</summary>
    byte[] _cachedIndex;
    ImageInfo _imageInfo;
    Stream    _stream;

    public CTRaw() => _imageInfo = new ImageInfo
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