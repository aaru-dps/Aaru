using System.Collections.Generic;
using System.Linq;
using Aaru.CommonTypes;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Metadata;
using Aaru.CommonTypes.Structs;
using Aaru.Images;
using Aaru.Localization;
using MediaType = Aaru.CommonTypes.MediaType;
using TapeFile = Aaru.CommonTypes.Structs.TapeFile;
using TapePartition = Aaru.CommonTypes.Structs.TapePartition;

namespace Aaru.Core.Image;

public partial class Convert
{
    const    string                                      MODULE_NAME = "Image Conversion";
    readonly bool                                        _bypassPs3Decryption;
    readonly bool                                        _bypassWiiDecryption;
    readonly bool                                        _bypassWiiuDecryption;
    readonly string                                      _comments;
    readonly uint                                        _count;
    readonly string                                      _creator;
    readonly bool                                        _decrypt;
    readonly string                                      _driveFirmwareRevision;
    readonly string                                      _driveManufacturer;
    readonly string                                      _driveModel;
    readonly string                                      _driveSerialNumber;
    readonly int                                         _errorRecovery;
    readonly bool                                        _fixSubchannel;
    readonly bool                                        _fixSubchannelCrc;
    readonly bool                                        _fixSubchannelPosition;
    readonly bool                                        _force;
    readonly bool                                        _generateSubchannels;
    readonly (uint cylinders, uint heads, uint sectors)? _geometryValues;
    readonly IBaseImage                                  _inputBase;
    readonly IBitstreamImage                             _inputBitstream;
    readonly IFluxImage                                  _inputFlux;
    readonly IMediaImage                                 _inputImage;
    readonly string                                      _inputPath;
    readonly int                                         _lastMediaSequence;
    readonly string                                      _mediaBarcode;
    readonly string                                      _mediaManufacturer;
    readonly string                                      _mediaModel;
    readonly string                                      _mediaPartNumber;
    readonly int                                         _mediaSequence;
    readonly string                                      _mediaSerialNumber;
    readonly string                                      _mediaTitle;
    readonly MediaType                                   _mediaType;
    uint                                                 _negativeSectors;
    readonly IBaseWritableImage                          _outputBase;
    readonly IWritableBitstreamImage                     _outputBitstream;
    readonly IWritableFluxImage                          _outputFlux;
    readonly IWritableImage                              _outputImage;
    readonly string                                      _outputPath;
    uint                                                 _overflowSectors;
    bool                                                 _rwPacksDetected; // Subchannel has CD+G, CD+EG or CD+MIDI packs
    readonly Dictionary<string, string>                  _parsedOptions;
    readonly PluginRegister                              _plugins;
    readonly Resume                                      _resume;
    readonly Metadata                                    _sidecar;
    volatile bool                                        _aborted;

