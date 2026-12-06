// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : ReReadVerify.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Re-reads the source after dumping and compares it with the image.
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
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Extents;
using Aaru.CommonTypes.Interfaces;
using Aaru.Decryption.DVD;
using Humanizer;

namespace Aaru.Core.Devices.Dumping;

partial class Dump
{
    /// <summary>Reads sectors from the source device for the re-read verification</summary>
    /// <param name="block">First sector to read</param>
    /// <param name="count">How many sectors to read</param>
    /// <param name="buffer">Data as it must be compared with the image</param>
    /// <returns><c>true</c> if the device could not read the sectors</returns>
    internal delegate bool ReReadSectorsHandler(ulong block, uint count, out byte[] buffer);

    /// <summary>Reads sectors from the image for the re-read verification</summary>
    /// <param name="block">First sector to read</param>
    /// <param name="count">How many sectors to read</param>
    /// <param name="buffer">Data as stored in the image</param>
    /// <param name="statuses">Status of each sector, <c>null</c> if the image does not store them</param>
    /// <returns><c>true</c> if the image could not give the sectors</returns>
    internal delegate bool ReReadImageHandler(ulong block, uint count, out byte[] buffer, out SectorStatus[] statuses);

    /// <summary>Sectors found during the re-read verification</summary>
    internal sealed class ReReadVerifyResult
    {
        /// <summary>Sectors whose re-read data is different from the image</summary>
        internal readonly ExtentsULong Mismatched   = new();
        /// <summary>Sectors that could not be read again from the device</summary>
        internal readonly ExtentsULong Unreadable   = new();
        /// <summary>Sectors that cannot be verified because they were not dumped correctly</summary>
        internal readonly ExtentsULong Unverifiable = new();
    }

    /// <summary>Formats a list of sector extents as compact ranges, as in <c>1-15, 20-30, 34</c></summary>
    /// <param name="extents">Sector extents</param>
    /// <param name="none">Text to give when there are no sectors</param>
    /// <returns>Formatted ranges, or <paramref name="none" /> if there are no sectors</returns>
    internal static string FormatSectorRanges(ExtentsULong extents, string none)
    {
        if(extents is null || extents.Count == 0) return none;

        return string.Join(", ",
                           extents.ToArray()
                                  .Select(static e => e.Item1 == e.Item2
                                                          ? e.Item1.ToString(CultureInfo.InvariantCulture)
                                                          : string.Format(CultureInfo.InvariantCulture,
                                                                          "{0}-{1}",
                                                                          e.Item1,
                                                                          e.Item2)));
    }

    /// <summary>Counts the sectors in a list of sector extents</summary>
    /// <param name="extents">Sector extents</param>
    /// <returns>How many sectors there are</returns>
    internal static ulong CountSectors(ExtentsULong extents) =>
        extents?.ToArray().Aggregate(0UL, static (sum, e) => sum + (e.Item2 - e.Item1 + 1)) ?? 0;

    /// <summary>Tells if a sector stored with the given status holds data that can be compared with the device</summary>
    /// <param name="status">Sector status</param>
    /// <returns><c>true</c> if the sector can be verified</returns>
    static bool IsReReadVerifiable(SectorStatus status) =>
        status is not (SectorStatus.NotDumped or SectorStatus.Errored or SectorStatus.Unrecorded);

    /// <summary>Tells the user that re-read verification is not supported for the media, if it was requested</summary>
    void ReReadVerifyNotSupported()
    {
        if(_rereadVerify) UpdateStatus?.Invoke(Localization.Core.Reread_verify_not_supported_for_this_media);
    }

    /// <summary>Opens the image just written to re-read verify it</summary>
    /// <returns>The opened image, <c>null</c> if it could not be opened</returns>
    IBaseImage OpenImageForReReadVerify()
    {
        IFilter filter = PluginRegister.Singleton.GetFilter(_outputPath);

        if(filter is null || ImageFormat.Detect(filter) is not {} image)
        {
            ErrorMessage?.Invoke(Localization.Core.Could_not_detect_image_format);

            return null;
        }

        ErrorNumber opened = image.Open(filter);

        if(opened == ErrorNumber.NoError) return image;

        ErrorMessage?.Invoke(string.Format(Localization.Core.Error_0_opening_created_image, opened));

        return null;
    }

