using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Aaru.CommonTypes.Enums;
using Aaru.Localization;

namespace Aaru.Core.Image;

public partial class Convert
{
    /// <summary>
    ///     Finds everything the conversion would lose and reports it all at once.
    ///     Stops if anything cannot be converted even when forced, or if anything would be lost and force is not set.
    ///     When forced, drops the negative and overflow sectors the output format cannot store.
    /// </summary>
    /// <returns>Error if the conversion cannot continue</returns>
    ErrorNumber ValidateConversionLosses()
    {
        if(_aborted) return ErrorNumber.NoError;

        List<ConversionLossItem> losses = ConversionLoss.Analyze(_inputImage,
                                                                 _outputImage,
                                                                 _mediaType,
                                                                 _negativeSectors,
                                                                 _overflowSectors,
                                                                 _sidecar != null || _inputImage.AaruMetadata != null,
                                                                 _resume                         != null ||
                                                                 _inputImage.DumpHardware?.Count > 0);

        if(losses.Count == 0) return ErrorNumber.NoError;

        List<ConversionLossItem> blocking = losses.Where(static l => l.Blocking).ToList();
        List<ConversionLossItem> lossy    = losses.Where(static l => !l.Blocking).ToList();

        if(blocking.Count > 0)
        {
            var message = new StringBuilder();
            AppendLosses(message, UI.Output_format_cannot_store_the_following_not_continuing, blocking);

            if(lossy.Count > 0)
                AppendLosses(message, UI.Converting_image_will_lose_the_following_not_continuing, lossy);

            StoppingErrorMessage?.Invoke(message.ToString().TrimEnd());

            return ErrorNumber.UnsupportedMedia;
        }

        if(!_force)
        {
            var message = new StringBuilder();
            AppendLosses(message, UI.Converting_image_will_lose_the_following_not_continuing, lossy);
            message.Append(UI.If_you_dont_care_use_force_option);

            StoppingErrorMessage?.Invoke(message.ToString());

            return ErrorNumber.DataWillBeLost;
        }

        var warning = new StringBuilder();
        AppendLosses(warning, UI.Converting_image_will_lose_the_following_continuing, lossy);
        ErrorMessage?.Invoke(warning.ToString().TrimEnd());

        if(lossy.Any(static l => l.Kind == ConversionLossKind.NegativeSectors)) _negativeSectors = 0;

        if(lossy.Any(static l => l.Kind == ConversionLossKind.OverflowSectors)) _overflowSectors = 0;

        return ErrorNumber.NoError;
    }

    /// <summary>Appends a header and one line per lost item</summary>
    static void AppendLosses(StringBuilder message, string header, List<ConversionLossItem> losses)
    {
        message.Append(header).Append(Environment.NewLine);

        foreach(ConversionLossItem loss in losses)
            message.Append(string.Format(UI.Conversion_loss_item_0, loss.Description)).Append(Environment.NewLine);
    }

    /// <summary>
    ///     Decides if sectors are converted in long form, with their tags, or only their user data.
    ///     Some tags like CD flags/ISRC don't require long sectors; subchannel data does.
    ///     Sector tags the output cannot store have already been reported by <see cref="ValidateConversionLosses" />.
    /// </summary>
    /// <param name="useLong">Convert sectors in long form</param>
    void ChooseSectorForm(out bool useLong)
    {
        useLong = _inputImage.Info.ReadableSectorTags.Count != 0;

        if(_inputImage.Info.ReadableSectorTags.Any(sectorTag => !_outputImage.SupportedSectorTags.Contains(sectorTag) &&
                                                                sectorTag != SectorTagType.CdTrackFlags               &&
                                                                sectorTag != SectorTagType.CdTrackIsrc                &&
                                                                sectorTag != SectorTagType.CdSectorSubchannel))
            useLong = false;
    }
}