// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Alcohol120.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Manages Alcohol 120% disc images.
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

/// <inheritdoc />
/// <summary>Implements reading and writing Alcohol 120% disk images</summary>
public sealed partial class Alcohol120 : IWritableOpticalImage
{
    const string                            MODULE_NAME = "Alcohol 120% plugin";
    Footer                                  _alcFooter;
    IFilter                                 _alcImage;
    Dictionary<int, Session>                _alcSessions;
    Dictionary<int, Dictionary<int, Track>> _alcToc;
    Dictionary<int, TrackExtra>             _alcTrackExtras;
    Dictionary<int, Track>                  _alcTracks;
    /// <summary>Sectors at the start of each track, in its pregap, that the image does not store</summary>
    Dictionary<int, uint> _unstoredPregaps = [];
    byte[]                                  _bca;
    FileStream                              _descriptorStream;
    byte[]                                  _dmi;
    DataPositionMeasurement?                _dpm;
    /// <summary>Sectors that could not be read, from the read errors disc metadata block</summary>
    HashSet<ulong> _readErrors = [];
    /// <summary>Sectors written as not read, for the read errors disc metadata block</summary>
    readonly SortedSet<ulong> _writtenReadErrors = [];
    byte[]                                  _fullToc;
    Header                                  _header;
    ImageInfo                               _imageInfo;
    Stream                                  _imageStream;
    bool                                    _isDvd;
    Dictionary<uint, ulong>                 _offsetMap;
    byte[]                                  _pfi;
    Dictionary<byte, byte>                  _trackFlags;
    List<CommonTypes.Structs.Track>         _writingTracks;

    public Alcohol120() => _imageInfo = new ImageInfo
    {
        ReadableSectorTags    = [],
        ReadableMediaTags     = [],
        HasPartitions         = true,
        HasSessions           = true,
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