    /// <summary>Re-reads the sectors of a block device and compares them with the image just written</summary>
    /// <param name="blocks">Sectors in the device</param>
    /// <param name="blockSize">Bytes per sector</param>
    /// <param name="blocksToRead">Sectors to read at once</param>
    /// <param name="readDevice">Reads sectors from the device</param>
    /// <param name="transform">Changes the device data the same way the dump did before writing it, if needed</param>
    void ReReadVerifyBlocks(ulong blocks, uint blockSize, uint blocksToRead, ReReadSectorsHandler readDevice,
                            Func<IMediaImage, ulong, uint, byte[], byte[]> transform = null)
    {
        if(!_rereadVerify) return;

        UpdateStatus?.Invoke(Localization.Core.Reread_verify_starting);

        if(OpenImageForReReadVerify() is not IMediaImage image)
        {
            ErrorMessage?.Invoke(Localization.Core.Reread_verify_image_is_not_a_block_image);

            return;
        }

        ReReadSectorsHandler read = readDevice;

        if(transform != null)
        {
            read = (ulong block, uint count, out byte[] buffer) =>
            {
                if(readDevice(block, count, out buffer)) return true;

                buffer = transform(image, block, count, buffer);

                return false;
            };
        }

        if(blocks == 0) return;

        RunReReadVerify([(0, blocks - 1)],
                        blockSize,
                        blocksToRead,
                        read,
                        (ulong block, uint count, out byte[] buffer, out SectorStatus[] statuses) =>
                            image.ReadSectors(block, false, count, out buffer, out statuses) != ErrorNumber.NoError);
    }

    /// <summary>Re-reads a SCSI block device and compares it with the image just written</summary>
    /// <param name="scsiReader">Reader used for the dump</param>
    /// <param name="blocks">Sectors in the device</param>
    /// <param name="blockSize">Bytes per sector</param>
    /// <param name="blocksToRead">Sectors to read at once</param>
    /// <param name="dumpRaw">The dump read raw sectors</param>
    /// <param name="ngcwMode">The dump was of a GameCube or Wii disc</param>
    /// <param name="mediaTags">Media tags read during the dump</param>
    void ReReadVerifySbc(Reader scsiReader, ulong blocks, uint blockSize, uint blocksToRead, bool dumpRaw,
                         bool   ngcwMode,   Dictionary<MediaTagType, byte[]> mediaTags)
    {
        if(!_rereadVerify) return;

        // Raw reads are descrambled, decrypted and split by the dump, so the device data cannot be compared as is
        if(dumpRaw                        ||
           ngcwMode                       ||
           scsiReader.HldtstReadRaw       ||
           scsiReader.ReadBuffer3CReadRaw ||
           scsiReader.OmniDriveReadRaw)
        {
            ReReadVerifyNotSupported();

            return;
        }

        Func<IMediaImage, ulong, uint, byte[], byte[]> transform = null;

        // The dump stored CSS sectors decrypted, decrypt the re-read data with the keys stored in the image
        if(Settings.Settings.Current.EnableDecryption                                             &&
           _titleKeys                                                                             &&
           !_storeEncrypted                                                                       &&
           mediaTags?.TryGetValue(MediaTagType.DVD_DiscKey_Decrypted, out byte[] discKey) == true &&
           discKey                                                                        != null)
        {
            transform = (image, block, count, buffer) =>
            {
                if(image.ReadSectorsTag(block, false, count, SectorTagType.DvdSectorCmi, out byte[] cmi) !=
                   ErrorNumber.NoError ||
                   image.ReadSectorsTag(block, false, count, SectorTagType.DvdTitleKeyDecrypted, out byte[] key) !=
                   ErrorNumber.NoError)
                    return buffer;

                return CSS.DecryptSector(buffer, key, cmi, count, blockSize);
            };
        }

        ReReadVerifyBlocks(blocks,
                           blockSize,
                           blocksToRead,
                           (ulong block, uint count, out byte[] buffer) =>
                               scsiReader.ReadBlocks(out buffer, block, count, out _, out _, out _) || _dev.Error,
                           transform);
    }

