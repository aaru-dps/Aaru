// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Retrode.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Dumping SNES/MD/GEN/MS/N64/GB/GB/GBA carts with a Retrode.
//
// --[ Description ] ----------------------------------------------------------
//
//     Handles dumping using a Retrode.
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
// ****************************************************************************/

using System;
using System.Linq;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Extents;
using Aaru.CommonTypes.Interfaces;
using Aaru.Core.Graphics;
using Aaru.Logging;
using Humanizer;
using Version = Aaru.CommonTypes.Interop.Version;

namespace Aaru.Core.Devices.Dumping;

public partial class Dump
{
    static readonly byte[] _sfcExtension     = "SFC"u8.ToArray();
    static readonly byte[] _genesisExtension = "BIN"u8.ToArray();
    static readonly byte[] _smsExtension     = "SMS"u8.ToArray();
    static readonly byte[] _z64Extension     = "Z64"u8.ToArray();
    static readonly byte[] _gbExtension      = "GB "u8.ToArray();
    static readonly byte[] _gbcExtension     = "GBC"u8.ToArray();
    static readonly byte[] _gbaExtension     = "GBA"u8.ToArray();

    /// <summary>Dumps a game cartridge using a Retrode adapter</summary>
    void Retrode()
    {
        bool sense = _dev.Read10(out byte[] buffer,
                                 out _,
                                 0,
                                 false,
                                 true,
                                 false,
                                 false,
                                 0,
                                 512,
                                 0,
                                 1,
                                 _dev.Timeout,
                                 out _);

        if(sense)
        {
            StoppingErrorMessage?.Invoke(Localization.Core.Could_not_read);

            return;
        }

        var tmp = new byte[8];

        Array.Copy(buffer, 0x36, tmp, 0, 8);

        // UMDs are stored inside a FAT16 volume
        if(!tmp.SequenceEqual(_fatSignature))
        {
            StoppingErrorMessage?.Invoke(Localization.Core.Retrode_partition_not_recognized_not_dumping);

            return;
        }

        var  fatStart          = (ushort)((buffer[0x0F] << 8)                      + buffer[0x0E]);
        var  sectorsPerFat     = (ushort)((buffer[0x17] << 8)                      + buffer[0x16]);
        var  rootStart         = (ushort)(sectorsPerFat                        * 2 + fatStart);
        var  rootSize          = (ushort)(((buffer[0x12] << 8) + buffer[0x11]) * 32 / 512);
        byte sectorsPerCluster = buffer[0x0D];

        UpdateStatus?.Invoke(string.Format(Localization.Core.Reading_root_directory_in_sector_0, rootStart));

        sense = _dev.Read10(out buffer, out _, 0, false, true, false, false, rootStart, 512, 0, 1, _dev.Timeout, out _);

        if(sense)
        {
            StoppingErrorMessage?.Invoke(Localization.Core.Could_not_read);

            return;
        }

        int romPos;
        var sfcFound     = false;
        var genesisFound = false;
        var smsFound     = false;
        var n64Found     = false;
        var gbFound      = false;
        var gbcFound     = false;
        var gbaFound     = false;
        tmp = new byte[3];

        for(romPos = 0; romPos < buffer.Length; romPos += 0x20)
        {
            Array.Copy(buffer, romPos + 8, tmp, 0, 3);

            if(tmp.SequenceEqual(_sfcExtension))
            {
                sfcFound = true;

                break;
            }

            if(tmp.SequenceEqual(_genesisExtension))
            {
                genesisFound = true;

                break;
            }

            if(tmp.SequenceEqual(_smsExtension))
            {
                smsFound = true;

                break;
            }

            if(tmp.SequenceEqual(_z64Extension))
            {
                n64Found = true;

                break;
            }

            if(tmp.SequenceEqual(_gbExtension))
            {
                gbFound = true;

                break;
            }

            if(tmp.SequenceEqual(_gbcExtension))
            {
                gbcFound = true;

                break;
            }

            if(!tmp.SequenceEqual(_gbaExtension)) continue;

            gbaFound = true;

            break;
        }

        if(!sfcFound && !genesisFound && !smsFound && !n64Found && !gbaFound && !gbFound && !gbcFound)
        {
            StoppingErrorMessage?.Invoke(Localization.Core.No_cartridge_found_not_dumping);

            return;
        }

        var cluster = BitConverter.ToUInt16(buffer, romPos + 0x1A);
        var romSize = BitConverter.ToUInt32(buffer, romPos + 0x1C);

        MediaType mediaType = gbaFound
                                  ? MediaType.GameBoyAdvanceGamePak
                                  : gbFound || gbcFound
                                      ? MediaType.GameBoyGamePak
                                      : n64Found
                                          ? MediaType.N64GamePak
                                          : smsFound
                                              ? MediaType.MasterSystemCartridge
                                              : genesisFound
                                                  ? MediaType.MegaDriveCartridge
                                                  : MediaType.SNESGamePak;

        uint               blocksToRead  = 64;
        double             totalDuration = 0;
        double             currentSpeed  = 0;
        double             maxSpeed      = double.MinValue;
        double             minSpeed      = double.MaxValue;
        ReadOnlySpan<byte> senseBuf;

        if(_outputPlugin is not IByteAddressableImage outputBai || !outputBai.SupportedMediaTypes.Contains(mediaType))
        {
            StoppingErrorMessage?.Invoke(Localization.Core
                                                     .The_specified_format_does_not_support_the_inserted_cartridge);

            return;
        }

        sense = _dev.Read10(out byte[] readBuffer,
                            out _,
                            0,
                            false,
                            true,
                            false,
                            false,
                            0,
                            512,
                            0,
                            1,
                            _dev.Timeout,
                            out _);

        if(sense)
        {
            StoppingErrorMessage?.Invoke(Localization.Core.Could_not_read);

            return;
        }

        var  startSector  = (uint)(rootStart + rootSize + (cluster - 2) * sectorsPerCluster);
        uint romSectors   = romSize / 512;
        uint romRemaining = romSize % 512;

        UpdateStatus?.Invoke(string.Format(Localization.Core.Cartridge_has_0_bytes_1,
                                           romSize,
                                           ByteSize.FromBytes(romSize).ToString("0.000")));

        UpdateStatus?.Invoke(string.Format(Localization.Core.Media_identified_as_0, mediaType.Humanize()));

        if(!CheckFreeSpace(romSectors + 1, 512)) return;

        ErrorNumber ret = outputBai.Create(_outputPath, mediaType, _formatOptions, romSize);

        // Cannot create image
        if(ret != ErrorNumber.NoError)
        {
            StoppingErrorMessage?.Invoke(Localization.Core.Error_creating_output_image_not_continuing +
                                         Environment.NewLine                                          +
                                         outputBai.ErrorMessage);

            return;
        }

        if(_createGraph) _mediaGraph = new BlockMap((int)_dimensions, (int)_dimensions, romSectors);

        _dumpStopwatch.Restart();
        double imageWriteDuration = 0;

        _speedStopwatch.Restart();
        SpeedMeter   speedMeter     = new();
        ExtentsULong erroredSectors = new();
        InitProgress?.Invoke();

        for(ulong i = 0; i < romSectors; i += blocksToRead)
        {
            if(_aborted)
            {
                UpdateStatus?.Invoke(Localization.Core.Aborted);

                break;
            }

            if(romSectors - i < blocksToRead) blocksToRead = (uint)(romSectors - i);

            if(currentSpeed > maxSpeed && currentSpeed > 0) maxSpeed = currentSpeed;

            if(currentSpeed < minSpeed && currentSpeed > 0) minSpeed = currentSpeed;

            UpdateProgress?.Invoke(string.Format(Localization.Core.Reading_byte_0_of_1_2,
                                                 i * 512,
                                                 romSize,
                                                 ByteSize.FromMegabytes(currentSpeed).Per(_oneSecond).Humanize()),
                                   (long)i * 512,
                                   romSize);

            _speedStopwatch.Restart();

            sense = _dev.Read10(out readBuffer,
                                out senseBuf,
                                0,
                                false,
                                true,
                                false,
                                false,
                                (uint)(startSector + i),
                                512,
                                0,
                                (ushort)blocksToRead,
                                _dev.Timeout,
                                out _);

            _speedStopwatch.Stop();
            totalDuration += _speedStopwatch.Elapsed.TotalMilliseconds;

            // The read failed because the connection to the remote was lost, not because of the media
            if(_dev.IsConnectionLost) continue;

            _writeStopwatch.Restart();

            if(!sense && !_dev.Error)
            {
                outputBai.WriteBytes(readBuffer, 0, readBuffer.Length, out _);
                imageWriteDuration += _writeStopwatch.Elapsed.TotalSeconds;
                _mediaGraph.PaintSectorsGood(i, blocksToRead);
            }
            else
            {
                _errorLog?.WriteLine(i, _dev.Error, _dev.LastError, senseBuf);

                // TODO: Reset device after X errors
                if(_stopOnError) return; // TODO: Return more cleanly

                AaruLogging.WriteLine(Localization.Core.Skipping_0_bytes_from_errored_byte_1, _skip * 512, i * 512);

                // Fill the skipped sectors so the data after them is written at its right position
                int skippedBytes = (int)(Math.Min(_skip, romSectors - i) * 512);
                outputBai.WriteBytes(new byte[skippedBytes], 0, skippedBytes, out _);
                erroredSectors.Add(i, Math.Min(i + _skip, romSectors) - 1);
                i += _skip - blocksToRead;
            }

            _writeStopwatch.Stop();

            UpdateSpeed(speedMeter, blocksToRead * 512, ref currentSpeed, sense || _dev.Error);
        }

        _speedStopwatch.Stop();

        if(romRemaining > 0 && !_aborted)
        {
            if(currentSpeed > maxSpeed && currentSpeed > 0) maxSpeed = currentSpeed;

            if(currentSpeed < minSpeed && currentSpeed > 0) minSpeed = currentSpeed;

            UpdateProgress?.Invoke(string.Format(Localization.Core.Reading_byte_0_of_1_2,
                                                 romSectors * 512,
                                                 romSize,
                                                 ByteSize.FromMegabytes(currentSpeed).Per(_oneSecond).Humanize()),
                                   (long)romSectors * 512,
                                   romSize);

            sense = _dev.Read10(out readBuffer,
                                out senseBuf,
                                0,
                                false,
                                true,
                                false,
                                false,
                                (uint)(startSector + romSectors),
                                512,
                                0,
                                1,
                                _dev.Timeout,
                                out double cmdDuration);

            totalDuration += cmdDuration;

            if(!sense && !_dev.Error)
            {
                _writeStopwatch.Restart();
                outputBai.WriteBytes(readBuffer, 0, (int)romRemaining, out _);
                imageWriteDuration += _writeStopwatch.Elapsed.TotalSeconds;
                _writeStopwatch.Stop();
                _dumpedBytes += romRemaining;
            }
            else
            {
                _errorLog?.WriteLine(romSectors, _dev.Error, _dev.LastError, senseBuf);

                // TODO: Reset device after X errors
                if(_stopOnError) return; // TODO: Return more cleanly

                AaruLogging.WriteLine(Localization.Core.Skipping_0_bytes_from_errored_byte_1,
                                      _skip      * 512,
                                      romSectors * 512);

                erroredSectors.Add(romSectors);
            }
        }

        _dumpStopwatch.Stop();
        EndProgress?.Invoke();

        UpdateStatus?.Invoke(string.Format(_aborted ? Localization.Core.Dump_aborted_after_0 : Localization.Core.Dump_finished_in_0,
                                           _dumpStopwatch.Elapsed.Humanize(minUnit: TimeUnit.Second)));

        ReportAverageSpeed(Localization.Core.Average_dump_speed_0, _dumpStopwatch.Elapsed);

        ReportAverageSpeed(Localization.Core.Average_write_speed_0, imageWriteDuration.Seconds());

        var metadata = new CommonTypes.Structs.ImageInfo
        {
            Application        = "Aaru",
            ApplicationVersion = Version.GetInformationalVersion()
        };

        if(!outputBai.SetImageInfo(metadata))
        {
            ErrorMessage?.Invoke(Localization.Core.Error_0_setting_metadata +
                                 Environment.NewLine                        +
                                 outputBai.ErrorMessage);
        }

        // TODO: Set dump hardware
        //outputBAI.SetDumpHardware();

        if(_preSidecar != null) outputBai.SetMetadata(_preSidecar);

        UpdateStatus?.Invoke(Localization.Core.Closing_output_file);
        _imageCloseStopwatch.Restart();
        outputBai.Close();
        _imageCloseStopwatch.Stop();

        AaruLogging.WriteLine(Localization.Core.Closed_in_0,
                              _imageCloseStopwatch.Elapsed.Humanize(minUnit: TimeUnit.Second));

        if(_aborted)
        {
            UpdateStatus?.Invoke(Localization.Core.Aborted);

            return;
        }

        ReReadVerifyRetrode(startSector, romSize, erroredSectors);

        double totalChkDuration = 0;

        /* TODO: Create sidecar
        if(_metadata)
            WriteOpticalSidecar(blockSize, blocks, mediaType, null, null, 1, out totalChkDuration, null);
        */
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

        UpdateStatus?.Invoke("");

        Statistics.AddMedia(mediaType, true);
    }

