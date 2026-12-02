// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : CompactDisc.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core.
//
// --[ Description ] ----------------------------------------------------------
//
//     Retrieves information from CompactDisc media.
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
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Core.Media.Detection;
using Aaru.Database.Models;
using Aaru.Decoders.CD;
using Aaru.Devices;
using Device = Aaru.Database.Models.Device;

namespace Aaru.Core.Media.Info;

/// <summary>Core operations for retrieving information about CD based media</summary>
public static class CompactDisc
{
    /// <summary>
    ///     Sectors read before and after index 1 of the first track of the second session of an Atari Jaguar CD when
    ///     looking for its header. The header has been seen up to a sector away from index 1.
    /// </summary>
    const uint JAGUAR_SECTORS_AROUND_INDEX1 = 4;

    /// <summary>Gets the offset bytes from a Compact Disc</summary>
    /// <param name="cdOffset">Offset entry from database</param>
    /// <param name="dbDev">Device entry from database</param>
    /// <param name="debug">Debug</param>
    /// <param name="dev">Opened device</param>
    /// <param name="dskType">Detected disk type</param>
    /// <param name="tracks">Disc track list</param>
    /// <param name="updateStatus">UpdateStatus event</param>
    /// <param name="driveOffset">Drive offset</param>
    /// <param name="combinedOffset">Combined offset</param>
    /// <param name="supportsPlextorReadCdDa">Set to <c>true</c> if drive supports PLEXTOR READ CD-DA vendor command</param>
    /// <returns><c>true</c> if offset could be found, <c>false</c> otherwise</returns>
    [SuppressMessage("ReSharper", "TooWideLocalVariableScope")]
    public static void GetOffset(CdOffset  cdOffset,    Device   dbDev,          bool debug, Aaru.Devices.Device dev,
                                 MediaType dskType,     Track[]  tracks,         UpdateStatusHandler updateStatus,
                                 out int?  driveOffset, out int? combinedOffset, out bool supportsPlextorReadCdDa)
    {
        byte[]     cmdBuf;
        bool       sense;
        int        minute;
        int        second;
        int        frame;
        byte[]     sectorSync;
        byte[]     tmpBuf;
        int        lba;
        int        diff;
        Track      dataTrack   = default;
        Track      audioTrack  = default;
        var        offsetFound = false;
        const uint sectorSize  = 2352;
        driveOffset             = cdOffset?.Offset * 4;
        combinedOffset          = null;
        supportsPlextorReadCdDa = false;

        if(dskType == MediaType.JaguarCD)
        {
            combinedOffset = GetJaguarOffset(dev, tracks, sectorSize, updateStatus);

            return;
        }

        if(dskType != MediaType.VideoNowColor && dskType != MediaType.VideoNow)
        {
            if(tracks.Any(static t => t.Type != TrackType.Audio))
            {
                dataTrack = tracks.FirstOrDefault(static t => t.Type != TrackType.Audio);

                if(dataTrack != null)
                {
                    // Build sync
                    sectorSync = [0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00];

                    tmpBuf = new byte[sectorSync.Length];

                    // Ensure to be out of the pregap, or multi-session discs give funny values
                    var wantedLba = (uint)(dataTrack.StartSector + 151);

                    // Plextor READ CDDA
                    if(dbDev?.ATAPI?.RemovableMedias?.Any(static d => d.SupportsPlextorReadCDDA == true) == true ||
                       dbDev?.SCSI?.RemovableMedias?.Any(static d => d.SupportsPlextorReadCDDA  == true) == true ||
                       dev.Manufacturer.Equals("plextor", StringComparison.InvariantCultureIgnoreCase))
                    {
                        sense = dev.PlextorReadCdDa(out cmdBuf,
                                                    out _,
                                                    wantedLba,
                                                    sectorSize,
                                                    3,
                                                    PlextorSubchannel.None,
                                                    dev.Timeout,
                                                    out _);

                        if(!sense && !dev.Error)
                        {
                            supportsPlextorReadCdDa = true;

                            for(var i = 0; i < cmdBuf.Length - sectorSync.Length; i++)
                            {
                                Array.Copy(cmdBuf, i, tmpBuf, 0, sectorSync.Length);

                                if(!tmpBuf.SequenceEqual(sectorSync)) continue;

                                // De-scramble M and S
                                minute = cmdBuf[i + 12] ^ 0x01;
                                second = cmdBuf[i + 13] ^ 0x80;
                                frame  = cmdBuf[i + 14];

                                // Convert to binary
                                minute = minute / 16 * 10 + (minute & 0x0F);
                                second = second / 16 * 10 + (second & 0x0F);
                                frame  = frame  / 16 * 10 + (frame  & 0x0F);

                                // Calculate the first found LBA
                                lba = minute * 60 * 75 + second * 75 + frame - 150;

                                // Calculate the difference between the found LBA and the requested one
                                diff = (int)wantedLba - lba;

                                combinedOffset = i + 2352 * diff;
                                offsetFound    = true;

                                break;
                            }
                        }
                    }

                    if(!offsetFound &&
                       (debug                                                                                ||
                        dbDev?.ATAPI?.RemovableMedias?.Any(static d => d.CanReadCdScrambled == true) == true ||
                        dbDev?.SCSI?.RemovableMedias?.Any(static d => d.CanReadCdScrambled  == true) == true ||
                        dbDev?.SCSI?.MultiMediaDevice?.TestedMedia?.Any(static d => d.CanReadCdScrambled == true) ==
                        true ||
                        dev.Manufacturer.Equals("hl-dt-st", StringComparison.InvariantCultureIgnoreCase)))
                    {
                        sense = dev.ReadCd(out cmdBuf,
                                           out _,
                                           wantedLba,
                                           sectorSize,
                                           3,
                                           MmcSectorTypes.Cdda,
                                           false,
                                           false,
                                           false,
                                           MmcHeaderCodes.None,
                                           true,
                                           false,
                                           MmcErrorField.None,
                                           MmcSubchannel.None,
                                           dev.Timeout,
                                           out _);

                        if(!sense && !dev.Error)
                        {
                            EvictCdCache(dev, wantedLba + 3);

                            dev.ReadCd(out cmdBuf,
                                       out _,
                                       wantedLba,
                                       sectorSize,
                                       3,
                                       MmcSectorTypes.Cdda,
                                       false,
                                       false,
                                       false,
                                       MmcHeaderCodes.None,
                                       true,
                                       false,
                                       MmcErrorField.None,
                                       MmcSubchannel.None,
                                       dev.Timeout,
                                       out _);

                            for(var i = 0; i < cmdBuf.Length - sectorSync.Length; i++)
                            {
                                Array.Copy(cmdBuf, i, tmpBuf, 0, sectorSync.Length);

                                if(!tmpBuf.SequenceEqual(sectorSync)) continue;

                                // De-scramble M and S
                                minute = cmdBuf[i + 12] ^ 0x01;
                                second = cmdBuf[i + 13] ^ 0x80;
                                frame  = cmdBuf[i + 14];

                                // Convert to binary
                                minute = minute / 16 * 10 + (minute & 0x0F);
                                second = second / 16 * 10 + (second & 0x0F);
                                frame  = frame  / 16 * 10 + (frame  & 0x0F);

                                // Calculate the first found LBA
                                lba = minute * 60 * 75 + second * 75 + frame - 150;

                                // Calculate the difference between the found LBA and the requested one
                                diff = (int)wantedLba - lba;

                                combinedOffset = i + 2352 * diff;
                                offsetFound    = true;

                                break;
                            }
                        }
                    }
                }
            }

            if(offsetFound) return;

            // Try to get another the offset some other way, we need an audio track just after a data track, same session

            for(var i = 1; i < tracks.Length; i++)
            {
                if(tracks[i - 1].Type == TrackType.Audio || tracks[i].Type != TrackType.Audio) continue;

                dataTrack  = tracks[i - 1];
                audioTrack = tracks[i];

                break;
            }

            if(dataTrack is null || audioTrack is null) return;

            // Found them
            sense = dev.ReadCd(out cmdBuf,
                               out _,
                               (uint)audioTrack.StartSector,
                               sectorSize,
                               3,
                               MmcSectorTypes.Cdda,
                               false,
                               false,
                               false,
                               MmcHeaderCodes.None,
                               true,
                               false,
                               MmcErrorField.None,
                               MmcSubchannel.None,
                               dev.Timeout,
                               out _);

            if(sense || dev.Error) return;

            dataTrack.EndSector += 150;

            // Calculate MSF
            minute = (int)dataTrack.EndSector                   / 4500;
            second = ((int)dataTrack.EndSector - minute * 4500) / 75;
            frame  = (int)dataTrack.EndSector - minute * 4500 - second * 75;

            dataTrack.EndSector -= 150;

            // Convert to BCD
            minute = (minute / 10 << 4) + minute % 10;
            second = (second / 10 << 4) + second % 10;
            frame  = (frame  / 10 << 4) + frame  % 10;

            // Scramble M and S
            minute ^= 0x01;
            second ^= 0x80;

            // Build sync
            sectorSync =
            [
                0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00, (byte)minute, (byte)second,
                (byte)frame
            ];

            tmpBuf = new byte[sectorSync.Length];

            for(var i = 0; i < cmdBuf.Length - sectorSync.Length; i++)
            {
                Array.Copy(cmdBuf, i, tmpBuf, 0, sectorSync.Length);

                if(!tmpBuf.SequenceEqual(sectorSync)) continue;

                combinedOffset = i + 2352;
                offsetFound    = true;

                break;
            }

            if(offsetFound || audioTrack.Pregap <= 0) return;

            sense = dev.ReadCd(out byte[] dataBuf,
                               out _,
                               (uint)dataTrack.EndSector,
                               sectorSize,
                               1,
                               MmcSectorTypes.AllTypes,
                               false,
                               false,
                               true,
                               MmcHeaderCodes.AllHeaders,
                               true,
                               true,
                               MmcErrorField.None,
                               MmcSubchannel.None,
                               dev.Timeout,
                               out _);

            if(sense || dev.Error) return;

            for(var i = 0; i < dataBuf.Length; i++) dataBuf[i] ^= Sector.ScrambleTable[i];

            for(var i = 0; i < 2352; i++)
            {
                var dataSide  = new byte[2352 - i];
                var audioSide = new byte[2352 - i];

                Array.Copy(dataBuf, i, dataSide,  0, dataSide.Length);
                Array.Copy(cmdBuf,  0, audioSide, 0, audioSide.Length);

                if(!dataSide.SequenceEqual(audioSide)) continue;

                combinedOffset = audioSide.Length;

                break;
            }
        }
        else
        {
            byte[] videoNowColorFrame = ReadAudioSectors(dev, 0, 9, sectorSize);

            if(videoNowColorFrame is null)
            {
                updateStatus?.Invoke(dskType == MediaType.VideoNowColor
                                         ? Localization.Core.Could_not_find_VideoNow_Color_frame_offset
                                         : Localization.Core.Could_not_find_VideoNow_frame_offset);
            }
            else if(dskType == MediaType.VideoNowColor)
            {
                combinedOffset = MMC.GetVideoNowColorOffset(videoNowColorFrame);

                updateStatus?.Invoke(string.Format(Localization.Core.VideoNow_Color_frame_is_offset_0_bytes,
                                                   combinedOffset));
            }
            else
            {
                combinedOffset = MMC.GetVideoNowOffset(videoNowColorFrame);

                updateStatus?.Invoke(string.Format(Localization.Core.VideoNow_frame_is_offset_0_bytes, combinedOffset));
            }
        }
    }