    /// <summary>Reads sectors from a SecureDigital or MultiMediaCard device</summary>
    /// <param name="buffer">Data read</param>
    /// <param name="block">First sector to read</param>
    /// <param name="count">How many sectors to read</param>
    /// <param name="blockSize">Bytes per sector</param>
    /// <param name="byteAddressed">The card is addressed by bytes</param>
    /// <param name="supportsCmd23">The card supports setting the block count</param>
    /// <param name="timeout">Timeout in seconds</param>
    /// <returns><c>true</c> if the sectors could not be read</returns>
    bool ReadSecureDigitalBlocks(out byte[] buffer,        ulong block, uint count, uint blockSize, bool byteAddressed,
                                 bool       supportsCmd23, uint  timeout)
    {
        if(count == 1)
            return _dev.ReadSingleBlock(out buffer, out _, (uint)block, blockSize, byteAddressed, timeout, out _);

        if(supportsCmd23)
        {
            return _dev.ReadWithBlockCount(out buffer,
                                           out _,
                                           (uint)block,
                                           blockSize,
                                           (ushort)count,
                                           byteAddressed,
                                           timeout,
                                           out _);
        }

        if(_useBufferedReads)
            return _dev.BufferedOsRead(out buffer, (long)(block * blockSize), blockSize * count, out _);

        return _dev.ReadMultipleUsingSingle(out buffer,
                                            out _,
                                            (uint)block,
                                            blockSize,
                                            (ushort)count,
                                            byteAddressed,
                                            timeout,
                                            out _);
    }

    /// <summary>Re-reads sectors from the device and compares them with the image</summary>
    /// <param name="ranges">Ranges of sectors to verify, both ends included</param>
    /// <param name="sectorSize">Bytes per sector to compare</param>
    /// <param name="sectorsToRead">Sectors to read at once</param>
    /// <param name="readDevice">Reads sectors from the device, never across ranges</param>
    /// <param name="readImage">Reads sectors from the image</param>
    /// <param name="skip">Tells which sectors cannot be verified because the dump could not read them, if any</param>
    void RunReReadVerify(IReadOnlyList<(ulong Start, ulong End)> ranges, uint sectorSize, uint sectorsToRead,
                         ReReadSectorsHandler readDevice, ReReadImageHandler readImage, Func<ulong, bool> skip = null)
    {
        ReReadVerifyResult result    = new();
        Stopwatch          stopwatch = Stopwatch.StartNew();
        ulong              total     = ranges.Aggregate(0UL, static (sum, r) => sum + (r.End - r.Start + 1));
        ulong              last      = ranges.Count > 0 ? ranges.Max(static r => r.End) + 1 : 0;
        ulong              done      = 0;

        if(sectorsToRead == 0) sectorsToRead = 1;

        InitProgress?.Invoke();

        foreach((ulong start, ulong end) in ranges)
        {
            for(ulong i = start; i <= end; i += sectorsToRead)
            {
                if(_aborted)
                {
                    EndProgress?.Invoke();
                    UpdateStatus?.Invoke(Localization.Core.Aborted);

                    return;
                }

                uint count = (uint)Math.Min(sectorsToRead, end - i + 1);

                UpdateProgress?.Invoke(string.Format(Localization.Core.Reread_verifying_sector_0_of_1, i, last),
                                       (long)done,
                                       (long)total);

                ReReadVerifyChunk(i, count, sectorSize, readDevice, readImage, skip, result);
                done += count;
            }
        }

        EndProgress?.Invoke();
        stopwatch.Stop();

        ReportReReadVerify(result, stopwatch.Elapsed);
    }

