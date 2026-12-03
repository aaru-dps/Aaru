// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Aff.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Manages Advanced Forensic Format (AFF) images, as written by AFFLIB.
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
///     Implements reading Advanced Forensic Format (AFF) images as written by AFFLIB: single files (.aff), directories
///     of files (.afd) and metadata files accompanying raw images (.afm)
/// </summary>
public sealed partial class Aff : IMediaImage, IVerifiableImage
{
    const string MODULE_NAME = "AFF plugin";

    /// <summary>Sector content AFFLIB writes in place of unreadable sectors</summary>
    byte[] _badFlag;
    /// <summary>Size of the image in bytes</summary>
    ulong _imageSize;
    ImageInfo _imageInfo;
    /// <summary>Set when the data is in raw files described by an .afm file</summary>
    bool _isAfm;
    int _maxCachedPages;
    Dictionary<ulong, byte[]> _pageCache;
    /// <summary>Page segments, by page number</summary>
    Dictionary<ulong, Segment> _pages;
    uint _pageSize;
    /// <summary>Size of each raw file but the last one, for .afm images</summary>
    long _rawPartSize;
    /// <summary>Raw files holding the data, for .afm images</summary>
    Stream[] _rawStreams;
    /// <summary>Non-page segments, by name, first match wins</summary>
    Dictionary<string, Segment> _segments;
    /// <summary>AFF files the segments are read from</summary>
    List<Stream> _streams;

    public Aff() => _imageInfo = new ImageInfo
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