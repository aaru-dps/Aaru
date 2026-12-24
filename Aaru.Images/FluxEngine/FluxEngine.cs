// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FluxEngine.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Manages FluxEngine flux files.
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

using System.Collections.Generic;
using System.IO;
using System.Threading;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;

namespace Aaru.Images;

/// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IWritableFluxImage" />
/// <summary>
///     Implements reading and writing FluxEngine flux files: the protocol buffer ones (FL2) and the SQLite databases
///     FluxEngine wrote before them
/// </summary>
public sealed partial class FluxEngine : IWritableFluxImage
{
    const string MODULE_NAME = "FluxEngine plugin";

    /// <summary>Captures of the image being read</summary>
    FluxCaptureStore _captures;
    ImageInfo        _imageInfo;
    /// <summary>Stream of the FL2 file being read, its flux read from it when asked for</summary>
    Stream _stream;
    /// <summary>Serialises the reads of <see cref="_stream" /></summary>
    readonly Lock _streamLock = new();

    /// <summary>Captures given to write, the bytecode of each read by track, head and capture index</summary>
    SortedDictionary<(ushort track, uint head), SortedDictionary<uint, byte[]>> _capturesToWrite;
    /// <summary>Medium type of the image being written</summary>
    MediaType _writingMediaType;
    /// <summary>Revolutions, in milliseconds, of the captures given to write</summary>
    List<double> _writingRevolutions;
    FileStream _writingStream;

    public FluxEngine() => _imageInfo = new ImageInfo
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