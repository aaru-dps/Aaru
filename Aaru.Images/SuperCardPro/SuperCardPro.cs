// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : SuperCardPro.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Manages SuperCardPro flux images.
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
/// <summary>Implements reading SuperCardPro flux images</summary>
public sealed partial class SuperCardPro : IVerifiableImage, IWritableFluxImage
{
    const string MODULE_NAME = "SuperCardPro plugin";
    ImageInfo    _imageInfo;
    /// <summary>Track data header entry holding each head, track and sub-track in the image being read</summary>
    Dictionary<(uint head, ushort track, byte subTrack), byte> _locations;
    IFilter      _scpFilter;
    Stream       _scpStream;
    /// <summary>Image information given to write, stored in the extension footer</summary>
    ImageInfo _writingInfo;
    /// <summary>Captures given to write, laid out in the image when it is closed</summary>
    Dictionary<(uint head, ushort track, byte subTrack), CaptureToWrite> _capturesToWrite;
    FileStream   _writingStream;

    // TODO: These variables have been made public so create-sidecar can access to this information until I define an API >4.0
    public ScpHeader                     Header;
    public Dictionary<byte, TrackHeader> ScpTracks;

    public SuperCardPro() => _imageInfo = new ImageInfo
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