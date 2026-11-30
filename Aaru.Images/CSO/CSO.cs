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