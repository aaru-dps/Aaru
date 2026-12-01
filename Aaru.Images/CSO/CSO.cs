// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : CSO.cs
// Author(s)      : Ricardo Escobar <348416+REscobar@users.noreply.github.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Manages Cso and Zso compressed disc images.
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

using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using System.Collections.Generic;

namespace Aaru.Images;

/// <summary>
/// Implements reading Cso/Zso compressed disc images used for PSP UMD's, PS2CD's and PS2DVD's
/// </summary>
public partial class Cso : IOpticalMediaImage
{
    const string MODULE_NAME = "CSO/ZSO plugin";
    ulong _dataOffset;
    uint _blockSize;
    bool _isLz4;
    byte _align;
    byte[] _scratch;
    int[] _cachedBlock;
    long[] _cacheStamp;
    byte[][] _cacheData;
    long _tick;
    long _length;
    IFilter _imageFilter;
    ImageInfo _imageInfo;

    Dictionary<MediaTagType, byte[]> _mediaTags;
    uint _sectorCount;
    long _blockCount;
    uint[] _blockIndex;

    public Cso() => _imageInfo = new ImageInfo
    {
        ReadableSectorTags = [],
        ReadableMediaTags = [],
        HasPartitions = true,
        HasSessions = true,
        Version = null,
        Application = null,
        ApplicationVersion = null,
        Creator = null,
        Comments = null,
        MediaManufacturer = null,
        MediaModel = null,
        MediaSerialNumber = null,
        MediaBarcode = null,
        MediaPartNumber = null,
        MediaSequence = 0,
        LastMediaSequence = 0,
        DriveManufacturer = null,
        DriveModel = null,
        DriveSerialNumber = null,
        DriveFirmwareRevision = null
    };
}