    // TODO: Abort
    public Convert(IBaseImage inputImage, IBaseWritableImage outputImage, MediaType mediaType, bool force,
                   string outputPath, Dictionary<string, string> parsedOptions, uint negativeSectors,
                   uint overflowSectors, string comments, string creator, string driveFirmwareRevision,
                   string driveManufacturer, string driveModel, string driveSerialNumber, int lastMediaSequence,
                   string mediaBarcode, string mediaManufacturer, string mediaModel, string mediaPartNumber,
                   int mediaSequence, string mediaSerialNumber, string mediaTitle, bool decrypt, uint count,
                   PluginRegister plugins, bool fixSubchannelPosition, bool fixSubchannel, bool fixSubchannelCrc,
                   bool generateSubchannels, (uint cylinders, uint heads, uint sectors)? geometryValues, Resume resume,
                   Metadata sidecar, bool bypassPs3Decryption, bool bypassWiiuDecryption, bool bypassWiiDecryption,
                   string inputPath, int errorRecovery)
    {
        _inputBase             = inputImage;
        _inputImage            = inputImage as IMediaImage;
        _inputFlux             = inputImage as IFluxImage;
        _inputBitstream        = inputImage as IBitstreamImage;
        _outputBase            = outputImage;
        _outputImage           = outputImage as IWritableImage;
        _outputFlux            = outputImage as IWritableFluxImage;
        _outputBitstream       = outputImage as IWritableBitstreamImage;
        _mediaType             = mediaType;
        _force                 = force;
        _outputPath            = outputPath;
        _parsedOptions         = parsedOptions;
        _negativeSectors       = negativeSectors;
        _overflowSectors       = overflowSectors;
        _comments              = comments;
        _creator               = creator;
        _driveFirmwareRevision = driveFirmwareRevision;
        _driveManufacturer     = driveManufacturer;
        _driveModel            = driveModel;
        _driveSerialNumber     = driveSerialNumber;
        _lastMediaSequence     = lastMediaSequence;
        _mediaBarcode          = mediaBarcode;
        _mediaManufacturer     = mediaManufacturer;
        _mediaModel            = mediaModel;
        _mediaPartNumber       = mediaPartNumber;
        _mediaSequence         = mediaSequence;
        _mediaSerialNumber     = mediaSerialNumber;
        _mediaTitle            = mediaTitle;
        _decrypt               = decrypt;
        _count                 = count;
        _plugins               = plugins;
        _fixSubchannelPosition = fixSubchannelPosition;
        _fixSubchannel         = fixSubchannel;
        _fixSubchannelCrc      = fixSubchannelCrc;
        _generateSubchannels   = generateSubchannels;
        _geometryValues        = geometryValues;
        _resume                = resume;
        _sidecar               = sidecar;
        _bypassPs3Decryption   = bypassPs3Decryption;
        _bypassWiiuDecryption  = bypassWiiuDecryption;
        _bypassWiiDecryption   = bypassWiiDecryption;
        _inputPath             = inputPath;
        _errorRecovery         = errorRecovery;
    }

    /// <summary>
    ///     Whether the output image has been created, that is, the conversion has started writing.
    ///     If it is not set when <see cref="Start" /> returns an error, nothing was written.
    /// </summary>
    public bool OutputCreated { get; private set; }

