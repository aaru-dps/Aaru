using System;
using System.Threading;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;

namespace Aaru.Images;

/// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IWritableOpticalImage" />
/// <summary>Implements reading and writing AaruFormat media images</summary>
public sealed partial class AaruFormat : IWritableOpticalImage,
                                         IVerifiableImage,
                                         IWritableTapeImage,
                                         IWritableFluxImage,
                                         ITwinSectorsImage,
                                         IWritableFloppyImage,
                                         IWritableBitstreamImage,
                                         IDisposable
{
    const string MODULE_NAME = "Aaru Format plugin";
    IntPtr       _context;
    ImageInfo    _imageInfo;
    string       _umdPfiPath;

    /// <summary>
    ///     libaaruformat keeps its state, such as the sector cache, in the context and is not safe to call from several
    ///     threads at once, while a GUI reads the same image from several: every call into it holds this lock
    /// </summary>
    readonly Lock _nativeLock = new();

    public AaruFormat() => _imageInfo = new ImageInfo
    {
        ReadableSectorTags    = [],
        ReadableMediaTags     = [],
        HasPartitions         = false,
        HasSessions           = false,
        Version               = null,
        Application           = "Aaru",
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