    /// <summary>Re-reads the cartridge in a Retrode and compares it with the image just written</summary>
    /// <param name="startSector">First sector of the cartridge file in the Retrode</param>
    /// <param name="romSize">Bytes in the cartridge</param>
    /// <param name="erroredSectors">Sectors, of 512 bytes from the start of the cartridge, the dump could not read</param>
    void ReReadVerifyRetrode(uint startSector, uint romSize, ExtentsULong erroredSectors)
    {
        if(!_rereadVerify) return;

        UpdateStatus?.Invoke(Localization.Core.Reread_verify_starting);

        IFilter filter = PluginRegister.Singleton.GetFilter(_outputPath);

        // Open it with the same plugin that wrote it, as sector image plugins may claim cartridge files
        IByteAddressableImage image = PluginRegister.Singleton.ByteAddressableImages.Values
                                                    .FirstOrDefault(p => p.Id == _outputPlugin.Id);

        if(filter is null || image is null)
        {
            ErrorMessage?.Invoke(Localization.Core.Reread_verify_image_is_not_a_byte_image);

            return;
        }

        ErrorNumber opened = image.Open(filter);

        if(opened != ErrorNumber.NoError)
        {
            ErrorMessage?.Invoke(string.Format(Localization.Core.Error_0_opening_created_image, opened));

            return;
        }

        ulong sectors = (romSize + 511UL) / 512;

        if(sectors == 0) return;

        RunReReadVerify([(0, sectors - 1)],
                        512,
                        64,
                        (ulong block, uint count, out byte[] buffer) =>
                        {
                            bool sense = _dev.Read10(out buffer,
                                                     out _,
                                                     0,
                                                     false,
                                                     true,
                                                     false,
                                                     false,
                                                     (uint)(startSector + block),
                                                     512,
                                                     0,
                                                     (ushort)count,
                                                     _dev.Timeout,
                                                     out _);

                            if(sense || _dev.Error || buffer is null) return true;

                            // The last sector is only partially used by the cartridge
                            ulong used = Math.Min((ulong)count * 512, romSize - block * 512);

                            if(used < (ulong)buffer.Length) Array.Clear(buffer, (int)used, buffer.Length - (int)used);

                            return false;
                        },
                        (ulong block, uint count, out byte[] buffer, out SectorStatus[] statuses) =>
                        {
                            statuses = null;
                            buffer   = new byte[count * 512];
                            int length = (int)Math.Min((ulong)count * 512, romSize - block * 512);

                            return image.ReadBytesAt((long)(block * 512), buffer, 0, length, out int read, false) !=
                                   ErrorNumber.NoError ||
                                   read < length;
                        },
                        erroredSectors.Contains);
    }
}