    /// <summary>
    ///     Evicts the drive cache by reading 1008 sectors, in data mode, starting at the specified sector. Drives that
    ///     return data sectors scrambled when reading them as audio do so only when the sector is not already cached
    ///     from a data mode read.
    /// </summary>
    /// <param name="dev">Device</param>
    /// <param name="startLba">First sector to read, far enough from the sectors that will be read scrambled</param>
    public static void EvictCdCache(Aaru.Devices.Device dev, uint startLba)
    {
        const uint sectorSize = 2352;
        const uint blocks     = 16;

        for(uint i = 0; i < 63; i++)
        {
            // Continue on error, a read crossing into an unreadable area should not stop the eviction
            dev.ReadCd(out _,
                       out _,
                       startLba + blocks * i,
                       sectorSize,
                       blocks,
                       MmcSectorTypes.AllTypes,
                       false,
                       false,
                       false,
                       MmcHeaderCodes.None,
                       true,
                       false,
                       MmcErrorField.None,
                       MmcSubchannel.None,
                       dev.Timeout,
                       out _);
        }
    }

    /// <summary>
    ///     Gets the combined offset of an Atari Jaguar CD by finding the header of the first track of the second session
    ///     around its index 1
    /// </summary>
    /// <param name="dev">Opened device</param>
    /// <param name="tracks">Disc track list</param>
    /// <param name="sectorSize">Sector size in bytes</param>
    /// <param name="updateStatus">UpdateStatus event</param>
    /// <returns>Combined offset in bytes, or <c>null</c> if the header could not be found</returns>
    static int? GetJaguarOffset(Aaru.Devices.Device dev, Track[] tracks, uint sectorSize,
                                UpdateStatusHandler updateStatus)
    {
        Track bootTrack = tracks.Where(static t => t.Session > 1).MinBy(static t => t.Sequence);

        if(bootTrack is null)
        {
            updateStatus?.Invoke(Localization.Core.Could_not_find_Atari_Jaguar_CD_header_offset);

            return null;
        }

        // The dump moves the start of this track back to index 0 to read its pregap, so prefer the real index 1
        ulong index1 = bootTrack.Indexes.TryGetValue(1, out int index1Lba)
                           ? (ulong)index1Lba
                           : bootTrack.StartSector;

        if(index1 < JAGUAR_SECTORS_AROUND_INDEX1)
        {
            updateStatus?.Invoke(Localization.Core.Could_not_find_Atari_Jaguar_CD_header_offset);

            return null;
        }

        byte[] buffer = ReadAudioSectors(dev,
                                         (uint)(index1 - JAGUAR_SECTORS_AROUND_INDEX1),
                                         JAGUAR_SECTORS_AROUND_INDEX1 * 2 + 1,
                                         sectorSize);

        int? offset = MMC.GetJaguarOffset(buffer, (int)(JAGUAR_SECTORS_AROUND_INDEX1 * sectorSize));

        updateStatus?.Invoke(offset is null
                                 ? Localization.Core.Could_not_find_Atari_Jaguar_CD_header_offset
                                 : string.Format(Localization.Core.Atari_Jaguar_CD_header_is_offset_0_bytes, offset));

        return offset;
    }

