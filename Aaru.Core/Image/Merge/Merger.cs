using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Aaru.CommonTypes;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Metadata;
using Aaru.CommonTypes.Structs;
using Aaru.Images;
using Aaru.Localization;
using File = System.IO.File;
using MediaType = Aaru.CommonTypes.MediaType;
using TapeFile = Aaru.CommonTypes.Structs.TapeFile;
using TapePartition = Aaru.CommonTypes.Structs.TapePartition;

namespace Aaru.Core.Image;

[SuppressMessage("Philips Naming", "PH2082:Positive Naming")]
public sealed partial class Merger
(
    string                     primaryImagePath,
    string                     secondaryImagePath,
    string                     outputImagePath,
    bool                       useSecondaryTags,
    string                     sectorsFile,
    bool                       ignoreMediaType,
    bool                       ignoreSectorCount,
    string                     comments,
    int                        count,
    string                     creator,
    string                     driveManufacturer,
    string                     driveModel,
    string                     driveFirmwareRevision,
    string                     driveSerialNumber,
    string                     format,
    string                     mediaBarcode,
    int                        lastMediaSequence,
    string                     mediaManufacturer,
    string                     mediaModel,
    string                     mediaPartNumber,
    int                        mediaSequence,
    string                     mediaSerialNumber,
    string                     mediaTitle,
    Dictionary<string, string> options,
    string                     primaryResumeFile,
    string                     secondaryResumeFile,
    string                     geometry,
    bool                       fixSubchannelPosition,
    bool                       fixSubchannel,
    bool                       fixSubchannelCrc,
    bool                       generateSubchannels,
    bool                       decrypt,
    bool                       ignoreNegativeSectors,
    bool                       ignoreOverflowSectors,
    bool                       ignoreSectorNotFound,
    int                        errorRecovery,
    bool                       force
)
{
    const string            MODULE_NAME = "Image merger";
    volatile bool           _aborted;
    readonly PluginRegister _plugins = PluginRegister.Singleton;
    byte[][]                _aacsDecryptedCpsUnitKeys;
    bool                    _rwPacksDetected; // Subchannel has CD+G, CD+EG or CD+MIDI packs
    /// <summary>
    ///     Sectors chosen from the secondary image that could not be read from it, so the output kept the primary's.
    /// </summary>
    readonly HashSet<ulong> _skippedSecondarySectors = [];
    /// <summary>
    ///     Negative and overflow sectors whose contents in the output were written from the secondary image.
    /// </summary>
    readonly HashSet<(ulong sectorAddress, bool negative)> _secondaryEdgeSectors = [];

    static bool IsSkippableNotFound(ErrorNumber errno) => errno is ErrorNumber.SectorNotFound or ErrorNumber.NoData;

    /// <summary>
    ///     Whether a sector tag is optional, meaning an image that does not carry it is perfectly normal rather than
    ///     broken. Track flags are absent from most image formats, so a missing one is never an error worth stopping
    ///     the merge for, and never worth a message either: it would emit one line per merged sector.
    /// </summary>
    static bool IsOptionalTag(SectorTagType tag) => tag == SectorTagType.CdTrackFlags;

    public ErrorNumber Start()
    {
        // Validate sector count parameter
        if(count == 0)
        {
            StoppingErrorMessage?.Invoke(UI.Need_to_specify_more_than_zero_sectors_to_copy_at_once);

            return ErrorNumber.InvalidArgument;
        }

// Parse and validate CHS geometry if specified
        (bool success, uint cylinders, uint heads, uint sectors)? geometryResult = ParseGeometry(geometry);
        (uint cylinders, uint heads, uint sectors)?               geometryValues = null;

        if(geometryResult is not null)
        {
            if(!geometryResult.Value.success) return ErrorNumber.InvalidArgument;

            geometryValues = (geometryResult.Value.cylinders, geometryResult.Value.heads, geometryResult.Value.sectors);
        }

        // Load resume information from sidecar files

        // With no resume file the bad block list is unknown, and the dump hardware embedded in the image only records
        // which sectors each try covered, not which of them failed. Merging would then silently skip every bad sector
        // that falls inside a try extent, so fall back to the sidecar the dump command writes next to the image.
        string primaryResumePath   = ResumeSidecar.FindResumePath(primaryImagePath,   primaryResumeFile);
        string secondaryResumePath = ResumeSidecar.FindResumePath(secondaryImagePath, secondaryResumeFile);

        (bool success, Resume primaryResume) =
            LoadMetadata(primaryResumePath, !string.IsNullOrWhiteSpace(primaryResumeFile));

        if(!success) return ErrorNumber.InvalidArgument;

        if(primaryResume != null) UpdateStatus?.Invoke(string.Format(UI.Using_resume_file_0, primaryResumePath));

        (success, Resume secondaryResume) =
            LoadMetadata(secondaryResumePath, !string.IsNullOrWhiteSpace(secondaryResumeFile));

        if(!success) return ErrorNumber.InvalidArgument;

        if(secondaryResume != null) UpdateStatus?.Invoke(string.Format(UI.Using_resume_file_0, secondaryResumePath));

        // Verify output file doesn't already exist
        if(File.Exists(outputImagePath))
        {
            StoppingErrorMessage?.Invoke(UI.Output_file_already_exists);

            return ErrorNumber.FileExists;
        }

        // The sidecar is named after the output without its extension, so it can be the resume file of another image
        // in the same folder, the primary's among them. Never replace it.
        if(File.Exists(MergedResumePath))
        {
            StoppingErrorMessage?.Invoke(string.Format(UI.Resume_file_0_already_exists_not_continuing,
                                                       MergedResumePath));

            return ErrorNumber.FileExists;
        }

        (ErrorNumber errno, IBaseImage primaryBase) = GetInputImage(primaryImagePath);

        if(primaryBase is null) return errno;

        (errno, IBaseImage secondaryBase) = GetInputImage(secondaryImagePath);

        if(secondaryBase is null) return errno;

        IMediaImage primaryImage   = primaryBase as IMediaImage;
        IMediaImage secondaryImage = secondaryBase as IMediaImage;

        // Get media type and handle obsolete type mappings for backwards compatibility
        MediaType primaryMediaType = primaryBase.Info.MediaType;

        // Obsolete types
#pragma warning disable 612
        primaryMediaType = primaryMediaType switch
                           {
                               MediaType.SQ1500     => MediaType.SyJet,
                               MediaType.Bernoulli  => MediaType.Bernoulli10,
                               MediaType.Bernoulli2 => MediaType.BernoulliBox2_20,
                               _                    => primaryBase.Info.MediaType
                           };
#pragma warning restore 612

        MediaType secondaryMediaType = secondaryBase.Info.MediaType;

        // Obsolete types
#pragma warning disable 612
        secondaryMediaType = secondaryMediaType switch
                             {
                                 MediaType.SQ1500     => MediaType.SyJet,
                                 MediaType.Bernoulli  => MediaType.Bernoulli10,
                                 MediaType.Bernoulli2 => MediaType.BernoulliBox2_20,
                                 _                    => secondaryBase.Info.MediaType
                             };
#pragma warning restore 612

        if(!ignoreMediaType && primaryMediaType != secondaryMediaType)
        {
            StoppingErrorMessage?.Invoke(UI.Images_have_different_media_types_cannot_merge);

            return ErrorNumber.InvalidArgument;
        }

        // Discover and load output format plugin
        IBaseWritableImage outputBase = FindOutputFormat(PluginRegister.Singleton, format, outputImagePath);

        if(outputBase == null) return ErrorNumber.FormatNotFound;

        IWritableImage outputFormat = outputBase as IWritableImage;

        UpdateStatus?.Invoke(string.Format(UI.Output_image_format_0, outputBase.Name));

        if(errorRecovery > 0)
        {
            if(outputBase is not AaruFormat)
            {
                StoppingErrorMessage?.Invoke(UI.Error_recovery_is_only_supported_in_AaruFormat);

                return ErrorNumber.NotSupported;
            }

            if(errorRecovery > 100)
            {
                StoppingErrorMessage?.Invoke(UI.Maximum_error_recovery_is_100);

                return ErrorNumber.InvalidArgument;
            }
        }

        // Sectors are only merged between sector images, and flux captures only between flux images
        int fluxCaptures = ConversionLoss.CountFluxCaptures(primaryBase) +
                           ConversionLoss.CountFluxCaptures(secondaryBase);

        int bitstreams = ConversionLoss.CountBitstreams(primaryBase) + ConversionLoss.CountBitstreams(secondaryBase);

        bool mergeSectors    = primaryImage != null && secondaryImage != null && outputFormat != null;
        bool mergeFlux       = ConversionLoss.ConvertsFlux(fluxCaptures, outputBase);
        bool mergeBitstreams = ConversionLoss.ConvertsBitstreams(bitstreams, outputBase);

        // An image with nothing but flux captures or bitstreams cannot become anything else
        foreach(IBaseImage input in new[] { primaryBase, secondaryBase })
        {
            if(!ConversionLoss.IsSectorless(input)                                                        ||
               ConversionLoss.CountFluxCaptures(input) > 0 && outputBase is IWritableFluxImage           ||
               ConversionLoss.CountBitstreams(input)   > 0 && outputBase is IWritableBitstreamImage)
                continue;

            StoppingErrorMessage?.Invoke(ConversionLoss.CountBitstreams(input) > 0
                                             ? UI.Image_has_no_sectors_output_format_cannot_store_its_flux_or_bitstreams_cannot_merge
                                             : UI.Image_only_has_flux_captures_output_format_cannot_store_them_cannot_merge);

            return ErrorNumber.UnsupportedMedia;
        }

        if(!mergeSectors && !mergeFlux && !mergeBitstreams)
        {
            StoppingErrorMessage?.Invoke(UI.Output_format_can_store_nothing_from_images_cannot_merge);

            return ErrorNumber.UnsupportedMedia;
        }

        if(fluxCaptures > 0 && !mergeFlux)
        {
            if(!force)
            {
                string fluxLost =
                    string.Format(UI.Output_format_cannot_store_flux_0_captures_will_be_lost_not_continuing,
                                  fluxCaptures);

                StoppingErrorMessage?.Invoke(fluxLost + Environment.NewLine + UI.If_you_dont_care_use_force_option);

                return ErrorNumber.DataWillBeLost;
            }

            ErrorMessage?.Invoke(string.Format(UI.Output_format_cannot_store_flux_0_captures_will_be_lost_continuing,
                                               fluxCaptures));
        }

        if(bitstreams > 0 && !mergeBitstreams)
        {
            if(!force)
            {
                StoppingErrorMessage?.Invoke(string.Format(UI.Output_format_cannot_store_bitstreams_0_will_be_lost_not_continuing,
                                                           bitstreams) +
                                             Environment.NewLine +
                                             UI.If_you_dont_care_use_force_option);

                return ErrorNumber.DataWillBeLost;
            }

            ErrorMessage?.Invoke(string.Format(UI.Output_format_cannot_store_bitstreams_0_will_be_lost_continuing,
                                               bitstreams));
        }

        // What the output format cannot store of the bitstreams it keeps
        if(mergeBitstreams)
        {
            List<ConversionLossItem> bitstreamLosses = [];

            foreach(IBaseImage input in new[] { primaryBase, secondaryBase })
                if(input is IBitstreamImage inputBitstreams)
                    ConversionLoss.AnalyzeBitstreams(inputBitstreams,
                                                     (IWritableBitstreamImage)outputBase,
                                                     bitstreamLosses);

            if(bitstreamLosses.Count > 0)
            {
                string lost = string.Join(Environment.NewLine,
                                          bitstreamLosses.Select(static l => "  - " + l.Description));

                if(!force)
                {
                    StoppingErrorMessage?.Invoke(UI.Merging_will_lose_the_following_of_the_bitstreams_not_continuing +
                                                 Environment.NewLine +
                                                 lost +
                                                 Environment.NewLine +
                                                 UI.If_you_dont_care_use_force_option);

                    return ErrorNumber.DataWillBeLost;
                }

                ErrorMessage?.Invoke(UI.Merging_will_lose_the_following_of_the_bitstreams_continuing +
                                     Environment.NewLine +
                                     lost);
            }
        }

        if(!mergeSectors && (primaryImage != null || secondaryImage != null))
        {
            ErrorMessage?.Invoke(outputFormat == null
                                     ? UI.Output_format_cannot_store_sectors_only_flux_and_bitstreams_will_be_merged
                                     : UI.Only_one_image_has_sectors_only_flux_and_bitstreams_will_be_merged);
        }

        bool                 useLong                      = false;
        List<TwinSectorInfo> primaryTwins                 = [];
        List<TwinSectorInfo> secondaryTwins               = [];
        ITapeImage           primaryTape                  = null;
        IWritableTapeImage   outputTape                   = null;
        List<ulong>          overrideSectorsList          = [];
        List<uint>           overrideNegativeSectorsList  = [];
        uint                 nominalNegativeSectors       = 0;
        uint                 nominalOverflowSectors       = 0;
        List<ulong>          sectorsToCopyFromSecondImage = [];
        bool                 mergeFloppy                  = false;

        if(mergeSectors)
        {
            if(primaryImage.Info.Sectors != secondaryImage.Info.Sectors)
            {
                if(!ignoreSectorCount)
                {
                    StoppingErrorMessage?.Invoke(UI.Images_have_different_number_of_sectors_cannot_merge);

                    return ErrorNumber.InvalidArgument;
                }

                ErrorMessage?.Invoke(string.Format(UI.Images_have_different_number_of_sectors_merging_up_to_0,
                                                   Math.Min(primaryImage.Info.Sectors, secondaryImage.Info.Sectors)));
            }

            errno = ValidateMediaCapabilities(primaryImage, secondaryImage, outputFormat, primaryMediaType);

            if(errno != ErrorNumber.NoError) return errno;

            // Validate sector tags compatibility between formats
            errno = ValidateSectorTags(primaryImage, outputFormat, out useLong);

            if(errno != ErrorNumber.NoError) return errno;

            // Twin sectors are only kept when the output format can store them
            errno = GetTwinSectors(primaryImage, primaryImagePath, outputFormat, out primaryTwins);

            if(errno != ErrorNumber.NoError) return errno;

            errno = GetTwinSectors(secondaryImage, secondaryImagePath, outputFormat, out secondaryTwins);

            if(errno != ErrorNumber.NoError) return errno;

            // Check and setup tape image support if needed
            primaryTape = primaryImage as ITapeImage;
            outputTape  = outputFormat as IWritableTapeImage;

            ITapeImage secondaryTape = secondaryImage as ITapeImage;

            errno = ValidateTapeImage(primaryTape, secondaryTape, outputTape);

            if(errno != ErrorNumber.NoError) return errno;

            // Floppy images are merged track by track when the output can store their physical layout
            errno = ValidateFloppyLayouts(primaryImage, secondaryImage, outputFormat);

            if(errno != ErrorNumber.NoError) return errno;

            mergeFloppy = MergesFloppyLayout(primaryImage, secondaryImage, outputFormat);

            InitProgress?.Invoke();
            PulseProgress?.Invoke(UI.Parsing_sectors_file);

            (overrideSectorsList, overrideNegativeSectorsList) = ParseOverrideSectorsList(sectorsFile);

            EndProgress?.Invoke();

            if(overrideNegativeSectorsList.Contains(0))
            {
                StoppingErrorMessage?.Invoke(UI.Sectors_file_contains_invalid_sector_number_0_not_continuing);

                return ErrorNumber.InvalidArgument;
            }

            if(!ignoreNegativeSectors)
            {
                nominalNegativeSectors = primaryImage.Info.NegativeSectors;

                if(secondaryImage.Info.NegativeSectors > nominalNegativeSectors)
                    nominalNegativeSectors = secondaryImage.Info.NegativeSectors;
            }

            if(!ignoreOverflowSectors)
            {
                nominalOverflowSectors = primaryImage.Info.OverflowSectors;

                if(secondaryImage.Info.OverflowSectors > nominalOverflowSectors)
                    nominalOverflowSectors = secondaryImage.Info.OverflowSectors;
            }

            // Check if any override sectors is bigger than the biggest overflow sector
            ulong maxAllowedSector = primaryImage.Info.Sectors - 1 + nominalOverflowSectors;

            if(overrideSectorsList.Count > 0 && overrideSectorsList.Max() > maxAllowedSector)
            {
                StoppingErrorMessage
                  ?.Invoke(string.Format(UI
                                            .Sectors_file_contains_sector_0_which_exceeds_the_maximum_allowed_sector_1_not_continuing,
                                         overrideSectorsList.Max(),
                                         maxAllowedSector));

                return ErrorNumber.InvalidArgument;
            }

            InitProgress?.Invoke();
            PulseProgress?.Invoke(UI.Calculating_sectors_to_merge);

            sectorsToCopyFromSecondImage = CalculateSectorsToCopy(primaryImage,
                                                                  secondaryImage,
                                                                  primaryResume,
                                                                  secondaryResume,
                                                                  overrideSectorsList);

            // Clamp once, here, so the reported count and every copy loop agree on what will actually be written.
            // A sector past the end of either image can neither be read from the secondary nor stored in the output.
            ulong mergeableSectors = Math.Min(primaryImage.Info.Sectors, secondaryImage.Info.Sectors);

            sectorsToCopyFromSecondImage.RemoveAll(s => s >= mergeableSectors);

            EndProgress?.Invoke();

            // Nothing to merge from the sectors is fine as long as flux captures are merged, or floppy tracks, whose
            // sectors outside the geometry the sector selection does not see
            if(sectorsToCopyFromSecondImage.Count == 0 && !mergeFlux && !mergeFloppy)
            {
                StoppingErrorMessage
                  ?.Invoke(UI.No_sectors_to_merge__output_image_will_be_identical_to_primary_image_not_continuing);

                return ErrorNumber.InvalidArgument;
            }

            errno = SetupTapeImage(primaryTape, secondaryTape, outputTape);

            if(errno != ErrorNumber.NoError) return errno;

            // Validate optical media capabilities (sessions, hidden tracks, etc.)
            if((outputFormat as IWritableOpticalImage)?.OpticalCapabilities.HasFlag(OpticalImageCapabilities
                                                                                       .CanStoreSessions) !=
               true &&
               (primaryImage as IOpticalMediaImage)?.Sessions?.Count > 1)
            {
                StoppingErrorMessage?.Invoke(Localization.Core.Output_format_does_not_support_sessions);

                return ErrorNumber.UnsupportedMedia;
            }

            // Check for hidden tracks support in optical media
            if((outputFormat as IWritableOpticalImage)?.OpticalCapabilities.HasFlag(OpticalImageCapabilities
                                                                                       .CanStoreHiddenTracks) !=
               true &&
               (primaryImage as IOpticalMediaImage)?.Tracks?.Any(static t => t.Sequence == 0) == true)
            {
                StoppingErrorMessage?.Invoke(Localization.Core.Output_format_does_not_support_hidden_tracks);

                return ErrorNumber.UnsupportedMedia;
            }
        }

        // When merging sectors this was already checked with the rest of the media capabilities
        else if(outputBase.SupportedMediaTypes?.Contains(primaryMediaType) != true)
        {
            StoppingErrorMessage?.Invoke(UI.Output_format_does_not_support_media_type);

            return ErrorNumber.UnsupportedMedia;
        }

        // Create the output image file with appropriate settings
        errno = CreateOutputImage(primaryBase,
                                  primaryMediaType,
                                  outputBase,
                                  nominalNegativeSectors,
                                  nominalOverflowSectors);

        if(errno != ErrorNumber.NoError) return errno;

        // Set image metadata in the output file
        errno = SetImageMetadata(primaryBase, secondaryBase, outputBase);

        if(errno != ErrorNumber.NoError) return errno;

        // Prepare metadata and dump hardware information
        Metadata metadata = primaryBase.AaruMetadata;

        List<DumpHardware> dumpHardware;

        if(mergeSectors)
        {
            dumpHardware = CalculateMergedDumpHardware(primaryImage,
                                                       secondaryImage,
                                                       primaryResume,
                                                       secondaryResume,
                                                       sectorsToCopyFromSecondImage);
        }
        else
        {
            // Without sectors there are no extents to merge, both dumps took part
            dumpHardware = [..primaryBase.DumpHardware ?? [], ..secondaryBase.DumpHardware ?? []];

            if(dumpHardware.Count == 0) dumpHardware = null;
        }

        if(mergeSectors)
        {
            // Convert media tags from input to output format
            errno = CopyMediaTags(primaryImage, secondaryImage, outputFormat);

            if(errno != ErrorNumber.NoError) return errno;

            UpdateStatus?.Invoke(string.Format(UI.Will_copy_0_sectors_from_primary_image_and_1_sectors_from_secondary,
                                               primaryImage.Info.Sectors - (ulong)sectorsToCopyFromSecondImage.Count,
                                               sectorsToCopyFromSecondImage.Count));

            UpdateStatus?.Invoke(string.Format(UI.Copying_0_sectors_from_primary_image, primaryImage.Info.Sectors));

            // Tapes have no geometry
            void SetOutputGeometry()
            {
                if(primaryTape != null && outputTape != null && primaryTape.IsTape) return;

                (uint cylinders, uint heads, uint sectors) chs =
                    geometryValues != null
                        ? (geometryValues.Value.cylinders, geometryValues.Value.heads, geometryValues.Value.sectors)
                        : (primaryImage.Info.Cylinders, primaryImage.Info.Heads, primaryImage.Info.SectorsPerTrack);

                UpdateStatus?.Invoke(string.Format(UI.Setting_geometry_to_0_cylinders_1_heads_and_2_sectors_per_track,
                                                   chs.cylinders,
                                                   chs.heads,
                                                   chs.sectors));

                if(!outputFormat.SetGeometry(chs.cylinders, chs.heads, chs.sectors))
                {
                    ErrorMessage?.Invoke(string.Format(UI.Error_0_setting_geometry_image_may_be_incorrect_continuing,
                                                       outputFormat.ErrorMessage));
                }
            }

            // Perform the actual data conversion from input to output image
            if(mergeFloppy)
            {
                // The geometry is not in the tracks
                SetOutputGeometry();

                errno = MergeFloppy((IFloppyImage)primaryImage,
                                    (IFloppyImage)secondaryImage,
                                    (IWritableFloppyImage)outputFormat,
                                    useLong,
                                    sectorsToCopyFromSecondImage.Concat(overrideSectorsList.Where(sector =>
                                                                            sector >= primaryImage.Info.Sectors))
                                                                .ToHashSet());

                if(errno != ErrorNumber.NoError) return errno;
            }
            else if(primaryImage is IOpticalMediaImage primaryOptical     &&
               secondaryImage is IOpticalMediaImage secondaryOptical &&
               outputFormat is IWritableOpticalImage outputOptical   &&
               primaryOptical.Tracks != null)
            {
                errno = CopyOptical(primaryOptical,
                                    secondaryOptical,
                                    outputOptical,
                                    useLong,
                                    sectorsToCopyFromSecondImage);

                if(errno != ErrorNumber.NoError) return errno;
            }
            else
            {
                SetOutputGeometry();

                errno = CopySectorsPrimary(useLong, primaryTape?.IsTape == true, primaryImage, outputFormat);

                if(errno != ErrorNumber.NoError) return errno;

                errno = CopySectorsTagPrimary(useLong, primaryImage, outputFormat);

                if(errno != ErrorNumber.NoError) return errno;

                UpdateStatus?.Invoke(string.Format(UI.Will_copy_0_sectors_from_secondary_image,
                                                   sectorsToCopyFromSecondImage.Count));

                errno = CopySectorsSecondary(useLong,
                                             primaryTape?.IsTape == true,
                                             secondaryImage,
                                             outputFormat,
                                             sectorsToCopyFromSecondImage);

                if(errno != ErrorNumber.NoError) return errno;

                errno = CopySectorsTagSecondary(useLong, secondaryImage, outputFormat, sectorsToCopyFromSecondImage);

                if(errno != ErrorNumber.NoError) return errno;

                if(primaryTape != null && outputTape != null && primaryTape.IsTape)
                {
                    InitProgress?.Invoke();
                    var currentFile = 0;

                    foreach(TapeFile tapeFile in primaryTape.Files)
                    {
                        if(_aborted) break;

                        UpdateProgress?.Invoke(string.Format(UI.Copying_file_0_of_partition_1,
                                                             tapeFile.File,
                                                             tapeFile.Partition),
                                               currentFile + 1,
                                               primaryTape.Files.Count);

                        outputTape.AddFile(tapeFile);
                        currentFile++;
                    }

                    EndProgress?.Invoke();

                    InitProgress?.Invoke();
                    var currentPartition = 0;

                    foreach(TapePartition tapePartition in primaryTape.TapePartitions)
                    {
                        if(_aborted) break;

                        UpdateProgress?.Invoke(string.Format(UI.Copying_tape_partition_0, tapePartition.Number),
                                               currentPartition + 1,
                                               primaryTape.TapePartitions.Count);

                        outputTape.AddPartition(tapePartition);
                        currentPartition++;
                    }

                    EndProgress?.Invoke();
                }
            }

            // Merged floppy tracks hold their sectors outside the geometry and their twins
            if(nominalNegativeSectors > 0 && !mergeFloppy)
            {
                errno = CopyNegativeSectorsPrimary(useLong,
                                                   primaryImage,
                                                   outputFormat,
                                                   nominalNegativeSectors,
                                                   overrideNegativeSectorsList);

                if(errno != ErrorNumber.NoError) return errno;

                if(secondaryImage.Info.NegativeSectors > 0)
                    CopyNegativeSectorsSecondary(useLong, secondaryImage, outputFormat, overrideNegativeSectorsList);
            }

            if(nominalOverflowSectors > 0 && !mergeFloppy)
            {
                var overrideOverflowSectorsList = overrideSectorsList
                                                 .Where(sector => sector >= primaryImage.Info.Sectors)
                                                 .ToList();

                errno = CopyOverflowSectorsPrimary(useLong,
                                                   primaryImage,
                                                   outputFormat,
                                                   nominalOverflowSectors,
                                                   overrideOverflowSectorsList);

                if(errno != ErrorNumber.NoError) return errno;

                if(secondaryImage.Info.OverflowSectors > 0)
                    CopyOverflowSectorsSecondary(useLong, secondaryImage, outputFormat, overrideOverflowSectorsList);
            }

            if(outputFormat is ITwinSectorsImage && !mergeFloppy)
            {
                HashSet<ulong> secondarySectors = sectorsToCopyFromSecondImage
                                                 .Where(s => !_skippedSecondarySectors.Contains(s))
                                                 .ToHashSet();

                // Twins of a sector come from the same image its contents were written from
                bool FromSecondary(TwinSectorInfo twin)
                {
                    if(_secondaryEdgeSectors.Contains((twin.sectorAddress, twin.negative))) return true;

                    return !twin.negative && secondarySectors.Contains(twin.sectorAddress);
                }

                bool FromPrimary(TwinSectorInfo twin)
                {
                    if(FromSecondary(twin)) return false;

                    return twin.negative
                               ? twin.sectorAddress <= nominalNegativeSectors
                               : twin.sectorAddress < primaryImage.Info.Sectors + nominalOverflowSectors;
                }

                errno = CopyTwinSectors(useLong,
                                        primaryImage,
                                        outputFormat,
                                        primaryTwins.Where(FromPrimary).ToList());

                if(errno != ErrorNumber.NoError) return errno;

                errno = CopyTwinSectors(useLong,
                                        secondaryImage,
                                        outputFormat,
                                        secondaryTwins.Where(FromSecondary).ToList());

                if(errno != ErrorNumber.NoError) return errno;
            }
        }

        if(mergeFlux && !_aborted)
        {
            IFluxImage primaryFlux   = primaryBase as IFluxImage;
            IFluxImage secondaryFlux = secondaryBase as IFluxImage;

            if(primaryFlux != null)
            {
                UpdateStatus?.Invoke(secondaryFlux != null
                                         ? UI.Flux_merge_primary_then_secondary_appended
                                         : UI.Flux_merge_primary_flux_only_secondary_not_flux_image);
            }

            errno = MergeFlux(primaryFlux, secondaryFlux, (IWritableFluxImage)outputBase);

            if(errno != ErrorNumber.NoError) return errno;
        }

        if(mergeBitstreams && !_aborted)
        {
            UpdateStatus?.Invoke(UI.Bitstream_merge_primary_first_secondary_fills_missing_tracks);

            errno = MergeBitstreams(primaryBase as IBitstreamImage,
                                    secondaryBase as IBitstreamImage,
                                    (IWritableBitstreamImage)outputBase);

            if(errno != ErrorNumber.NoError) return errno;
        }

        bool ret;

        if(dumpHardware != null && !_aborted)
        {
            InitProgress?.Invoke();

            PulseProgress?.Invoke(UI.Writing_dump_hardware_list);

            ret = outputBase.SetDumpHardware(dumpHardware);

            if(ret) UpdateStatus?.Invoke(UI.Written_dump_hardware_list_to_output_image);

            EndProgress?.Invoke();
        }

        if(metadata != null && !_aborted)
        {
            InitProgress?.Invoke();
            PulseProgress?.Invoke(UI.Writing_metadata);

            ret = outputBase.SetMetadata(metadata);

            if(ret) UpdateStatus?.Invoke(UI.Written_Aaru_Metadata_to_output_image);

            EndProgress?.Invoke();
        }

        if(_aborted)
        {
            UpdateStatus?.Invoke(Localization.Core.Operation_aborted_by_user);
            UpdateStatus?.Invoke(UI.Operation_canceled_the_output_file_is_not_correct);

            return ErrorNumber.Canceled;
        }

        InitProgress?.Invoke();
        PulseProgress?.Invoke(UI.Closing_output_image);
        bool closed = outputBase.Close();
        EndProgress?.Invoke();

        if(!closed)
        {
            StoppingErrorMessage?.Invoke(string.Format(UI.Error_0_closing_output_image_Contents_are_not_correct,
                                                       outputBase.ErrorMessage));

            return ErrorNumber.WriteError;
        }

        // Leave a resume sidecar describing the merged image, so it can be merged, analyzed or converted again
        // without losing which sectors are still bad. A sector that could not be read from the secondary kept the
        // primary's contents, so it keeps the primary's state too.
        // Only sectors have a resume, flux captures have no bad blocks to track
        if(mergeSectors)
        {
            WriteMergedResume(CalculateMergedResume(primaryResume,
                                                    secondaryResume,
                                                    primaryImage.Info.Sectors,
                                                    primaryTape?.IsTape == true,
                                                    sectorsToCopyFromSecondImage
                                                       .Where(s => !_skippedSecondarySectors.Contains(s))
                                                       .ToList(),
                                                    dumpHardware));
        }

        UpdateStatus?.Invoke(UI.Merge_completed_successfully);

        return ErrorNumber.NoError;
    }

    /// <summary>Event raised when the progress bar is no longer needed</summary>
    public event EndProgressHandler EndProgress;

    /// <summary>Event raised when a progress bar is needed</summary>
    public event InitProgressHandler InitProgress;

    /// <summary>Event raised to report status updates</summary>
    public event UpdateStatusHandler UpdateStatus;

    /// <summary>Event raised to report a non-fatal error</summary>
    public event ErrorMessageHandler ErrorMessage;

    /// <summary>Event raised to report a fatal error that stops the dumping operation and should call user's attention</summary>
    public event ErrorMessageHandler StoppingErrorMessage;

    /// <summary>Event raised to update the values of a determinate progress bar</summary>
    public event UpdateProgressHandler UpdateProgress;

    /// <summary>Event raised to update the status of an indeterminate progress bar</summary>
    public event PulseProgressHandler PulseProgress;

    /// <summary>Event raised when the progress bar is no longer needed</summary>
    public event EndProgressHandler2 EndProgress2;

    /// <summary>Event raised when a progress bar is needed</summary>
    public event InitProgressHandler2 InitProgress2;

    /// <summary>Event raised to update the values of a determinate progress bar</summary>
    public event UpdateProgressHandler2 UpdateProgress2;

    public void Abort()
    {
        _aborted = true;
    }
}