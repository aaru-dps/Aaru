// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : HxCStream.cs
// Author(s)      : Rebecca Wallander <sakcheen+github@gmail.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Manages HxC Stream flux images.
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
// Copyright © 2011-2026 Rebecca Wallander
// ****************************************************************************/

using System.Collections.Generic;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;

namespace Aaru.Images;

/// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IMediaImage" />
/// <summary>Implements reading and writing HxC stream flux images, as Pauline dumps them</summary>
public sealed partial class HxCStream : IWritableFluxImage, IVerifiableImage
{
    const string MODULE_NAME = "HxCStream plugin";

    ImageInfo _imageInfo;

    List<TrackCapture> _trackCaptures;

    List<string> _trackFilePaths;

    Dictionary<MediaTagType, byte[]> _mediaTags;

    /// <summary>The device that dumped the set, as its metadata says</summary>
    List<DumpHardware> _dumpHardware;

    /// <summary>Path and name of the files of the set being written, up to the track number</summary>
    string _writingPrefix;

    /// <summary>Each capture given to write, by track, head and capture</summary>
    SortedDictionary<(ushort track, uint head, uint capture), CaptureToWrite> _capturesToWrite;

    /// <summary>What was given of the image being written, for the metadata of its files</summary>
    ImageInfo _writingInfo;

    /// <summary>The hardware that read the image being written, for the metadata of its files</summary>
    List<DumpHardware> _writingHardware;

    public HxCStream() => _imageInfo = new ImageInfo
    {
        ReadableSectorTags    = [],
        ReadableMediaTags     = [MediaTagType.Floppy_WriteProtection],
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