    public ErrorNumber Start()
    {
        // Find everything the conversion would lose, stopping unless forced.
        // This also stops when nothing in the input image can be stored in the output format.
        ErrorNumber errno = ValidateConversionLosses();

        if(errno != ErrorNumber.NoError) return errno;

        // Sectors are only converted between sector images, and flux captures only between flux images
        bool convertSectors = ConversionLoss.ConvertsSectors(_inputBase, _outputBase);
        bool convertFlux    = ConversionLoss.ConvertsFlux(ConversionLoss.CountFluxCaptures(_inputBase), _outputBase);

        bool convertBitstreams =
            ConversionLoss.ConvertsBitstreams(ConversionLoss.CountBitstreams(_inputBase), _outputBase);

        if(_inputImage != null && !convertSectors)
        {
            ErrorMessage?.Invoke(UI.Output_format_cannot_store_sectors_only_flux_and_bitstreams_will_be_converted);

            _negativeSectors = 0;
            _overflowSectors = 0;
        }

        bool                 useLong          = false;
        ITapeImage           inputTape        = null;
        IWritableTapeImage   outputTape       = null;
        bool                 isPs3Conversion  = false;
        bool                 isWiiuConversion = false;
        bool                 isNgcwConversion = false;
        List<TwinSectorInfo> twinSectors      = [];

        bool ret = false;

        if(convertSectors)
        {
            // Decide if sectors are converted with their tags
            ChooseSectorForm(out useLong);

            // Setup tape image support if needed
            inputTape  = _inputImage as ITapeImage;
            outputTape = _outputImage as IWritableTapeImage;

            errno = SetupTapeImage(inputTape, outputTape);

            if(errno != ErrorNumber.NoError) return errno;

            // Determine if PS3 conversion path should be active
            isPs3Conversion = _outputImage is AaruFormat                        &&
                              _mediaType is MediaType.PS3BD or MediaType.PS3DVD &&
                              !_bypassPs3Decryption;

            // Determine if Wii U conversion path should be active
            isWiiuConversion = _outputImage is AaruFormat && _mediaType == MediaType.WUOD && !_bypassWiiuDecryption;

            // Determine if GameCube/Wii conversion path should be active
            isNgcwConversion = _outputImage is AaruFormat                   &&
                               _mediaType is MediaType.GOD or MediaType.WOD &&
                               !(_mediaType == MediaType.WOD && _bypassWiiDecryption);

            // Twin sectors are only kept when the output format can store them and the sectors are copied as they are
            errno = GetTwinSectors(!isPs3Conversion && !isWiiuConversion && !isNgcwConversion, out twinSectors);

            if(errno != ErrorNumber.NoError) return errno;
        }

        // Create the output image file with appropriate settings
        errno = CreateOutputImage();

        if(errno != ErrorNumber.NoError) return errno;

        // Set image metadata in the output file
        errno = SetImageMetadata();

        if(errno != ErrorNumber.NoError) return errno;

        // Prepare metadata and dump hardware information
        Metadata           metadata     = _inputBase.AaruMetadata;
        List<DumpHardware> dumpHardware = _inputBase.DumpHardware;

        if(convertSectors)
        {
            errno = ConvertSectorContents(useLong,
                                          inputTape,
                                          outputTape,
                                          isPs3Conversion,
                                          isWiiuConversion,
                                          isNgcwConversion,
                                          twinSectors);

            if(errno != ErrorNumber.NoError) return errno;
        }

        if(convertFlux && !_aborted)
        {
            errno = ConvertFlux(_inputFlux, _outputFlux);

            if(errno != ErrorNumber.NoError) return errno;
        }

        if(convertBitstreams && !_aborted)
        {
            errno = ConvertBitstreams(_inputBitstream, _outputBitstream);

            if(errno != ErrorNumber.NoError) return errno;
        }

        if((_resume != null || dumpHardware != null) && !_aborted)
        {
            InitProgress?.Invoke();

            PulseProgress?.Invoke(UI.Writing_dump_hardware_list);

            if(_resume != null)
                ret                           = _outputBase.SetDumpHardware(_resume.Tries);
            else if(dumpHardware != null) ret = _outputBase.SetDumpHardware(dumpHardware);

            if(ret)
                UpdateStatus?.Invoke(UI.Written_dump_hardware_list_to_output_image);
            else if(_outputBase.Capabilities.HasFlag(WritableImageCapabilities.CanStoreDumpHardware))
                ErrorMessage?.Invoke(UI.Output_format_did_not_store_dump_hardware_list);

            EndProgress?.Invoke();
        }

        ret = false;

        if((_sidecar != null || metadata != null) && !_aborted)
        {
            InitProgress?.Invoke();
            PulseProgress?.Invoke(UI.Writing_metadata);

            if(_sidecar != null)
                ret                       = _outputBase.SetMetadata(_sidecar);
            else if(metadata != null) ret = _outputBase.SetMetadata(metadata);

            if(ret)
                UpdateStatus?.Invoke(UI.Written_Aaru_Metadata_to_output_image);
            else if(_outputBase.Capabilities.HasFlag(WritableImageCapabilities.CanStoreAaruMetadata))
                ErrorMessage?.Invoke(UI.Output_format_did_not_store_Aaru_Metadata);

            EndProgress?.Invoke();
        }

        if(_aborted)
        {
            UpdateStatus?.Invoke(Localization.Core.Operation_aborted_by_user);
            UpdateStatus?.Invoke(UI.Operation_canceled_the_output_file_is_not_correct);

            return ErrorNumber.Canceled;
        }

        // After all metadata has been copied, enrich title/part number from PS3 sources if still missing
        if(isPs3Conversion) EnrichPs3TitleAndPartNumber();

        // After all metadata has been copied, enrich product code and disc number from Wii U disc header
        if(isWiiuConversion) EnrichWiiuMetadata();

        // After all metadata has been copied, enrich title/part number from GameCube/Wii disc header
        if(isNgcwConversion) EnrichNgcwMetadata();

        var closed = false;

        InitProgress?.Invoke();
        PulseProgress?.Invoke(UI.Closing_output_image);
        closed = _outputBase.Close();
        EndProgress?.Invoke();

        if(!closed)
        {
            StoppingErrorMessage?.Invoke(string.Format(UI.Error_0_closing_output_image_Contents_are_not_correct,
                                                       _outputBase.ErrorMessage));

            return ErrorNumber.WriteError;
        }

        UpdateStatus?.Invoke(UI.Conversion_done);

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

    /// <summary>
    ///     Converts the sectors of the input image, with their media tags, sector tags, tape layout, negative, overflow
    ///     and twin sectors
    /// </summary>
    /// <param name="useLong">Convert sectors in long form</param>
    /// <param name="inputTape">Input image as a tape image, if it is one</param>
    /// <param name="outputTape">Output image as a writable tape image, if it is one</param>
    /// <param name="isPs3Conversion">Sectors are decrypted as a PlayStation 3 disc</param>
    /// <param name="isWiiuConversion">Sectors are decrypted as a Wii U disc</param>
    /// <param name="isNgcwConversion">Sectors are decrypted as a GameCube or Wii disc</param>
    /// <param name="twinSectors">Twin sectors to convert</param>
    /// <returns>Error if the conversion cannot continue</returns>
    ErrorNumber ConvertSectorContents(bool useLong, ITapeImage inputTape, IWritableTapeImage outputTape,
                                      bool isPs3Conversion, bool isWiiuConversion, bool isNgcwConversion,
                                      List<TwinSectorInfo> twinSectors)
    {
        ErrorNumber errno;

        // Inject PS3-specific media tags before copying normal media tags
        if(isPs3Conversion)
        {
            errno = InjectPs3MediaTags();

            if(errno != ErrorNumber.NoError) return errno;
        }

        // Inject Wii U-specific media tags before copying normal media tags
        if(isWiiuConversion)
        {
            errno = InjectWiiuMediaTags();

            if(errno != ErrorNumber.NoError) return errno;
        }

        // Inject GameCube/Wii-specific media tags before copying normal media tags
        if(isNgcwConversion)
        {
            errno = InjectNgcwMediaTags();

            if(errno != ErrorNumber.NoError) return errno;
        }

        // Convert media tags from input to output format
        errno = ConvertMediaTags();

        if(errno != ErrorNumber.NoError && !_force) return errno;

        UpdateStatus?.Invoke(string.Format(UI._0_sectors_to_convert, _inputImage.Info.Sectors));

        // Perform the actual data conversion from input to output image
        if(_inputImage is IOpticalMediaImage inputOptical      &&
           _outputImage is IWritableOpticalImage outputOptical &&
           inputOptical.Tracks != null                         &&
           !isPs3Conversion                                    &&
           !isWiiuConversion                                   &&
           !isNgcwConversion)
        {
            errno = ConvertOptical(inputOptical, outputOptical, useLong);

            if(errno != ErrorNumber.NoError) return errno;
        }
        else if(isWiiuConversion)
        {
            if(_inputImage is IOpticalMediaImage wiiuInputOptical      &&
               _outputImage is IWritableOpticalImage wiiuOutputOptical &&
               wiiuInputOptical.Tracks != null)
            {
                if(!wiiuOutputOptical.SetTracks(wiiuInputOptical.Tracks))
                {
                    StoppingErrorMessage?.Invoke(string.Format(UI.Error_0_sending_tracks_list_to_output_image,
                                                               wiiuOutputOptical.ErrorMessage));

                    return ErrorNumber.WriteError;
                }
            }

            errno = ConvertWiiuSectors();

            if(errno != ErrorNumber.NoError) return errno;
        }
        else if(isPs3Conversion)
        {
            if(_inputImage is IOpticalMediaImage ps3InputOptical      &&
               _outputImage is IWritableOpticalImage ps3OutputOptical &&
               ps3InputOptical.Tracks != null)
            {
                if(!ps3OutputOptical.SetTracks(ps3InputOptical.Tracks))
                {
                    StoppingErrorMessage?.Invoke(string.Format(UI.Error_0_sending_tracks_list_to_output_image,
                                                               ps3OutputOptical.ErrorMessage));

                    return ErrorNumber.WriteError;
                }
            }

            errno = ConvertPs3Sectors();

            if(errno != ErrorNumber.NoError) return errno;
        }
        else if(isNgcwConversion)
        {
            if(_inputImage is IOpticalMediaImage ngcwInputOptical      &&
               _outputImage is IWritableOpticalImage ngcwOutputOptical &&
               ngcwInputOptical.Tracks != null)
            {
                if(!ngcwOutputOptical.SetTracks(ngcwInputOptical.Tracks))
                {
                    StoppingErrorMessage?.Invoke(string.Format(UI.Error_0_sending_tracks_list_to_output_image,
                                                               ngcwOutputOptical.ErrorMessage));

                    return ErrorNumber.WriteError;
                }
            }

            errno = ConvertNgcwSectors(useLong);

            if(errno != ErrorNumber.NoError) return errno;
        }
        else if(ConvertsFloppyLayout)
        {
            // The geometry is not in the tracks
            SetOutputGeometry();

            errno = ConvertFloppy((IFloppyImage)_inputImage, (IWritableFloppyImage)_outputImage, useLong);

            if(errno != ErrorNumber.NoError) return errno;

            // Sectors outside the geometry and twins are in the tracks
            return ErrorNumber.NoError;
        }
        else
        {
            if(inputTape == null || outputTape == null || !inputTape.IsTape)
                SetOutputGeometry();

            errno = ConvertSectors(useLong, inputTape?.IsTape == true);

            if(errno != ErrorNumber.NoError) return errno;

            errno = ConvertSectorsTags(useLong);

            if(errno != ErrorNumber.NoError) return errno;

            if(inputTape != null && outputTape != null && inputTape.IsTape)
            {
                InitProgress?.Invoke();
                var currentFile = 0;

                foreach(TapeFile tapeFile in inputTape.Files)
                {
                    if(_aborted) break;

                    UpdateProgress?.Invoke(string.Format(UI.Converting_file_0_of_partition_1,
                                                         tapeFile.File,
                                                         tapeFile.Partition),
                                           currentFile + 1,
                                           inputTape.Files.Count);

                    outputTape.AddFile(tapeFile);
                    currentFile++;
                }

                EndProgress?.Invoke();

                InitProgress?.Invoke();
                var currentPartition = 0;

                foreach(TapePartition tapePartition in inputTape.TapePartitions)
                {
                    if(_aborted) break;

                    UpdateProgress?.Invoke(string.Format(UI.Converting_tape_partition_0, tapePartition.Number),
                                           currentPartition + 1,
                                           inputTape.TapePartitions.Count);

                    outputTape.AddPartition(tapePartition);
                    currentPartition++;
                }

                EndProgress?.Invoke();
            }
        }

        if(!isPs3Conversion && !isWiiuConversion && _negativeSectors > 0)
        {
            errno = ConvertNegativeSectors(useLong);

            if(errno != ErrorNumber.NoError) return errno;
        }

        if(!isPs3Conversion && !isWiiuConversion && _overflowSectors > 0)
        {
            errno = ConvertOverflowSectors(useLong);

            if(errno != ErrorNumber.NoError) return errno;
        }

        errno = ConvertTwinSectors(useLong,
                                   twinSectors.Where(t => t.negative
                                                              ? t.sectorAddress <= _negativeSectors
                                                              : t.sectorAddress <
                                                                _inputImage.Info.Sectors + _overflowSectors)
                                              .ToList());

        return errno;
    }

    public void Abort()
    {
        _aborted = true;
    }

    /// <summary>Sets the geometry of the output image: the one asked for, or the input image's</summary>
    void SetOutputGeometry()
    {
        (uint cylinders, uint heads, uint sectors) chs =
            _geometryValues != null
                ? (_geometryValues.Value.cylinders, _geometryValues.Value.heads, _geometryValues.Value.sectors)
                : (_inputImage.Info.Cylinders, _inputImage.Info.Heads, _inputImage.Info.SectorsPerTrack);

        UpdateStatus?.Invoke(string.Format(UI.Setting_geometry_to_0_cylinders_1_heads_and_2_sectors_per_track,
                                           chs.cylinders,
                                           chs.heads,
                                           chs.sectors));

        if(!_outputImage.SetGeometry(chs.cylinders, chs.heads, chs.sectors))
        {
            ErrorMessage?.Invoke(string.Format(UI.Error_0_setting_geometry_image_may_be_incorrect_continuing,
                                               _outputImage.ErrorMessage));
        }
    }
}