    /// <summary>Verifies a group of sectors, going sector by sector when the group does not match</summary>
    /// <param name="start">First sector</param>
    /// <param name="count">How many sectors</param>
    /// <param name="sectorSize">Bytes per sector to compare</param>
    /// <param name="readDevice">Reads sectors from the device</param>
    /// <param name="readImage">Reads sectors from the image</param>
    /// <param name="skip">Tells which sectors cannot be verified because the dump could not read them, if any</param>
    /// <param name="result">Where to add the sectors found</param>
    internal static void ReReadVerifyChunk(ulong start, uint count, uint sectorSize, ReReadSectorsHandler readDevice,
                                           ReReadImageHandler readImage, Func<ulong, bool> skip,
                                           ReReadVerifyResult result)
    {
        bool imageError = readImage(start, count, out byte[] imageBuffer, out SectorStatus[] statuses);

        if(imageError || imageBuffer is null || imageBuffer.Length < count * sectorSize)
        {
            // Some formats fail a whole group when a single sector is missing, go one by one
            if(count > 1)
            {
                for(uint s = 0; s < count; s++)
                    ReReadVerifyChunk(start + s, 1, sectorSize, readDevice, readImage, skip, result);

                return;
            }

            result.Unverifiable.Add(start);

            return;
        }

        bool deviceError = readDevice(start, count, out byte[] deviceBuffer);

        if(deviceError || deviceBuffer is null || deviceBuffer.Length < count * sectorSize) deviceError = true;

        bool skipsAny = false;

        for(uint s = 0; skip is not null && s < count && !skipsAny; s++) skipsAny = skip(start + s);

        // Fast path, everything verifiable and equal
        if(!deviceError                                           &&
           (statuses is null || statuses.All(IsReReadVerifiable)) &&
           !skipsAny                                              &&
           imageBuffer.AsSpan(0, (int)(count * sectorSize))
                      .SequenceEqual(deviceBuffer.AsSpan(0, (int)(count * sectorSize))))
            return;

        for(uint s = 0; s < count; s++)
        {
            ulong sector = start + s;

            if(skip?.Invoke(sector) == true ||
               statuses is not null && s < statuses.Length && !IsReReadVerifiable(statuses[s]))
            {
                result.Unverifiable.Add(sector);

                continue;
            }

            ReadOnlySpan<byte> deviceSector;

            if(!deviceError)
                deviceSector = deviceBuffer.AsSpan((int)(s * sectorSize), (int)sectorSize);
            else if(count == 1)
            {
                result.Unreadable.Add(sector);

                continue;
            }
            else
            {
                // The group could not be read, find which sectors cannot be read
                if(readDevice(sector, 1, out byte[] single) || single is null || single.Length < sectorSize)
                {
                    result.Unreadable.Add(sector);

                    continue;
                }

                deviceSector = single.AsSpan(0, (int)sectorSize);
            }

            if(!imageBuffer.AsSpan((int)(s * sectorSize), (int)sectorSize).SequenceEqual(deviceSector))
                result.Mismatched.Add(sector);
        }
    }

    /// <summary>Tells the user the result of the re-read verification</summary>
    /// <param name="result">Sectors found</param>
    /// <param name="elapsed">Time spent</param>
    void ReportReReadVerify(ReReadVerifyResult result, TimeSpan elapsed)
    {
        string none = Localization.Core.Reread_verify_none;

        string[] lines =
        [
            string.Format(Localization.Core.Reread_verify_finished_in_0,
                          elapsed.Humanize(minUnit: TimeUnit.Second)),
            string.Format(Localization.Core.Reread_verify_mismatched_sectors_0_1,
                          CountSectors(result.Mismatched),
                          FormatSectorRanges(result.Mismatched, none))
        ];

        if(result.Unreadable.Count > 0)
        {
            lines =
            [
                .. lines,
                string.Format(Localization.Core.Reread_verify_unreadable_sectors_0_1,
                              CountSectors(result.Unreadable),
                              FormatSectorRanges(result.Unreadable, none))
            ];
        }

        if(result.Unverifiable.Count > 0)
        {
            lines =
            [
                .. lines,
                string.Format(Localization.Core.Reread_verify_unverifiable_sectors_0_1,
                              CountSectors(result.Unverifiable),
                              FormatSectorRanges(result.Unverifiable, none))
            ];
        }

        foreach(string line in lines) UpdateStatus?.Invoke(line);
    }
}