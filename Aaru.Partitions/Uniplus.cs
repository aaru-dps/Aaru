// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Uniplus.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Partitioning scheme plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Manages the partitions UniSoft UniPlus+ UNIX hardcodes in its Apple Lisa
//     disk drivers.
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
using System.Collections.Generic;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Helpers;
using Aaru.Logging;
using Partition = Aaru.CommonTypes.Partition;

namespace Aaru.Partitions;

/// <inheritdoc />
/// <summary>
///     Implements the partitions UniSoft UniPlus+ UNIX for the Apple Lisa hardcodes in its disk drivers. There is no
///     partition table on disk: each driver (ProFile/Widget, Corvus, Priam DataTower) has its own fixed map, so the
///     scheme is recognized by a System V superblock at the start of the root partitions of one of those maps.
/// </summary>
public sealed class Uniplus : IPartition
{
    const string MODULE_NAME = "UniPlus partitions plugin";

    /// <summary>System V superblock magic, <c>FsMAGIC</c> in <c>sys/filsys.h</c></summary>
    const uint FS_MAGIC = 0xFD187E20;
    /// <summary>Offset of <c>s_magic</c> in the superblock</summary>
    const int MAGIC_OFFSET = 0x1F8;

    /// <summary>Blocks before the first partition, kept for the boot program (<c>MAXBOOT</c>)</summary>
    const uint MAXBOOT = 100;

    /// <summary>Swap sizes from <c>sys/swapsz.h</c></summary>
    const uint PRNSWAP = 2400;
    const uint CVNSWAP = 3959;
    const uint PMNSWAP = 4000;

    /// <summary>Corvus whole disk partition size, larger than any disk so the driver never limits it</summary>
    const uint CV_WHOLE_SIZE = 1000000;

    /// <summary>Largest ProFile UniPlus knows of: the 10 MB one, in 512-byte blocks</summary>
    const uint PROFILE_10_MB_BLOCKS = 19456;

    /// <summary>Start of the root partition of each driver, where its signature is looked for</summary>
    const uint PR_ROOT_START = PRNSWAP + MAXBOOT + 1;
    const uint CV_ROOT_START = CVNSWAP + MAXBOOT + 1;
    const uint PM_ROOT_START = PMNSWAP + MAXBOOT + 1;

    /// <summary>
    ///     Starts of the ProFile filesystem partitions: <c>a</c> and <c>c</c> (root on a 10 or 5 MB disk), <c>d</c>
    ///     (second filesystem on a 10 MB disk) and <c>e</c> (second half of a 20 MB disk)
    /// </summary>
    static readonly uint[] _proFileSignatureStarts = [PR_ROOT_START, 9728, 19456];

#region IPartition Members

    /// <inheritdoc />
    public string Name => Localization.Uniplus_Name;

    /// <inheritdoc />
    public Guid Id => new("5B7FF904-D036-4958-B528-F4B35E0490C4");

    /// <inheritdoc />
    public string Author => Authors.NATALIA_PORTILLO;

    /// <inheritdoc />
    public bool GetInformation(IMediaImage imagePlugin, out List<Partition> partitions, ulong sectorOffset)
    {
        partitions = [];

        if(imagePlugin.Info.SectorSize != 512 || sectorOffset >= imagePlugin.Info.Sectors) return false;

        ulong diskBlocks = imagePlugin.Info.Sectors - sectorOffset;

        Device device;

        if(Array.Exists(_proFileSignatureStarts, start => HasSuperblock(imagePlugin, sectorOffset, start)))
            device = Device.ProFile;
        else if(HasSuperblock(imagePlugin, sectorOffset, CV_ROOT_START))
            device = Device.Corvus;
        else if(HasSuperblock(imagePlugin, sectorOffset, PM_ROOT_START))
            device = Device.Priam;
        // Only the whole disk partition, that starts at the same block in every map, holds a filesystem. ProFiles are no
        // bigger than 10 MB, the Priam map is computed from the disk size and Corvus or Priam give the same whole disk
        // and swap partitions.
        else if(HasSuperblock(imagePlugin, sectorOffset, MAXBOOT + 1))
            device = diskBlocks <= PROFILE_10_MB_BLOCKS ? Device.ProFile : Device.Priam;
        else
            return false;

        AaruLogging.Debug(MODULE_NAME, "device = {0}", device);

        List<(char letter, ulong start, ulong length, bool swap, string description)> map = device switch
        {
            Device.ProFile => ProFileMap(),
            Device.Corvus  => CorvusMap(diskBlocks),
            _              => PriamMap(diskBlocks)
        };

        ulong sequence = 0;

        foreach((char letter, ulong start, ulong length, bool swap, string description) in map)
        {
            AaruLogging.Debug(MODULE_NAME, "{0}: start = {1}, length = {2}", letter, start, length);

            // Partitions of bigger disks than this one are in the map too
            if(length == 0 || start + length > diskBlocks) continue;

            partitions.Add(new Partition
            {
                Start       = sectorOffset + start,
                Length      = length,
                Offset      = (sectorOffset + start) * 512,
                Size        = length                 * 512,
                Sequence    = sequence++,
                Name        = letter.ToString(),
                Type        = swap ? Localization.Swap_partition : "UniPlus",
                Description = description,
                Scheme      = Name
            });
        }

        return partitions.Count > 0;
    }

#endregion

