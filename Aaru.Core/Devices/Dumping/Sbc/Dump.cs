// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : SBC.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Dumps SCSI Block devices.
//
// --[ License ] --------------------------------------------------------------
//
//     This program is free software: you can redistribute it and/or modify
//     it under the terms of the GNU General Public License as
//     published by the Free Software Foundation, either version 3 of the
//     License, or (at your option) any later version.
//
//     This program is distributed in the hope that it will be useful,
//     but WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//     GNU General Public License for more details.
//
//     You should have received a copy of the GNU General Public License
//     along with this program.  If not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// Copyright © 2020-2026 Rebecca Wallander
// ****************************************************************************/

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Aaru.CommonTypes;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Extents;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs.Devices.SCSI;
using Aaru.Core.Devices.Report;
using Aaru.Core.Graphics;
using Aaru.Core.Logging;
using Aaru.Core.Media.Detection;
using Aaru.Decoders.Bluray;
using Aaru.Decoders.DVD;
using Aaru.Decoders.SCSI;
using Aaru.Decoders.SCSI.MMC;
using Aaru.Devices;
using Aaru.Logging;
using Humanizer;
using DVDDecryption = Aaru.Decryption.DVD.Dump;
using Track = Aaru.CommonTypes.Structs.Track;
using TrackType = Aaru.CommonTypes.Enums.TrackType;
using Version = Aaru.CommonTypes.Interop.Version;
using AaruFormat = Aaru.Images.AaruFormat;

// ReSharper disable JoinDeclarationAndInitializer

namespace Aaru.Core.Devices.Dumping;

