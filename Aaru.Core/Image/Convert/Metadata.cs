using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interop;
using Aaru.Localization;

namespace Aaru.Core.Image;

public partial class Convert
{
    /// <summary>
    ///     Builds and applies complete ImageInfo metadata to output image
    ///     Copies input metadata and applies command-line overrides (title, comments, creator, drive info, etc.)
    ///     Sets Aaru application version and applies all metadata fields to output format
    /// </summary>
    /// <returns></returns>
    ErrorNumber SetImageMetadata()
    {
        if(_aborted) return ErrorNumber.NoError;

        var imageInfo = new CommonTypes.Structs.ImageInfo
        {
            Application           = "Aaru",
            ApplicationVersion    = Version.GetInformationalVersion(),
            Comments              = _comments              ?? _inputBase.Info.Comments,
            Creator               = _creator               ?? _inputBase.Info.Creator,
            DriveFirmwareRevision = _driveFirmwareRevision ?? _inputBase.Info.DriveFirmwareRevision,
            DriveManufacturer     = _driveManufacturer     ?? _inputBase.Info.DriveManufacturer,
            DriveModel            = _driveModel            ?? _inputBase.Info.DriveModel,
            DriveSerialNumber     = _driveSerialNumber     ?? _inputBase.Info.DriveSerialNumber,
            LastMediaSequence     = _lastMediaSequence != 0 ? _lastMediaSequence : _inputBase.Info.LastMediaSequence,
            MediaBarcode          = _mediaBarcode      ?? _inputBase.Info.MediaBarcode,
            MediaManufacturer     = _mediaManufacturer ?? _inputBase.Info.MediaManufacturer,
            MediaModel            = _mediaModel        ?? _inputBase.Info.MediaModel,
            MediaPartNumber       = _mediaPartNumber   ?? _inputBase.Info.MediaPartNumber,
            MediaSequence         = _mediaSequence != 0 ? _mediaSequence : _inputBase.Info.MediaSequence,
            MediaSerialNumber     = _mediaSerialNumber ?? _inputBase.Info.MediaSerialNumber,
            MediaTitle            = _mediaTitle        ?? _inputBase.Info.MediaTitle
        };

        if(_outputBase.SetImageInfo(imageInfo)) return ErrorNumber.NoError;

        if(!_force)
        {
            StoppingErrorMessage?.Invoke(string.Format(UI.Error_0_setting_metadata_not_continuing,
                                                       _outputBase.ErrorMessage));

            return ErrorNumber.WriteError;
        }

        ErrorMessage?.Invoke(string.Format(Localization.Core.Error_0_setting_metadata, _outputBase.ErrorMessage));

        return ErrorNumber.NoError;
    }
}