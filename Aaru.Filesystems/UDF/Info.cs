// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Info.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Universal Disk Format plugin.
//
// --[ License ] --------------------------------------------------------------
//
//     This library is free software; you can redistribute it and/or modify
//     it under the terms of the GNU Lesser General Public License as
//     published by the Free Software Foundation; either version 2.1 of the
//     License, or (at your option) any later version.
//
//     This library is distributed in the hope that it will be useful, but
//     WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU
//     Lesser General Public License for more details.
//
//     You should have received a copy of the GNU Lesser General Public
//     License along with this library; if not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Helpers;
using Partition = Aaru.CommonTypes.Partition;

namespace Aaru.Filesystems;

/// <inheritdoc />
/// <summary>Implements detection of the Universal Disk Format filesystem</summary>
[SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Kept for completeness of on-disk structures")]
public sealed partial class UDF
{
#region IFilesystem Members

    /// <inheritdoc />
    public bool Identify(IMediaImage imagePlugin, Partition partition)
    {
        // UDF needs at least that
        if(partition.End - partition.Start < 256) return false;

        // UDF needs at least that
        if(imagePlugin.Info.SectorSize < 512) return false;

        if(!LocateVolume(imagePlugin,
                         partition,
                         out bool mrw,
                         out uint ratio,
                         out _,
                         out AnchorVolumeDescriptorPointer anchor))
            return false;

        // Search for Logical Volume Descriptor to confirm it's UDF
        ulong count = 0;

        while(count < 256)
        {
            ErrorNumber errno = ReadMrwAwareSector(imagePlugin,
                                                   mrw,
                                                   ratio,
                                                   anchor.mainVolumeDescriptorSequenceExtent.location + count,
                                                   out byte[] buffer);

            if(errno != ErrorNumber.NoError)
            {
                count++;

                continue;
            }

            var tagId    = (TagIdentifier)BitConverter.ToUInt16(buffer, 0);
            var location = BitConverter.ToUInt32(buffer, 0x0C);

            if(location == anchor.mainVolumeDescriptorSequenceExtent.location + count)
            {
                if(tagId == TagIdentifier.TerminatingDescriptor) break;

                if(tagId == TagIdentifier.LogicalVolumeDescriptor)
                {
                    LogicalVolumeDescriptor lvd =
                        Marshal.ByteArrayToStructureLittleEndian<LogicalVolumeDescriptor>(buffer);

                    return _magic.SequenceEqual(lvd.domainIdentifier.identifier);
                }
            }
            else
                break;

            count++;
        }

        return false;
    }

    /// <inheritdoc />
    public void GetInformation(IMediaImage imagePlugin, Partition partition, Encoding encoding, out string information,
                               out FileSystem metadata)
    {
        information = "";
        ErrorNumber errno;
        metadata = new FileSystem();

        // UDF is always UTF-8
        encoding = Encoding.UTF8;
        byte[] buffer;

        var sbInformation = new StringBuilder();

        sbInformation.AppendLine(Localization.Universal_Disk_Format);

        if(!LocateVolume(imagePlugin,
                         partition,
                         out bool mrw,
                         out uint ratio,
                         out ulong beaBlock,
                         out AnchorVolumeDescriptorPointer anchor))
            return;

        ulong count = 0;

        var pvd    = new PrimaryVolumeDescriptor();
        var lvd    = new LogicalVolumeDescriptor();
        var lvidiu = new LogicalVolumeIntegrityDescriptorImplementationUse();

        while(count < 256)
        {
            errno = ReadMrwAwareSector(imagePlugin,
                                       mrw,
                                       ratio,
                                       anchor.mainVolumeDescriptorSequenceExtent.location + count,
                                       out buffer);

            if(errno != ErrorNumber.NoError)
            {
                count++;

                continue;
            }

            var tagId    = (TagIdentifier)BitConverter.ToUInt16(buffer, 0);
            var location = BitConverter.ToUInt32(buffer, 0x0C);

            if(location == anchor.mainVolumeDescriptorSequenceExtent.location + count)
            {
                if(tagId == TagIdentifier.TerminatingDescriptor) break;

                switch(tagId)
                {
                    case TagIdentifier.LogicalVolumeDescriptor:
                        lvd = Marshal.ByteArrayToStructureLittleEndian<LogicalVolumeDescriptor>(buffer);

                        break;
                    case TagIdentifier.PrimaryVolumeDescriptor:
                        pvd = Marshal.ByteArrayToStructureLittleEndian<PrimaryVolumeDescriptor>(buffer);

                        break;
                }
            }
            else
                break;

            count++;
        }

        errno = ReadMrwAwareSector(imagePlugin, mrw, ratio, lvd.integritySequenceExtent.location, out buffer);

        if(errno != ErrorNumber.NoError) return;

        LogicalVolumeIntegrityDescriptor lvid =
            Marshal.ByteArrayToStructureLittleEndian<LogicalVolumeIntegrityDescriptor>(buffer);

        if(lvid.tag.tagIdentifier == TagIdentifier.LogicalVolumeIntegrityDescriptor &&
           lvid.tag.tagLocation   == lvd.integritySequenceExtent.location)
        {
            lvidiu = Marshal.ByteArrayToStructureLittleEndian<LogicalVolumeIntegrityDescriptorImplementationUse>(buffer,
                (int)(lvid.numberOfPartitions * 8 + 80),
                System.Runtime.InteropServices.Marshal.SizeOf(lvidiu));
        }
        else
            lvid = new LogicalVolumeIntegrityDescriptor();

        sbInformation.AppendFormat(Localization.Volume_is_number_0_of_1,
                                   pvd.volumeSequenceNumber,
                                   pvd.maximumVolumeSequenceNumber)
                     .AppendLine();

        sbInformation.AppendFormat(Localization.Volume_set_identifier_0,
                                   StringHandlers.DecompressUnicode(pvd.volumeSetIdentifier))
                     .AppendLine();

        sbInformation
           .AppendFormat(Localization.Volume_name_0, StringHandlers.DecompressUnicode(lvd.logicalVolumeIdentifier))
           .AppendLine();

        sbInformation.AppendFormat(Localization.Volume_uses_0_bytes_per_block, lvd.logicalBlockSize).AppendLine();

        sbInformation.AppendFormat(Localization.Volume_was_last_written_on_0, EcmaToDateTime(lvid.recordingDateTime))
                     .AppendLine();

        sbInformation.AppendFormat(Localization.Volume_contains_0_partitions, lvid.numberOfPartitions).AppendLine();

        sbInformation
           .AppendFormat(Localization.Volume_contains_0_files_and_1_directories, lvidiu.files, lvidiu.directories)
           .AppendLine();

        sbInformation.AppendFormat(Localization.Volume_conforms_to_0,
                                   encoding.GetString(lvd.domainIdentifier.identifier).TrimEnd('\u0000'))
                     .AppendLine();

        sbInformation.AppendFormat(Localization.Volume_was_last_written_by_0,
                                   encoding.GetString(pvd.implementationIdentifier.identifier).TrimEnd('\u0000'))
                     .AppendLine();

        sbInformation.AppendFormat(Localization.Volume_requires_UDF_version_0_1_to_be_read,
                                   Convert.ToInt32($"{(lvidiu.minimumReadUDF & 0xFF00) >> 8}", 10),
                                   Convert.ToInt32($"{lvidiu.minimumReadUDF & 0xFF}",          10))
                     .AppendLine();

        sbInformation.AppendFormat(Localization.Volume_requires_UDF_version_0_1_to_be_written_to,
                                   Convert.ToInt32($"{(lvidiu.minimumWriteUDF & 0xFF00) >> 8}", 10),
                                   Convert.ToInt32($"{lvidiu.minimumWriteUDF & 0xFF}",          10))
                     .AppendLine();

        sbInformation.AppendFormat(Localization.Volume_cannot_be_written_by_any_UDF_version_higher_than_0_1,
                                   Convert.ToInt32($"{(lvidiu.maximumWriteUDF & 0xFF00) >> 8}", 10),
                                   Convert.ToInt32($"{lvidiu.maximumWriteUDF & 0xFF}",          10))
                     .AppendLine();

        metadata = new FileSystem
        {
            Type                  = FS_TYPE,
            ApplicationIdentifier = encoding.GetString(pvd.implementationIdentifier.identifier).TrimEnd('\u0000'),
            ClusterSize           = lvd.logicalBlockSize,
            ModificationDate      = EcmaToDateTime(lvid.recordingDateTime),
            Files                 = lvidiu.files,
            VolumeName            = StringHandlers.DecompressUnicode(lvd.logicalVolumeIdentifier),
            VolumeSetIdentifier   = StringHandlers.DecompressUnicode(pvd.volumeSetIdentifier),
            VolumeSerial          = StringHandlers.DecompressUnicode(pvd.volumeSetIdentifier),
            SystemIdentifier      = encoding.GetString(pvd.implementationIdentifier.identifier).TrimEnd('\u0000'),
            Bootable              = IsBootable(imagePlugin, mrw, ratio, beaBlock)
        };

        metadata.Clusters = (partition.End - partition.Start + 1) * imagePlugin.Info.SectorSize / metadata.ClusterSize;

        information = sbInformation.ToString();
    }

    /// <summary>
    ///     Checks if the UDF volume is bootable by scanning the Volume Recognition Sequence
    ///     for Boot Descriptors with the "BOOT2" identifier per ECMA-167.
    ///     The BOOT2 descriptor must appear within the extended area (after BEA, before TEA).
    /// </summary>
    /// <param name="imagePlugin">The media image</param>
    /// <param name="mrw">Medium follows the raw (non-compatible mode) MRW layout</param>
    /// <param name="blockRatio">How many media sectors make one logical block</param>
    /// <param name="beaBlock">Logical block holding the Beginning Extended Area descriptor</param>
    /// <returns>True if the volume contains a valid Boot Descriptor</returns>
    static bool IsBootable(IMediaImage imagePlugin, bool mrw, uint blockRatio, ulong beaBlock)
    {
        // Search within the extended area (after BEA) for BOOT2 before TEA
        for(ulong i = 1; i < 16; i++)
        {
            if(ReadMrwAwareSector(imagePlugin, mrw, blockRatio, beaBlock + i, out byte[] buffer) != ErrorNumber.NoError)
                continue;

            if(buffer.Length < 6) continue;

            // Check for Boot Descriptor (type 0, identifier "BOOT2")
            if(buffer[0] == 0 && buffer[1..6].SequenceEqual(_boot2)) return true;

            // Found TEA01 - Terminating Extended Area Descriptor, stop searching
            if(buffer[1..6].SequenceEqual(_tea)) break;
        }

        return false;
    }

    /// <summary>
    ///     Locates the Volume Recognition Sequence and the Anchor Volume Descriptor Pointer, trying the plain layout,
    ///     the raw (non-compatible mode) MRW layout, and logical blocks bigger than the media sector (e.g. Apple writes
    ///     2048-byte blocks on 512-byte sector media).
    /// </summary>
    /// <param name="imagePlugin">The media image</param>
    /// <param name="partition">Partition (e.g. a session of a multisession disc) holding the volume</param>
    /// <param name="mrw">Medium follows the raw (non-compatible mode) MRW layout</param>
    /// <param name="blockRatio">How many media sectors make one logical block</param>
    /// <param name="beaBlock">Logical block holding the Beginning Extended Area descriptor</param>
    /// <param name="anchor">The Anchor Volume Descriptor Pointer</param>
    /// <returns>True if a UDF volume layout was found</returns>
    static bool LocateVolume(IMediaImage imagePlugin, Partition partition, out bool mrw, out uint blockRatio,
                             out ulong   beaBlock,    out AnchorVolumeDescriptorPointer anchor)
    {
        uint sectorSize = imagePlugin.Info.SectorSize;

        // CD images report their raw or Mode 2 sector size, but return 2048 bytes user data sectors
        if(sectorSize is 2336 or 2352 or 2448) sectorSize = 2048;

        uint[] ratios = sectorSize < 2048 ? [1, 2048 / sectorSize] : [1];

        foreach(uint ratio in ratios)
        {
            for(var pass = 0; pass < 2; pass++)
            {
                // On the second pass, look for the VRS as laid out on a raw (non-compatible mode) MRW medium
                bool rawMrw = pass == 1;

                // A raw MRW layout spans the whole medium
                if(rawMrw && (ratio > 1 || partition.Start != 0 || !MrwPossible(imagePlugin))) break;

                // Addresses recorded in the volume are absolute, but the volume starts and ends with the partition
                ulong firstBlock = partition.Start / ratio;

                ulong lastBlock = rawMrw
                                      ? MrwUserSectors(imagePlugin.Info.Sectors) - 1
                                      : (partition.End + 1) / ratio              - 1;

                if(!FindVolumeRecognitionSequence(imagePlugin,
                                                  rawMrw,
                                                  ratio,
                                                  sectorSize * ratio,
                                                  firstBlock,
                                                  out beaBlock))
                    continue;

                if(!FindAnchor(imagePlugin, rawMrw, ratio, firstBlock, lastBlock, out anchor)) continue;

                mrw        = rawMrw;
                blockRatio = ratio;

                return true;
            }
        }

        mrw        = false;
        blockRatio = 1;
        beaBlock   = 0;
        anchor     = default(AnchorVolumeDescriptorPointer);

        return false;
    }

    /// <summary>Finds the Beginning Extended Area descriptor followed by an NSR02 or NSR03 descriptor</summary>
    /// <param name="imagePlugin">The media image</param>
    /// <param name="mrw">Medium follows the raw (non-compatible mode) MRW layout</param>
    /// <param name="blockRatio">How many media sectors make one logical block</param>
    /// <param name="blockSize">Logical block size in bytes</param>
    /// <param name="firstBlock">First logical block of the volume</param>
    /// <param name="beaBlock">Logical block holding the Beginning Extended Area descriptor</param>
    /// <returns>True if the sequence describes an ECMA-167 volume</returns>
    static bool FindVolumeRecognitionSequence(IMediaImage imagePlugin, bool      mrw, uint blockRatio, uint blockSize,
                                              ulong       firstBlock,  out ulong beaBlock)
    {
        // The Volume Recognition Sequence starts at byte offset 0x8000 (block 16 for 2048-byte blocks).
        // The VRS can contain various descriptors (including ISO 9660's CD001), traverse them all until BEA
        ulong vrsStart = firstBlock + 0x8000 / blockSize;
        var   beaFound = false;

        beaBlock = 0;

        for(ulong i = 0; i < 32; i++)
        {
            if(ReadMrwAwareSector(imagePlugin, mrw, blockRatio, vrsStart + i, out byte[] buffer) != ErrorNumber.NoError)
                continue;

            // Check for BEA01 identifier at offset 1
            if(buffer.Length < 6 || !buffer[1..6].SequenceEqual(_bea)) continue;

            beaFound = true;
            beaBlock = vrsStart + i;

            break;
        }

        if(!beaFound) return false;

        // Now search within the extended area (after BEA) for NSR02/NSR03 before TEA
        for(ulong i = 1; i < 16; i++)
        {
            if(ReadMrwAwareSector(imagePlugin, mrw, blockRatio, beaBlock + i, out byte[] buffer) != ErrorNumber.NoError)
                continue;

            if(buffer.Length < 6) continue;

            // Found NSR02 or NSR03 - this media is recorded according to ECMA-167
            if(buffer[1..6].SequenceEqual(_nsr) || buffer[1..6].SequenceEqual(_nsr3)) return true;

            // Found TEA01 - Terminating Extended Area Descriptor, stop searching
            if(buffer[1..6].SequenceEqual(_tea)) break;
        }

        return false;
    }

    /// <summary>Finds the Anchor Volume Descriptor Pointer at logical block S+256, N-256 or N</summary>
    /// <param name="imagePlugin">The media image</param>
    /// <param name="mrw">Medium follows the raw (non-compatible mode) MRW layout</param>
    /// <param name="blockRatio">How many media sectors make one logical block</param>
    /// <param name="firstBlock">First logical block of the volume (S)</param>
    /// <param name="lastBlock">Last logical block of the volume (N)</param>
    /// <param name="anchor">The Anchor Volume Descriptor Pointer</param>
    /// <returns>True if a valid anchor was found</returns>
    static bool FindAnchor(IMediaImage imagePlugin, bool mrw, uint blockRatio, ulong firstBlock, ulong lastBlock,
                           out AnchorVolumeDescriptorPointer anchor)
    {
        anchor = default(AnchorVolumeDescriptorPointer);

        if(lastBlock <= firstBlock + 256) return false;

        foreach(ulong position in new[]
                {
                    firstBlock + 256, lastBlock - 256, lastBlock
                })
        {
            if(ReadMrwAwareSector(imagePlugin, mrw, blockRatio, position, out byte[] buffer) != ErrorNumber.NoError)
                continue;

            anchor = Marshal.ByteArrayToStructureLittleEndian<AnchorVolumeDescriptorPointer>(buffer);

            if(anchor.tag.tagIdentifier == TagIdentifier.AnchorVolumeDescriptorPointer &&
               anchor.tag.tagLocation   == position)
                return true;
        }

        return false;
    }

#endregion
}