    /// <summary>Reads consecutive audio sectors, 2352 bytes each, without subchannel</summary>
    /// <param name="dev">Opened device</param>
    /// <param name="startLba">First sector to read</param>
    /// <param name="count">How many sectors to read</param>
    /// <param name="sectorSize">Sector size in bytes</param>
    /// <returns>The sectors, or <c>null</c> if any of them could not be read</returns>
    static byte[] ReadAudioSectors(Aaru.Devices.Device dev, uint startLba, uint count, uint sectorSize)
    {
        byte[] buffer = new byte[count * sectorSize];

        for(uint i = 0; i < count; i++)
        {
            bool sense = dev.ReadCd(out byte[] cmdBuf,
                                    out _,
                                    startLba + i,
                                    sectorSize,
                                    1,
                                    MmcSectorTypes.AllTypes,
                                    false,
                                    false,
                                    true,
                                    MmcHeaderCodes.AllHeaders,
                                    true,
                                    true,
                                    MmcErrorField.None,
                                    MmcSubchannel.None,
                                    dev.Timeout,
                                    out _);

            if(sense || dev.Error)
            {
                sense = dev.ReadCd(out cmdBuf,
                                   out _,
                                   startLba + i,
                                   sectorSize,
                                   1,
                                   MmcSectorTypes.Cdda,
                                   false,
                                   false,
                                   true,
                                   MmcHeaderCodes.None,
                                   true,
                                   true,
                                   MmcErrorField.None,
                                   MmcSubchannel.None,
                                   dev.Timeout,
                                   out _);

                if(sense || dev.Error) return null;
            }

            Array.Copy(cmdBuf, 0, buffer, i * sectorSize, sectorSize);
        }

        return buffer;
    }
}