    /// <summary>The <c>prlmap</c> of <c>pro.c</c>, for ProFile and Widget disks</summary>
    static List<(char letter, ulong start, ulong length, bool swap, string description)> ProFileMap() =>
    [
        ('a', PR_ROOT_START, 16955, false, Localization.Uniplus_root_filesystem_10MB),
        ('b', MAXBOOT + 1, PRNSWAP, true, Localization.Uniplus_swap),
        ('c', PR_ROOT_START, 7227, false, Localization.Uniplus_root_filesystem_5MB),
        ('d', 9728, 9728, false, Localization.Uniplus_second_filesystem_10MB),
        ('e', 19456, 19456, false, Localization.Uniplus_second_half_20MB),
        ('f', 0, 7168, false, Localization.Uniplus_old_root_filesystem),
        ('g', 7168, 2496, true, Localization.Uniplus_old_swap),
        ('h', MAXBOOT + 1, 19355, false, Localization.Uniplus_whole_disk)
    ];

    /// <summary>The <c>cv_sizes</c> of <c>cv.c</c>, for Corvus disks</summary>
    static List<(char letter, ulong start, ulong length, bool swap, string description)> CorvusMap(ulong diskBlocks)
    {
        // The whole disk partition is bigger than any disk, the drive stops where the disk ends
        ulong wholeLength = Math.Min(CV_WHOLE_SIZE, diskBlocks - (MAXBOOT + 1));

        return
        [
            ('a', CV_ROOT_START, 32420, false, Localization.Uniplus_root_filesystem),
            ('b', MAXBOOT + 1, CVNSWAP, true, Localization.Uniplus_swap),
            ('h', MAXBOOT + 1, wholeLength, false, Localization.Uniplus_whole_disk)
        ];
    }

    /// <summary>The <c>pm_sizes</c> that <c>pmdinit</c> in <c>priam.c</c> computes from the size of a Priam disk</summary>
    static List<(char letter, ulong start, ulong length, bool swap, string description)> PriamMap(ulong diskBlocks)
    {
        if(diskBlocks < PM_ROOT_START) return [];

        return
        [
            ('a', PM_ROOT_START, diskBlocks - PM_ROOT_START, false, Localization.Uniplus_root_filesystem),
            ('b', MAXBOOT + 1, PMNSWAP, true, Localization.Uniplus_swap),
            ('h', MAXBOOT + 1, diskBlocks - (MAXBOOT + 1), false, Localization.Uniplus_whole_disk)
        ];
    }

    /// <summary>Checks for a System V superblock in the second block of a partition starting at <paramref name="start" /></summary>
    static bool HasSuperblock(IMediaImage imagePlugin, ulong sectorOffset, ulong start)
    {
        ulong sector = sectorOffset + start + 1;

        if(sector >= imagePlugin.Info.Sectors) return false;

        if(imagePlugin.ReadSector(sector, false, out byte[] sb, out _) != ErrorNumber.NoError || sb.Length < 512)
            return false;

        uint magic = BigEndianBitConverter.ToUInt32(sb, MAGIC_OFFSET);

        AaruLogging.Debug(MODULE_NAME, "s_magic at sector {0} = 0x{1:X8}", sector, magic);

        return magic is FS_MAGIC or 0x207E18FD;
    }

    enum Device
    {
        ProFile,
        Corvus,
        Priam
    }
}