/// <summary>Implements dumping SCSI Block Commands and Reduced Block Commands devices</summary>
partial class Dump
{
    /// <summary>Dumps a SCSI Block Commands device or a Reduced Block Commands devices</summary>
    /// <param name="opticalDisc">If device contains an optical disc (e.g. DVD or BD)</param>
    /// <param name="mediaTags">Media tags as retrieved in MMC layer</param>
    /// <param name="dskType">Disc type as detected in SCSI or MMC layer</param>
    /// <param name="dvdDecrypt">DVD CSS decryption module</param>
    void Sbc(Dictionary<MediaTagType, byte[]> mediaTags, MediaType dskType, bool opticalDisc,
             DVDDecryption                    dvdDecrypt = null)
    {
        bool               sense;
        byte               scsiMediumType = 0;
        byte               scsiDensityCode = 0;
        var                containsFloppyPage = false;
        ushort             sbcProfile = 0x0001;
        const uint         DvdLeadinSectors = 4096; // Usable Lead-in before LBA 0 per DVD spec (PSN 0x02F000–0x02FFFF)
        const uint         BdFallbackNegativeSectors = 4832 * 32; // Usable lead-in clusters before LBA 0 per BD spec
        double             totalDuration = 0;
        double             currentSpeed = 0;
        double             maxSpeed = double.MinValue;
        double             minSpeed = double.MaxValue;
        Modes.DecodedMode? decMode = null;
        bool               ret;
        ExtentsULong       blankExtents = null;
        var                outputFormat = _outputPlugin as IWritableImage;

        if(opticalDisc)
        {
            opticalDisc = dskType switch
                          {
                              MediaType.REV35 or MediaType.REV70 or MediaType.REV120 => false,
                              _                                                      => true
                          };
        }

        // OmniDrive + NGCW (GameCube/Wii) requires raw reads; enable automatically
        bool dumpRaw = _dumpRaw || _omnidrive && dskType is MediaType.GOD or MediaType.WOD;

        if(dumpRaw && !_dumpRaw)
        {
            UpdateStatus?.Invoke(Localization.Core
                                             .OmniDrive_detected_with_Nintendo_disc_enabling_raw_dumping);
        }

        AaruLogging.WriteLine(Localization.Core.Initializing_reader);
        var   scsiReader = new Reader(_dev, _dev.Timeout, null, _errorLog, dumpRaw, _omnidrive);
        ulong blocks     = scsiReader.GetDeviceBlocks();
        uint  blockSize  = scsiReader.LogicalBlockSize;

        if(!opticalDisc)
        {
            mediaTags = new Dictionary<MediaTagType, byte[]>();

            if(_dev.IsUsb && _dev.UsbDescriptors != null) mediaTags.Add(MediaTagType.USB_Descriptors, null);

            if(_dev.Type == DeviceType.ATAPI) mediaTags.Add(MediaTagType.ATAPI_IDENTIFY, null);

            if(_dev.IsPcmcia && _dev.Cis != null) mediaTags.Add(MediaTagType.PCMCIA_CIS, null);

            sense = _dev.ScsiInquiry(out byte[] cmdBuf, out _);

            if(_private) cmdBuf = DeviceReport.ClearInquiry(cmdBuf);

            mediaTags.Add(MediaTagType.SCSI_INQUIRY, cmdBuf);

            if(!sense)
            {
                UpdateStatus?.Invoke(Localization.Core.Requesting_MODE_SENSE_10);

                sense = _dev.ModeSense10(out cmdBuf,
                                         out _,
                                         false,
                                         true,
                                         ScsiModeSensePageControl.Current,
                                         0x3F,
                                         0xFF,
                                         5,
                                         out _);

                if(!sense || _dev.Error)
                {
                    sense = _dev.ModeSense10(out cmdBuf,
                                             out _,
                                             false,
                                             true,
                                             ScsiModeSensePageControl.Current,
                                             0x3F,
                                             0x00,
                                             5,
                                             out _);
                }

                if(!sense && !_dev.Error)
                {
                    if(Modes.DecodeMode10(cmdBuf, _dev.ScsiType).HasValue)
                    {
                        mediaTags.Add(MediaTagType.SCSI_MODESENSE_10, cmdBuf);
                        decMode = Modes.DecodeMode10(cmdBuf, _dev.ScsiType);
                    }
                }

                UpdateStatus?.Invoke(Localization.Core.Requesting_MODE_SENSE_6);

                sense = _dev.ModeSense6(out cmdBuf,
                                        out _,
                                        false,
                                        ScsiModeSensePageControl.Current,
                                        0x3F,
                                        0x00,
                                        5,
                                        out _);

                if(sense || _dev.Error)
                {
                    sense = _dev.ModeSense6(out cmdBuf,
                                            out _,
                                            false,
                                            ScsiModeSensePageControl.Current,
                                            0x3F,
                                            0x00,
                                            5,
                                            out _);
                }

                if(sense || _dev.Error) sense = _dev.ModeSense(out cmdBuf, out _, 5, out _);

                if(!sense && !_dev.Error)
                {
                    if(Modes.DecodeMode6(cmdBuf, _dev.ScsiType).HasValue)
                    {
                        mediaTags.Add(MediaTagType.SCSI_MODESENSE_6, cmdBuf);
                        decMode = Modes.DecodeMode6(cmdBuf, _dev.ScsiType);
                    }
                }

                if(decMode.HasValue)
                {
                    scsiMediumType = (byte)(decMode?.Header.MediumType ?? default(MediumTypes));

                    if(decMode?.Header.BlockDescriptors?.Length > 0)
                        scsiDensityCode = (byte)(decMode?.Header.BlockDescriptors[0].Density ?? default(DensityType));

                    // TODO: Fix this
                    containsFloppyPage = decMode?.Pages?.Aggregate(containsFloppyPage,
                                                                   static (current, modePage) =>
                                                                       current | modePage.Page == 0x05) ==
                                         true;
                }
            }
        }

        if(dskType == MediaType.Unknown)
        {
            dskType = MediaTypeFromDevice.GetFromScsi((byte)_dev.ScsiType,
                                                      _dev.Manufacturer,
                                                      _dev.Model,
                                                      scsiMediumType,
                                                      scsiDensityCode,
                                                      blocks + 1,
                                                      blockSize,
                                                      _dev.IsUsb,
                                                      opticalDisc);
        }

        if(_dev.ScsiType == PeripheralDeviceTypes.MultiMediaDevice)
            MMC.DetectDiscType(ref dskType, 1, null, _dev, out _, out _, 0, blocks + 1);

        switch(dskType)
        {
            // Hi-MD devices show the disks while in Hi-MD mode, but they cannot be read using any known command
            // SonicStage changes the device mode, so it is no longer a mass storage device, and can only read
            // tracks written by that same application ID (changes between computers).
            case MediaType.MD:
                StoppingErrorMessage?.Invoke(Localization.Core
                                                         .MiniDisc_albums_NetMD_discs_or_user_written_audio_MiniDisc_cannot_be_dumped);

                return;
            case MediaType.Unknown when _dev.IsUsb && containsFloppyPage:
                dskType = MediaType.FlashDrive;

                break;
        }

        if(scsiReader.FindReadCommand(dskType))
        {
            AaruLogging.WriteLine(Localization.Core.ERROR_Cannot_find_correct_read_command_0, scsiReader.ErrorMessage);
            StoppingErrorMessage?.Invoke(Localization.Core.Unable_to_read_medium);

            return;
        }

        if(blocks != 0 && blockSize != 0)
        {
            blocks++;

            UpdateStatus?.Invoke(string.Format(Localization.Core.Media_has_0_blocks_of_1_bytes_each_for_a_total_of_2,
                                               blocks,
                                               blockSize,
                                               ByteSize.FromBytes(blocks * blockSize).ToString("0.000")));
        }

        // Check how many blocks to read, if error show and return
        if(scsiReader.GetBlocksToRead(_maximumReadable))
        {
            AaruLogging.WriteLine(Localization.Core.ERROR_Cannot_get_blocks_to_read_0, scsiReader.ErrorMessage);
            StoppingErrorMessage?.Invoke(scsiReader.ErrorMessage);

            return;
        }

        uint blocksToRead      = scsiReader.BlocksToRead;
        uint logicalBlockSize  = blockSize;
        uint physicalBlockSize = scsiReader.PhysicalBlockSize;

        if(blocks == 0)
        {
            AaruLogging.WriteLine(Localization.Core.ERROR_Unable_to_read_medium_or_empty_medium_present);
            StoppingErrorMessage?.Invoke(Localization.Core.Unable_to_read_medium_or_empty_medium_present);

            return;
        }

        UpdateStatus?.Invoke(string.Format(Localization.Core.Device_reports_0_blocks_1_bytes,
                                           blocks,
                                           blocks * blockSize));

        UpdateStatus?.Invoke(string.Format(Localization.Core.Device_can_read_0_blocks_at_a_time,       blocksToRead));
        UpdateStatus?.Invoke(string.Format(Localization.Core.Device_reports_0_bytes_per_logical_block, blockSize));

        UpdateStatus?.Invoke(string.Format(Localization.Core.Device_reports_0_bytes_per_physical_block,
                                           scsiReader.LongBlockSize));

        UpdateStatus?.Invoke(string.Format(Localization.Core.SCSI_device_type_0,              _dev.ScsiType));
        UpdateStatus?.Invoke(string.Format(Localization.Core.SCSI_medium_type_0,              scsiMediumType));
        UpdateStatus?.Invoke(string.Format(Localization.Core.SCSI_density_type_0,             scsiDensityCode));
        UpdateStatus?.Invoke(string.Format(Localization.Core.SCSI_floppy_mode_page_present_0, containsFloppyPage));
        UpdateStatus?.Invoke(string.Format(Localization.Core.Media_identified_as_0,           dskType.Humanize()));

        uint longBlockSize = scsiReader.LongBlockSize;

        // Largest sector that can be stored, to calculate the maximum needed disk space
        uint maximumSectorSize = dumpRaw ? Math.Max(blockSize, longBlockSize) : blockSize;

        if(dumpRaw)
        {
            if(blockSize == longBlockSize)
            {
                ErrorMessage?.Invoke(!scsiReader.CanReadRaw
                                         ? Localization.Core.Device_doesnt_seem_capable_of_reading_raw_data_from_media
                                         : Localization.Core
                                                       .Device_is_capable_of_reading_raw_data_but_Ive_been_unable_to_guess_correct_sector_size);

                if(!_force)
                {
                    StoppingErrorMessage?.Invoke(Localization.Core
                                                             .If_you_want_to_continue_reading_cooked_data_when_raw_is_not_available_use_the_force_option);

                    // TODO: Exit more gracefully
                    return;
                }

                ErrorMessage?.Invoke(Localization.Core.Continuing_dumping_cooked_data);
            }
            else
            {
                // Only a block will be read, but it contains 16 sectors and command expect sector number not block number
                blocksToRead = 16;

                mediaTags.TryGetValue(MediaTagType.DVD_PFI, out byte[] pfi);
                PFI.PhysicalFormatInformation? decodedPfi = PFI.Decode(pfi, dskType);

                scsiReader.layerbreak = decodedPfi?.Layer0EndPSN ?? 0;
                if(scsiReader.layerbreak == 0) scsiReader.layerbreak = decodedPfi?.DataAreaEndPSN ?? 0;
                scsiReader.otp = decodedPfi?.TrackPath ?? false;

                if(scsiReader.HldtstReadRaw) blocksToRead    = 1;
                if(scsiReader.OmniDriveReadRaw) blocksToRead = scsiReader.OmniDriveReadRawBluray ? 7u : 31u;

                UpdateStatus?.Invoke(string.Format(Localization.Core.Reading_0_raw_bytes_1_cooked_bytes_per_sector,
                                                   longBlockSize,
                                                   blockSize));

                physicalBlockSize = longBlockSize;
                blockSize         = longBlockSize;
            }
        }

        bool ngcwMode = dskType is MediaType.GOD or MediaType.WOD;

        if(ngcwMode)
        {
            if(!scsiReader.OmniDriveReadRaw)
            {
                StoppingErrorMessage?.Invoke(Localization.Core
                                                         .Dumping_Nintendo_GameCube_or_Wii_discs_is_not_yet_implemented);

                return;
            }

            if(outputFormat is not AaruFormat)
            {
                StoppingErrorMessage?.Invoke(string.Format(Localization.Core.Output_format_does_not_support_0,
                                                           MediaTagType.NgcwJunkMap));

                return;
            }

            if(blocksToRead > 16) blocksToRead = 16;
        }

        scsiReader.OmniDriveNintendoMode = ngcwMode;

        ret = true;

        foreach(MediaTagType tag in mediaTags.Keys.Where(tag => !outputFormat.SupportedMediaTags.Contains(tag)))
        {
            ret = false;
            ErrorMessage?.Invoke(string.Format(Localization.Core.Output_format_does_not_support_0, tag));
        }

        if(!ret)
        {
            if(_force)
                ErrorMessage?.Invoke(Localization.Core.Several_media_tags_not_supported_continuing);
            else
            {
                StoppingErrorMessage?.Invoke(Localization.Core.Several_media_tags_not_supported_not_continuing);

                return;
            }
        }

        UpdateStatus?.Invoke(string.Format(Localization.Core.Reading_0_sectors_at_a_time, blocksToRead));

        if(_skip < blocksToRead) _skip = blocksToRead;

        var mhddLog = new MhddLog(_outputPrefix + ".mhddlog.bin",
                                  _dev,
                                  blocks,
                                  blockSize,
                                  blocksToRead,
                                  _private,
                                  _dimensions,
                                  ResumingLogs);

        if(opticalDisc)
        {
            sense = _dev.GetConfiguration(out byte[] cmdBuf,
                                          out _,
                                          0,
                                          MmcGetConfigurationRt.Current,
                                          _dev.Timeout,
                                          out _);

            if(!sense)
            {
                Features.SeparatedFeatures ftr = Features.Separate(cmdBuf);
                sbcProfile = ftr.CurrentProfile;
            }
        }

        var ibgLog       = new IbgLog(_outputPrefix + ".ibg", sbcProfile, ResumingLogs);
        var imageCreated = false;

        if(!opticalDisc)
        {
            if(!CheckFreeSpace(blocks, maximumSectorSize)) return;

            ret = outputFormat.Create(_outputPath, dskType, _formatOptions, blocks, 0, 0, blockSize);

            // Cannot create image
            if(!ret)
            {
                StoppingErrorMessage?.Invoke(Localization.Core.Error_creating_output_image_not_continuing +
                                             Environment.NewLine                                          +
                                             outputFormat.ErrorMessage);

                return;
            }

            if(outputFormat is AaruFormat aif && _errorRecovery > 0) aif.SetErasureCodingAuto((byte)_errorRecovery);

            imageCreated = true;
        }

        double imageWriteDuration      = 0;
        var    writeSingleOpticalTrack = true;
        uint   nominalNegativeSectors  = 0;

        if(opticalDisc)
        {
            if(outputFormat is IWritableOpticalImage opticalPlugin)
            {
                mediaTags.TryGetValue(MediaTagType.DVD_PFI, out byte[] pfi);
                PFI.PhysicalFormatInformation? decodedPfi = PFI.Decode(pfi, dskType);

                if(decodedPfi.HasValue) nominalNegativeSectors = decodedPfi.Value.DataAreaStartPSN;

                if(scsiReader.OmniDriveReadRaw &&
                   decodedPfi.HasValue         &&
                   (dskType >= MediaType.DVDROM && dskType <= MediaType.DVDDownload ||
                    dskType == MediaType.PS2DVD                                     ||
                    dskType == MediaType.PS3DVD                                     ||
                    dskType == MediaType.Nuon                                       ||
                    dskType == MediaType.GOD                                        ||
                    dskType == MediaType.WOD))
                    nominalNegativeSectors = Math.Min(nominalNegativeSectors, DvdLeadinSectors);

                mediaTags.TryGetValue(MediaTagType.BD_DI, out byte[] di);
                DI.DiscInformation? decodedDi = DI.Decode(di);

                if(scsiReader.OmniDriveReadRawBluray) nominalNegativeSectors = BdFallbackNegativeSectors;

                sense = _dev.ReadDiscInformation(out byte[] readBuffer,
                                                 out _,
                                                 MmcDiscInformationDataTypes.DiscInformation,
                                                 _dev.Timeout,
                                                 out _);

                if(!sense)
                {
                    DiscInformation.StandardDiscInformation? discInformation = DiscInformation.Decode000b(readBuffer);

                    // This means the output image can store sessions that are not on a CD, like on a DVD or Blu-ray
                    bool canStoreNotCdSessions =
                        opticalPlugin.OpticalCapabilities.HasFlag(OpticalImageCapabilities.CanStoreNotCdSessions);

                    // This means the output image can store tracks that are not on a CD, like on a DVD or Blu-ray
                    bool canStoreNotCdTracks =
                        opticalPlugin.OpticalCapabilities.HasFlag(OpticalImageCapabilities.CanStoreNotCdTracks);

                    if(discInformation.HasValue)
                    {
                        writeSingleOpticalTrack = false;

                        if(discInformation?.Sessions > 1 && !canStoreNotCdSessions)
                        {
                            if(_force)
                            {
                                ErrorMessage?.Invoke(Localization.Core
                                                                 .Image_does_not_support_multiple_sessions_in_non_Compact_Disc_dumps_continuing);
                            }
                            else
                            {
                                StoppingErrorMessage?.Invoke(Localization.Core
                                                                         .Image_does_not_support_multiple_sessions_in_non_Compact_Disc_dumps_not_continuing);

                                return;
                            }
                        }

                        if((discInformation?.LastTrackLastSession - discInformation?.FirstTrackNumber > 0 ||
                            discInformation?.FirstTrackNumber                                         != 1) &&
                           !canStoreNotCdTracks)
                        {
                            if(_force)
                            {
                                ErrorMessage?.Invoke(Localization.Core
                                                                 .Image_does_not_support_multiple_tracks_in_non_Compact_Disc_dumps_continuing);
                            }
                            else
                            {
                                StoppingErrorMessage?.Invoke(Localization.Core
                                                                         .Image_does_not_support_multiple_tracks_in_non_Compact_Disc_dumps_not_continuing);

                                return;
                            }
                        }

                        UpdateStatus?.Invoke(Localization.Core.Building_track_map);

                        List<Track> tracks = [];

                        for(ushort tno = discInformation.Value.FirstTrackNumber;
                            tno <= discInformation?.LastTrackLastSession;
                            tno++)
                        {
                            sense = _dev.ReadTrackInformation(out readBuffer,
                                                              out _,
                                                              false,
                                                              TrackInformationType.LogicalTrackNumber,
                                                              tno,
                                                              _dev.Timeout,
                                                              out _);

                            if(sense) continue;

                            var trkInfo = TrackInformation.Decode(readBuffer);

                            if(trkInfo is null) continue;

                            // Some drives return this invalid value with recordable discs
                            if(trkInfo.LogicalTrackNumber == 0) continue;

                            // Fixes a firmware bug in some DVD drives
                            if((int)trkInfo.LogicalTrackStartAddress < 0) trkInfo.LogicalTrackStartAddress = 0;

                            // Some drives return this invalid value with recordable discs
                            if(trkInfo.LogicalTrackSize == 0xFFFFFFFF)
                                trkInfo.LogicalTrackSize = (uint)(blocks - trkInfo.LogicalTrackStartAddress);

                            var track = new Track
                            {
                                Sequence          = trkInfo.LogicalTrackNumber,
                                Session           = (ushort)(canStoreNotCdSessions ? trkInfo.SessionNumber : 1),
                                Type              = TrackType.Data,
                                StartSector       = trkInfo.LogicalTrackStartAddress,
                                EndSector         = trkInfo.LogicalTrackSize + trkInfo.LogicalTrackStartAddress - 1,
                                RawBytesPerSector = (int)blockSize,
                                BytesPerSector    = (int)blockSize,
                                SubchannelType    = TrackSubchannelType.None
                            };

                            if(track.EndSector >= blocks) blocks = track.EndSector + 1;

                            tracks.Add(track);
                        }

                        if(tracks.Count == 0)
                        {
                            tracks.Add(new Track
                            {
                                BytesPerSector    = (int)blockSize,
                                EndSector         = blocks - 1,
                                Sequence          = 1,
                                RawBytesPerSector = (int)blockSize,
                                SubchannelType    = TrackSubchannelType.None,
                                Session           = 1,
                                Type              = TrackType.Data
                            });
                        }
                        else
                            tracks = tracks.OrderBy(static t => t.Sequence).ToList();

                        if(!CheckFreeSpace(blocks + nominalNegativeSectors + 15000, maximumSectorSize)) return;

                        ret = outputFormat.Create(_outputPath,
                                                  dskType,
                                                  _formatOptions,
                                                  blocks,
                                                  (outputFormat as IWritableOpticalImage).OpticalCapabilities
                                                 .HasFlag(OpticalImageCapabilities.CanStoreNegativeSectors)
                                                      ? nominalNegativeSectors
                                                      : 0,
                                                  (outputFormat as IWritableOpticalImage).OpticalCapabilities
                                                 .HasFlag(OpticalImageCapabilities.CanStoreOverflowSectors)
                                                      ? 15000u
                                                      : 0,
                                                  blockSize);

                        // Cannot create image
                        if(!ret)
                        {
                            StoppingErrorMessage?.Invoke(Localization.Core.Error_creating_output_image_not_continuing +
                                                         Environment.NewLine                                          +
                                                         outputFormat.ErrorMessage);

                            return;
                        }

                        if(outputFormat is AaruFormat aif && _errorRecovery > 0)
                            aif.SetErasureCodingAuto((byte)_errorRecovery);

                        imageCreated = true;

#if DEBUG
                        foreach(Track trk in tracks)
                        {
                            UpdateStatus?.Invoke(string.Format(Localization.Core
                                                                           .Track_0_starts_at_LBA_1_and_ends_at_LBA_2,
                                                               trk.Sequence,
                                                               trk.StartSector,
                                                               trk.EndSector));
                        }
#endif

                        if(canStoreNotCdTracks)
                        {
                            ret = opticalPlugin.SetTracks(tracks);

                            if(!ret)
                            {
                                StoppingErrorMessage?.Invoke(Localization.Core
                                                                         .Error_sending_tracks_to_output_image_not_continuing +
                                                             Environment.NewLine +
                                                             opticalPlugin.ErrorMessage);

                                return;
                            }
                        }
                        else
                        {
                            opticalPlugin.SetTracks([
                                                        new Track
                                                        {
                                                            BytesPerSector    = (int)blockSize,
                                                            EndSector         = blocks - 1,
                                                            Sequence          = 1,
                                                            RawBytesPerSector = (int)blockSize,
                                                            SubchannelType    = TrackSubchannelType.None,
                                                            Session           = 1,
                                                            Type              = TrackType.Data
                                                        }
                                                    ]);
                        }
                    }
                }
            }
            else
            {
                StoppingErrorMessage?.Invoke(Localization.Core
                                                         .The_specified_image_format_cannot_represent_optical_discs);

                return;
            }
        }
        else if(decMode?.Pages != null)
        {
            var setGeometry = false;

            foreach(Modes.ModePage page in decMode.Value.Pages)
            {
                switch(page.Page)
                {
                    case 0x04 when page.Subpage == 0x00:
                    {
                        Modes.ModePage_04? rigidPage = Modes.DecodeModePage_04(page.PageResponse);

                        if(!rigidPage.HasValue || setGeometry) continue;

                        UpdateStatus?.Invoke(string.Format(Localization.Core
                                                                       .Setting_geometry_to_0_cylinders_1_heads_2_sectors_per_track,
                                                           rigidPage.Value.Cylinders,
                                                           rigidPage.Value.Heads,
                                                           (uint)(blocks /
                                                                  (rigidPage.Value.Cylinders *
                                                                   rigidPage.Value.Heads))));

                        outputFormat.SetGeometry(rigidPage.Value.Cylinders,
                                                 rigidPage.Value.Heads,
                                                 (uint)(blocks / (rigidPage.Value.Cylinders * rigidPage.Value.Heads)));

                        setGeometry = true;

                        break;
                    }
                    case 0x05 when page.Subpage == 0x00:
                    {
                        Modes.ModePage_05? flexiblePage = Modes.DecodeModePage_05(page.PageResponse);

                        if(!flexiblePage.HasValue) continue;

                        UpdateStatus?.Invoke(string.Format(Localization.Core
                                                                       .Setting_geometry_to_0_cylinders_1_heads_2_sectors_per_track,
                                                           flexiblePage.Value.Cylinders,
                                                           flexiblePage.Value.Heads,
                                                           flexiblePage.Value.SectorsPerTrack));

                        outputFormat.SetGeometry(flexiblePage.Value.Cylinders,
                                                 flexiblePage.Value.Heads,
                                                 flexiblePage.Value.SectorsPerTrack);

                        setGeometry = true;

                        break;
                    }
                }
            }
        }

        if(!imageCreated)
        {
            if(!CheckFreeSpace(blocks + nominalNegativeSectors + 15000, maximumSectorSize)) return;

            ret = outputFormat.Create(_outputPath,
                                      dskType,
                                      _formatOptions,
                                      blocks,
                                      (outputFormat as IWritableOpticalImage).OpticalCapabilities
                                                                             .HasFlag(OpticalImageCapabilities
                                                                                 .CanStoreNegativeSectors)
                                          ? nominalNegativeSectors
                                          : 0,
                                      (outputFormat as IWritableOpticalImage).OpticalCapabilities
                                                                             .HasFlag(OpticalImageCapabilities
                                                                                 .CanStoreOverflowSectors)
                                          ? 15000u
                                          : 0,
                                      blockSize);

            // Cannot create image
            if(!ret)
            {
                StoppingErrorMessage?.Invoke(Localization.Core.Error_creating_output_image_not_continuing +
                                             Environment.NewLine                                          +
                                             outputFormat.ErrorMessage);

                return;
            }

            if(outputFormat is AaruFormat aif && _errorRecovery > 0) aif.SetErasureCodingAuto((byte)_errorRecovery);

            if(writeSingleOpticalTrack)
            {
                UpdateStatus?.Invoke(Localization.Core
                                                 .Creating_single_track_as_could_not_retrieve_track_list_from_drive);

                (outputFormat as IWritableOpticalImage)?.SetTracks([
                                                                       new Track
                                                                       {
                                                                           BytesPerSector    = (int)blockSize,
                                                                           EndSector         = blocks - 1,
                                                                           Sequence          = 1,
                                                                           RawBytesPerSector = (int)blockSize,
                                                                           SubchannelType    = TrackSubchannelType.None,
                                                                           Session           = 1,
                                                                           Type              = TrackType.Data
                                                                       }
                                                                   ]);
            }
        }

        DumpHardware currentTry = null;
        ExtentsULong extents    = null;

        ResumeSupport.Process(true,
                              _dev.IsRemovable,
                              blocks,
                              _dev.Manufacturer,
                              _dev.Model,
                              _dev.Serial,
                              _dev.PlatformId,
                              ref _resume,
                              ref currentTry,
                              ref extents,
                              _dev.FirmwareRevision,
                              _private,
                              _force);

        if(_createGraph)
        {
            PFI.PhysicalFormatInformation? decodedPfi = null;
            DI.DiscInformation?            decodedDi  = null;

            if(mediaTags?.TryGetValue(MediaTagType.DVD_PFI, out byte[] pfiBytes) == true)
                decodedPfi = PFI.Decode(pfiBytes, dskType);

            if(mediaTags?.TryGetValue(MediaTagType.BD_DI, out byte[] diBytes) == true) decodedDi = DI.Decode(diBytes);

            bool discIs80Mm = decodedPfi?.DiscSize                                               == DVDSize.Eighty ||
                              decodedDi?.Units?.Any(static s => s.DiscSize == DI.BluSize.Eighty) == true;

            Spiral.DiscParameters discSpiralParameters = Spiral.DiscParametersFromMediaType(dskType, discIs80Mm);

            (ulong? layerBreak, bool oppositeTrackPath) = decodedPfi is not null
                                                              ? Spiral.LayerBreakFromPfi(decodedPfi, blocks)
                                                              : Spiral.LayerBreakFromDi(decodedDi, blocks);

            if(discSpiralParameters is not null)
            {
                _mediaGraph = new Spiral((int)_dimensions,
                                         (int)_dimensions,
                                         discSpiralParameters,
                                         blocks,
                                         layerBreak,
                                         oppositeTrackPath);
            }
            else
                _mediaGraph = new BlockMap((int)_dimensions, (int)_dimensions, blocks);

            _mediaGraph?.TryLoadExisting($"{_outputPrefix}.graph.png");

            if(_mediaGraph is not null)
            {
                foreach(Tuple<ulong, ulong> e in extents.ToArray())
                    _mediaGraph?.PaintSectorsGood(e.Item1, (uint)(e.Item2 - e.Item1 + 1));
            }

            _mediaGraph?.PaintSectorsBad(_resume.BadBlocks);
        }

        if(currentTry == null || extents == null)
        {
            StoppingErrorMessage?.Invoke(Localization.Core.Could_not_process_resume_file_not_continuing);

            return;
        }

        if(_resume.NextBlock > 0)
            UpdateStatus?.Invoke(string.Format(Localization.Core.Resuming_from_block_0, _resume.NextBlock));

        // Set speed
        _speedCapKbps = ComputeSpeedCap();

        if(_speedMultiplier >= 0)
        {
            UpdateStatus?.Invoke(_speed == 0
                                     ? Localization.Core.Setting_speed_to_MAX
                                     : string.Format(Localization.Core.Setting_speed_to_0_x, _speed));

            SetCdSpeedClamped(0xFFFF);
        }

        if(_resume?.BlankExtents != null) blankExtents = ExtentsConverter.FromMetadata(_resume.BlankExtents);

        var newTrim = false;

        if(ngcwMode && !InitializeNgcwContext(dskType, scsiReader, outputFormat)) return;

        if(mediaTags.TryGetValue(MediaTagType.DVD_CMI, out byte[] cmi) &&
           Settings.Settings.Current.EnableDecryption                  &&
           _titleKeys                                                  &&
           dskType               == MediaType.DVDROM                   &&
           (CopyrightType)cmi[0] == CopyrightType.CSS)
        {
            UpdateStatus?.Invoke(Localization.Core.Title_keys_dumping_is_enabled_This_will_be_very_slow);
            _resume.MissingTitleKeys ??= [.. Enumerable.Range(0, (int)blocks).Select(static n => (ulong)n)];
            InitializeMissingTitleKeysCache();
        }

        _dumpStopwatch.Restart();

        if(_dev.ScsiType == PeripheralDeviceTypes.OpticalDevice)
        {
            ReadOpticalData(blocks,
                            blocksToRead,
                            blockSize,
                            currentTry,
                            extents,
                            ref currentSpeed,
                            ref minSpeed,
                            ref maxSpeed,
                            ref totalDuration,
                            scsiReader,
                            mhddLog,
                            ibgLog,
                            ref imageWriteDuration,
                            ref newTrim,
                            ref blankExtents);
        }
        else
        {
            mediaTags.TryGetValue(MediaTagType.DVD_DiscKey_Decrypted, out byte[] discKey);

            if(scsiReader.HldtstReadRaw || scsiReader.ReadBuffer3CReadRaw || scsiReader.OmniDriveReadRaw)
            {
                uint nominalForRaw  = 0;
                uint overflowForRaw = 0;

                if(scsiReader.OmniDriveReadRaw && outputFormat is IWritableOpticalImage optImg)
                {
                    if(optImg.OpticalCapabilities.HasFlag(OpticalImageCapabilities.CanStoreNegativeSectors))
                        nominalForRaw = nominalNegativeSectors;

                    if(optImg.OpticalCapabilities.HasFlag(OpticalImageCapabilities.CanStoreOverflowSectors))
                        overflowForRaw = scsiReader.OmniDriveReadRawBluray ? 0x432u : 100u;
                }

                if(scsiReader.OmniDriveReadRawBluray)
                {
                    ReadRawBdData(blocks,
                                  blocksToRead,
                                  blockSize,
                                  currentTry,
                                  extents,
                                  ref currentSpeed,
                                  ref minSpeed,
                                  ref maxSpeed,
                                  ref totalDuration,
                                  scsiReader,
                                  mhddLog,
                                  ibgLog,
                                  ref imageWriteDuration,
                                  ref newTrim,
                                  nominalForRaw,
                                  overflowForRaw);
                }
                else
                {
                    ReadRawDvdData(blocks,
                                   blocksToRead,
                                   blockSize,
                                   currentTry,
                                   extents,
                                   ref currentSpeed,
                                   ref minSpeed,
                                   ref maxSpeed,
                                   ref totalDuration,
                                   scsiReader,
                                   mhddLog,
                                   ibgLog,
                                   ref imageWriteDuration,
                                   ref newTrim,
                                   discKey ?? null,
                                   nominalForRaw,
                                   overflowForRaw);
                }
            }
            else
            {
                ReadSbcData(blocks,
                            blocksToRead,
                            blockSize,
                            currentTry,
                            extents,
                            ref currentSpeed,
                            ref minSpeed,
                            ref maxSpeed,
                            ref totalDuration,
                            scsiReader,
                            mhddLog,
                            ibgLog,
                            ref imageWriteDuration,
                            ref newTrim,
                            dvdDecrypt,
                            discKey ?? null);
            }
        }

        _dumpStopwatch.Stop();
        mhddLog.Flush();

        ibgLog.Close(_dev,
                     blocks,
                     blockSize,
                     _dumpStopwatch.Elapsed.TotalSeconds,
                     currentSpeed                     * 1024,
                     _dumpedBytes / 1024d / _dumpStopwatch.Elapsed.TotalSeconds,
                     _devicePath);

        UpdateStatus?.Invoke(string.Format(_aborted ? Localization.Core.Dump_aborted_after_0 : Localization.Core.Dump_finished_in_0,
                                           _dumpStopwatch.Elapsed.Humanize(minUnit: TimeUnit.Second)));

        ReportAverageSpeed(Localization.Core.Average_dump_speed_0, _dumpStopwatch.Elapsed);

        ReportAverageSpeed(Localization.Core.Average_write_speed_0, imageWriteDuration.Seconds());


#region Trimming

        if(AddFailedProbeBlocks(scsiReader.FailedProbeBlocks, 0, scsiReader.ProbeBlock, extents)) newTrim = true;

        mediaTags.TryGetValue(MediaTagType.DVD_DiscKey_Decrypted, out byte[] mediaTag);

        if(_resume.BadBlocks.Count > 0 && !_aborted && _trim && newTrim)
        {
            _trimStopwatch.Restart();
            UpdateStatus?.Invoke(Localization.Core.Trimming_skipped_sectors);

            InitProgress?.Invoke();

            TrimSbcData(scsiReader, extents, currentTry, blankExtents, mediaTag ?? null, mhddLog);

            EndProgress?.Invoke();
            _trimStopwatch.Stop();

            UpdateStatus?.Invoke(string.Format(Localization.Core.Trimming_finished_in_0,
                                               _trimStopwatch.Elapsed.Humanize(minUnit: TimeUnit.Second)));

            _trimStopwatch.Stop();
        }

#endregion Trimming

#region Error handling

        if(_resume.BadBlocks.Count > 0 && !_aborted && RetryEnabled)
            RetrySbcData(scsiReader,
                         currentTry,
                         extents,
                         ref totalDuration,
                         blankExtents,
                         mediaTag ?? null,
                         mhddLog,
                         RetryUnitSize(dskType));

        mhddLog.Close();

        SyncMissingTitleKeysToResume();

        if(MissingTitleKeyCount() > 0                 &&
           !_aborted                                  &&
           RetryEnabled                           &&
           Settings.Settings.Current.EnableDecryption &&
           _titleKeys                                 &&

           // Unnecessary since keys are already in raw data
           !scsiReader.ReadBuffer3CReadRaw &&
           !scsiReader.OmniDriveReadRaw    &&
           !scsiReader.HldtstReadRaw       &&
           mediaTag is not null)
            RetryTitleKeys(dvdDecrypt, mediaTag, ref totalDuration);

#endregion Error handling

        // The medium kind, and whether it can be measured at all, comes from the drive profile
        if(opticalDisc && _dev.ScsiType == PeripheralDeviceTypes.MultiMediaDevice)
            MeasureDpm(outputFormat as IWritableOpticalImage);

        if(ngcwMode) FinalizeNgcwContext(outputFormat);

        if(opticalDisc)
        {
            foreach(KeyValuePair<MediaTagType, byte[]> tag in mediaTags)
            {
                if(tag.Value is null)
                {
                    AaruLogging.Error(Localization.Core.Error_Tag_type_0_is_null_skipping, tag.Key);

                    continue;
                }

                ret = outputFormat.WriteMediaTag(tag.Value, tag.Key);

                if(ret || _force) continue;

                // Cannot write tag to image
                StoppingErrorMessage?.Invoke(string.Format(Localization.Core.Cannot_write_tag_0, tag.Key));

                return;
            }
        }
        else
        {
            if(!_dev.IsRemovable || _dev.IsUsb)
            {
                if(_dev.IsUsb && _dev.UsbDescriptors != null)
                {
                    UpdateStatus?.Invoke(Localization.Core.Reading_USB_descriptors);
                    ret = outputFormat.WriteMediaTag(_dev.UsbDescriptors, MediaTagType.USB_Descriptors);

                    if(!ret && !_force)
                    {
                        StoppingErrorMessage?.Invoke(Localization.Core.Cannot_write_USB_descriptors +
                                                     Environment.NewLine                            +
                                                     outputFormat.ErrorMessage);

                        return;
                    }
                }

                byte[] cmdBuf;

                if(_dev.Type == DeviceType.ATAPI)
                {
                    UpdateStatus?.Invoke(Localization.Core.Requesting_ATAPI_IDENTIFY_PACKET_DEVICE);
                    sense = _dev.AtapiIdentify(out cmdBuf, out _);

                    if(!sense)
                    {
                        if(_private) cmdBuf = DeviceReport.ClearIdentify(cmdBuf);

                        ret = outputFormat.WriteMediaTag(cmdBuf, MediaTagType.ATAPI_IDENTIFY);

                        if(!ret && !_force)
                        {
                            StoppingErrorMessage?.Invoke(Localization.Core.Cannot_write_ATAPI_IDENTIFY_PACKET_DEVICE +
                                                         Environment.NewLine                                         +
                                                         outputFormat.ErrorMessage);

                            return;
                        }
                    }
                }

                sense = _dev.ScsiInquiry(out cmdBuf, out _);

                if(!sense)
                {
                    UpdateStatus?.Invoke(Localization.Core.Requesting_SCSI_INQUIRY);
                    ret = outputFormat.WriteMediaTag(cmdBuf, MediaTagType.SCSI_INQUIRY);

                    if(!ret && !_force)
                    {
                        StoppingErrorMessage?.Invoke(Localization.Core.Cannot_write_SCSI_INQUIRY);

                        return;
                    }

                    UpdateStatus?.Invoke(Localization.Core.Requesting_MODE_SENSE_10);

                    sense = _dev.ModeSense10(out cmdBuf,
                                             out _,
                                             false,
                                             true,
                                             ScsiModeSensePageControl.Current,
                                             0x3F,
                                             0xFF,
                                             5,
                                             out _);

                    if(!sense || _dev.Error)
                    {
                        sense = _dev.ModeSense10(out cmdBuf,
                                                 out _,
                                                 false,
                                                 true,
                                                 ScsiModeSensePageControl.Current,
                                                 0x3F,
                                                 0x00,
                                                 5,
                                                 out _);
                    }

                    if(!sense && !_dev.Error)
                    {
                        if(Modes.DecodeMode10(cmdBuf, _dev.ScsiType).HasValue)
                        {
                            ret = outputFormat.WriteMediaTag(cmdBuf, MediaTagType.SCSI_MODESENSE_10);

                            if(!ret && !_force)
                            {
                                StoppingErrorMessage?.Invoke(Localization.Core.Cannot_write_SCSI_MODE_SENSE_10 +
                                                             Environment.NewLine                               +
                                                             outputFormat.ErrorMessage);

                                return;
                            }
                        }
                    }

                    UpdateStatus?.Invoke(Localization.Core.Requesting_MODE_SENSE_6);

                    sense = _dev.ModeSense6(out cmdBuf,
                                            out _,
                                            false,
                                            ScsiModeSensePageControl.Current,
                                            0x3F,
                                            0x00,
                                            5,
                                            out _);

                    if(sense || _dev.Error)
                    {
                        sense = _dev.ModeSense6(out cmdBuf,
                                                out _,
                                                false,
                                                ScsiModeSensePageControl.Current,
                                                0x3F,
                                                0x00,
                                                5,
                                                out _);
                    }

                    if(sense || _dev.Error) sense = _dev.ModeSense(out cmdBuf, out _, 5, out _);

                    if(!sense && !_dev.Error)
                    {
                        if(Modes.DecodeMode6(cmdBuf, _dev.ScsiType).HasValue)
                        {
                            ret = outputFormat.WriteMediaTag(cmdBuf, MediaTagType.SCSI_MODESENSE_6);

                            if(!ret && !_force)
                            {
                                StoppingErrorMessage?.Invoke(Localization.Core.Cannot_write_SCSI_MODE_SENSE_6 +
                                                             Environment.NewLine                              +
                                                             outputFormat.ErrorMessage);

                                return;
                            }
                        }
                    }
                }
            }
        }

        _resume.BadBlocks.Sort();

        foreach(ulong bad in _resume.BadBlocks)
            AaruLogging.WriteLine(Localization.Core.Sector_0_could_not_be_read, bad);

        currentTry.Extents = ExtentsConverter.ToMetadata(extents);

        outputFormat.SetDumpHardware(_resume.Tries);

        // TODO: Media Serial Number
        // TODO: Non-removable drive information
        var metadata = new CommonTypes.Structs.ImageInfo
        {
            Application        = "Aaru",
            ApplicationVersion = Version.GetInformationalVersion()
        };

        if(!outputFormat.SetImageInfo(metadata))
        {
            ErrorMessage?.Invoke(Localization.Core.Error_0_setting_metadata +
                                 Environment.NewLine                        +
                                 outputFormat.ErrorMessage);
        }

        if(_preSidecar != null) outputFormat.SetMetadata(_preSidecar);

        UpdateStatus?.Invoke(Localization.Core.Closing_output_file);
        _imageCloseStopwatch.Restart();
        outputFormat.Close();
        _imageCloseStopwatch.Stop();

        UpdateStatus?.Invoke(string.Format(Localization.Core.Closed_in_0,
                                           _imageCloseStopwatch.Elapsed.Humanize(minUnit: TimeUnit.Second)));

        if(_aborted)
        {
            UpdateStatus?.Invoke(Localization.Core.Aborted);

            return;
        }

        ReReadVerifySbc(scsiReader, blocks, blockSize, blocksToRead, dumpRaw, ngcwMode, mediaTags);

        double totalChkDuration = 0;

        if(_metadata)
        {
            // TODO: Layers
            if(opticalDisc)
                WriteOpticalSidecar(blockSize, blocks, dskType, null, mediaTags, 1, out totalChkDuration, null);
            else
            {
                UpdateStatus?.Invoke(Localization.Core.Creating_sidecar);
                IFilter     filter      = PluginRegister.Singleton.GetFilter(_outputPath);
                var         inputPlugin = ImageFormat.Detect(filter) as IMediaImage;
                ErrorNumber opened      = inputPlugin?.Open(filter) ?? ErrorNumber.UnrecognizedFormat;

                if(opened != ErrorNumber.NoError)
                {
                    StoppingErrorMessage?.Invoke(string.Format(Localization.Core.Error_0_opening_created_image,
                                                               opened));

                    return;
                }

                _sidecarStopwatch.Restart();
                _sidecarClass                      = new Sidecar(inputPlugin, _outputPath, filter.Id, _encoding, false);
                _sidecarClass.InitProgressEvent    += InitProgress;
                _sidecarClass.UpdateProgressEvent  += UpdateProgress;
                _sidecarClass.EndProgressEvent     += EndProgress;
                _sidecarClass.InitProgressEvent2   += InitProgress2;
                _sidecarClass.UpdateProgressEvent2 += UpdateProgress2;
                _sidecarClass.EndProgressEvent2    += EndProgress2;
                _sidecarClass.UpdateStatusEvent    += UpdateStatus;
                Metadata sidecar = _sidecarClass.Create();
                _sidecarStopwatch.Stop();

                if(!_aborted)
                {
                    totalChkDuration = _sidecarStopwatch.Elapsed.TotalMilliseconds;

                    UpdateStatus?.Invoke(string.Format(Localization.Core.Sidecar_created_in_0,
                                                       _sidecarStopwatch.Elapsed.Humanize(minUnit: TimeUnit.Second)));

                    UpdateStatus?.Invoke(string.Format(Localization.Core.Average_checksum_speed_0,
                                                       ByteSize.FromBytes(blockSize * (blocks + 1))
                                                               .Per(totalChkDuration.Milliseconds())
                                                               .Humanize()));

                    if(_preSidecar != null)
                    {
                        _preSidecar.BlockMedias = sidecar.BlockMedias;
                        sidecar                 = _preSidecar;
                    }

                    // All USB flash drives report as removable, even if the media is not removable
                    if(!_dev.IsRemovable || _dev.IsUsb)
                    {
                        if(_dev.IsUsb && _dev.UsbDescriptors != null)
                        {
                            if(outputFormat.SupportedMediaTags.Contains(MediaTagType.USB_Descriptors))
                            {
                                sidecar.BlockMedias[0].Usb = new Usb
                                {
                                    ProductID = _dev.UsbProductId,
                                    VendorID  = _dev.UsbVendorId,
                                    Descriptors = new CommonTypes.AaruMetadata.Dump
                                    {
                                        Image     = _outputPath,
                                        Size      = (ulong)_dev.UsbDescriptors.Length,
                                        Checksums = Checksum.GetChecksums(_dev.UsbDescriptors)
                                    }
                                };
                            }
                        }

                        byte[] cmdBuf;

                        if(_dev.Type == DeviceType.ATAPI)
                        {
                            sense = _dev.AtapiIdentify(out cmdBuf, out _);

                            if(!sense)
                            {
                                if(outputFormat.SupportedMediaTags.Contains(MediaTagType.ATAPI_IDENTIFY))
                                {
                                    sidecar.BlockMedias[0].ATA = new ATA
                                    {
                                        Identify = new CommonTypes.AaruMetadata.Dump
                                        {
                                            Image     = _outputPath,
                                            Size      = (ulong)cmdBuf.Length,
                                            Checksums = Checksum.GetChecksums(cmdBuf)
                                        }
                                    };
                                }
                            }
                        }

                        sense = _dev.ScsiInquiry(out cmdBuf, out _);

                        if(!sense)
                        {
                            if(outputFormat.SupportedMediaTags.Contains(MediaTagType.SCSI_INQUIRY))
                            {
                                sidecar.BlockMedias[0].SCSI = new SCSI
                                {
                                    Inquiry = new CommonTypes.AaruMetadata.Dump
                                    {
                                        Image     = _outputPath,
                                        Size      = (ulong)cmdBuf.Length,
                                        Checksums = Checksum.GetChecksums(cmdBuf)
                                    }
                                };
                            }

                            // TODO: SCSI Extended Vendor Page descriptors
                            /*
                            UpdateStatus?.Invoke("Reading SCSI Extended Vendor Page Descriptors.");
                            dumpLog.WriteLine("Reading SCSI Extended Vendor Page Descriptors.");
                            sense = dev.ScsiInquiry(out cmdBuf, out _, 0x00);
                            if(!sense)
                            {
                                byte[] pages = EVPD.DecodePage00(cmdBuf);

                                if(pages != null)
                                {
                                    List<Evpd> evpds = new();
                                    foreach(byte page in pages)
                                    {
                                        dumpLog.WriteLine("Requesting page {0:X2}h.", page);
                                        sense = dev.ScsiInquiry(out cmdBuf, out _, page);
                                        if(sense) continue;

                                        Evpd evpd = new()
                                        {
                                            Image = $"{outputPrefix}.evpd_{page:X2}h.bin",
                                            Checksums = Checksum.GetChecksums(cmdBuf),
                                            Size = cmdBuf.Length
                                        };
                                        evpd.Checksums = Checksum.GetChecksums(cmdBuf);
                                        DataFile.WriteTo("SCSI Dump", evpd.Image, cmdBuf);
                                        evpds.Add(evpd);
                                    }

                                    if(evpds.Count > 0) sidecar.BlockMedias[0].SCSI.Evpds = evpds;
                                }
                            }
                            */

                            UpdateStatus?.Invoke(Localization.Core.Requesting_MODE_SENSE_10);

                            sense = _dev.ModeSense10(out cmdBuf,
                                                     out _,
                                                     false,
                                                     true,
                                                     ScsiModeSensePageControl.Current,
                                                     0x3F,
                                                     0xFF,
                                                     5,
                                                     out _);

                            if(!sense || _dev.Error)
                            {
                                sense = _dev.ModeSense10(out cmdBuf,
                                                         out _,
                                                         false,
                                                         true,
                                                         ScsiModeSensePageControl.Current,
                                                         0x3F,
                                                         0x00,
                                                         5,
                                                         out _);
                            }

                            if(!sense && !_dev.Error)
                            {
                                if(Modes.DecodeMode10(cmdBuf, _dev.ScsiType).HasValue)
                                {
                                    if(outputFormat.SupportedMediaTags.Contains(MediaTagType.SCSI_MODESENSE_10))
                                    {
                                        sidecar.BlockMedias[0].SCSI.ModeSense10 = new CommonTypes.AaruMetadata.Dump
                                        {
                                            Image     = _outputPath,
                                            Size      = (ulong)cmdBuf.Length,
                                            Checksums = Checksum.GetChecksums(cmdBuf)
                                        };
                                    }
                                }
                            }

                            UpdateStatus?.Invoke(Localization.Core.Requesting_MODE_SENSE_6);

                            sense = _dev.ModeSense6(out cmdBuf,
                                                    out _,
                                                    false,
                                                    ScsiModeSensePageControl.Current,
                                                    0x3F,
                                                    0x00,
                                                    5,
                                                    out _);

                            if(sense || _dev.Error)
                            {
                                sense = _dev.ModeSense6(out cmdBuf,
                                                        out _,
                                                        false,
                                                        ScsiModeSensePageControl.Current,
                                                        0x3F,
                                                        0x00,
                                                        5,
                                                        out _);
                            }

                            if(sense || _dev.Error) sense = _dev.ModeSense(out cmdBuf, out _, 5, out _);

                            if(!sense && !_dev.Error)
                            {
                                if(Modes.DecodeMode6(cmdBuf, _dev.ScsiType).HasValue)
                                {
                                    if(outputFormat.SupportedMediaTags.Contains(MediaTagType.SCSI_MODESENSE_6))
                                    {
                                        sidecar.BlockMedias[0].SCSI.ModeSense = new CommonTypes.AaruMetadata.Dump
                                        {
                                            Image     = _outputPath,
                                            Size      = (ulong)cmdBuf.Length,
                                            Checksums = Checksum.GetChecksums(cmdBuf)
                                        };
                                    }
                                }
                            }
                        }
                    }

                    List<(ulong start, string type)> filesystems = [];

                    if(sidecar.BlockMedias[0].FileSystemInformation != null)
                    {
                        filesystems.AddRange(from partition in sidecar.BlockMedias[0].FileSystemInformation
                                             where partition.FileSystems != null
                                             from fileSystem in partition.FileSystems
                                             select (partition.StartSector, fileSystem.Type));
                    }

                    if(filesystems.Count > 0)
                    {
                        foreach(var filesystem in filesystems.Select(static o => new
                                                              {
                                                                  o.start,
                                                                  o.type
                                                              })
                                                             .Distinct())
                        {
                            UpdateStatus?.Invoke(string.Format(Localization.Core.Found_filesystem_0_at_sector_1,
                                                               filesystem.type,
                                                               filesystem.start));
                        }
                    }

                    sidecar.BlockMedias[0].Dimensions = Dimensions.FromMediaType(dskType);

                    (string type, string subType) xmlType = CommonTypes.Metadata.MediaType.MediaTypeToString(dskType);

                    sidecar.BlockMedias[0].MediaType    = xmlType.type;
                    sidecar.BlockMedias[0].MediaSubType = xmlType.subType;

                    // TODO: Implement device firmware revision
                    if(!_dev.IsRemovable || _dev.IsUsb)
                    {
                        if(_dev.Type == DeviceType.ATAPI)
                            sidecar.BlockMedias[0].Interface = "ATAPI";
                        else if(_dev.IsUsb)
                            sidecar.BlockMedias[0].Interface = "USB";
                        else if(_dev.IsFireWire)
                            sidecar.BlockMedias[0].Interface = "FireWire";
                        else
                            sidecar.BlockMedias[0].Interface = "SCSI";
                    }

                    sidecar.BlockMedias[0].LogicalBlocks     = blocks;
                    sidecar.BlockMedias[0].PhysicalBlockSize = physicalBlockSize;
                    sidecar.BlockMedias[0].LogicalBlockSize  = logicalBlockSize;
                    sidecar.BlockMedias[0].Manufacturer      = _dev.Manufacturer;
                    sidecar.BlockMedias[0].Model             = _dev.Model;

                    if(!_private) sidecar.BlockMedias[0].Serial = _dev.Serial;

                    sidecar.BlockMedias[0].Size = blocks * blockSize;

                    if(_dev.IsRemovable) sidecar.BlockMedias[0].DumpHardware = _resume.Tries;

                    UpdateStatus?.Invoke(Localization.Core.Writing_metadata_sidecar);

                    var jsonFs = new FileStream(_outputPrefix + ".metadata.json", FileMode.Create);

                    JsonSerializer.Serialize(jsonFs,
                                             new MetadataJson
                                             {
                                                 AaruMetadata = sidecar
                                             },
                                             typeof(MetadataJson),
                                             MetadataJsonContext.Default);

                    jsonFs.Close();
                }
            }
        }

        UpdateStatus?.Invoke("");

        ReportTotalTime(totalDuration, totalChkDuration, imageWriteDuration);

        ReportAverageSpeed(Localization.Core.Average_speed_0, _dumpStopwatch.Elapsed);

        if(maxSpeed > 0)
        {
            UpdateStatus?.Invoke(string.Format(Localization.Core.Fastest_speed_burst_0,
                                               ByteSize.FromMegabytes(maxSpeed).Per(_oneSecond).Humanize()));
        }

        if(minSpeed is > 0 and < double.MaxValue)
        {
            UpdateStatus?.Invoke(string.Format(Localization.Core.Slowest_speed_burst_0,
                                               ByteSize.FromMegabytes(minSpeed).Per(_oneSecond).Humanize()));
        }

        UpdateStatus?.Invoke(string.Format(Localization.Core._0_sectors_could_not_be_read, _resume.BadBlocks.Count));
        UpdateStatus?.Invoke("");

        Statistics.AddMedia(dskType, true);
    }
}