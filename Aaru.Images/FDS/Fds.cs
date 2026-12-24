// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Fds.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Manages Famicom Disk System disk images (.fds).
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
using Aaru.CommonTypes;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;

namespace Aaru.Images;

/// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IWritableFloppyImage" />
/// <summary>
///     Implements reading and writing the Famicom Disk System disk images of fwNES and the emulators after it: the
///     blocks of each side as the BIOS reads them, without their gaps and CRCs, in 65500 bytes per side, after a
///     16-byte header or with none. Each side is a track (side A head 0 of track 0, side B head 1, the sides of a
///     second disk track 1), each block a sector of its own size, numbered in order: the disk information (block 1),
///     the file amount (block 2), then a file header (block 3) and its data (block 4) for every file, hidden files
///     after the amount included.
/// </summary>
public sealed partial class Fds : IWritableFloppyImage, ITwinSectorsImage
{
    const string MODULE_NAME = "FDS plugin";
    ImageInfo    _imageInfo;
    FloppyLayout _layout;

    /// <summary>Path the image is written to</summary>
    string _writingPath;

    /// <summary>Whether the image is written with the 16-byte header</summary>
    bool _writeHeader;

    /// <summary>Blocks of each side to write, by side, in order</summary>
    SortedDictionary<int, List<byte[]>> _sidesToWrite;

    public Fds() => _imageInfo = new ImageInfo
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