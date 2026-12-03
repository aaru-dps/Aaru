// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Aff4.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Manages AFF4 images.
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
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;

namespace Aaru.Images;

/// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IMediaImage" />
/// <summary>
///     Implements reading disk images in AFF4 containers, both the AFF4 standard 1.0 and the earlier format written
///     by Evimetry
/// </summary>
public sealed partial class Aff4 : IMediaImage, IVerifiableImage
{
    const string MODULE_NAME = "AFF4 plugin";

    /// <summary>Decompressed chunks, by image stream and chunk number</summary>
    Dictionary<(int stream, ulong chunk), byte[]> _chunkCache;
    /// <summary>Last compressed member read, kept as chunks are read from it in sequence</summary>
    byte[] _compressedMember;
    string _compressedMemberName;
    /// <summary>Target for parts of the image no map entry covers</summary>
    int _gapTarget;
    ImageInfo _imageInfo;
    List<ImageStream> _imageStreams;
    /// <summary>Map entries, sorted by mapped offset</summary>
    MapEntry[] _map;
    int _maxCachedChunks;
    /// <summary>Members of the ZIP container, by decoded name</summary>
    Dictionary<string, ZipMember> _members;
    /// <summary>Size of the image in bytes</summary>
    ulong _size;
    Stream _stream;
    List<Target> _targets;
    /// <summary>Set when the image was written before the AFF4 standard</summary>
    bool _legacy;
    string _volumeUrn;

    public Aff4() => _imageInfo = new ImageInfo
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