// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : EZDisKlonePlus.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Manages EZ-DisKlone Plus floppy disk files (.FDF).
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

using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;

namespace Aaru.Images;

/* EZ-DisKlone Plus, by EZX Publishing, is a DOS diskette duplicator that can also save the diskette it holds in memory
 * to a floppy disk file (.FDF). The file has a 128-byte header with the disk type, a description and a checksum, and
 * then the tracks of the diskette, cylinder by cylinder and head by head, up to the last cylinder the file says it
 * holds. Each track is stored as is or compressed with a run-length encoding, and has a CRC. Cylinders after the
 * last one stored are not in the file, they hold no used cluster, and are read as freshly formatted ones.
 * Reverse engineered from EZ-DisKlone Plus 4.01.
 */
/// <inheritdoc />
/// <summary>Implements reading EZ-DisKlone Plus floppy disk files</summary>
public sealed partial class EzDisKlonePlus : IMediaImage
{
    /// <summary>The whole diskette, decoded when the image is opened</summary>
    byte[] _decodedDisk;
    /// <summary>The image information</summary>
    ImageInfo _imageInfo;

    public EzDisKlonePlus() => _imageInfo = new ImageInfo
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