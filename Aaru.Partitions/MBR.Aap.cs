// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : MBR.Aap.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Partitioning scheme plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes the Advanced Active Partition (AAP) extension to the MBR, used
//     by PTS-DOS 6.60 and later, DR-DOS 7.07 and NEWLDR.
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

using System.Collections.Generic;
using System.Runtime.InteropServices;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Interfaces;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Partitions;

public sealed partial class MBR
{
    /// <summary>Advanced Active Partition signature, bytes 78h 56h</summary>
    const ushort AAP_MAGIC       = 0x5678;
    /// <summary>First physical drive, the only one that can be mapped to the image</summary>
    const byte   AAP_FIRST_DRIVE = 0x80;
    /// <summary>Last valid physical drive number for an AAP</summary>
    const byte   AAP_LAST_DRIVE  = 0xFE;

    /// <summary>
    ///     Applies the Advanced Active Partition record. If it points to a partition already found, that partition is
    ///     marked as the AAP. Otherwise, if it is on this drive and its size is known, it is added as a new partition.
    /// </summary>
    /// <param name="imagePlugin">Media image</param>
    /// <param name="aap">AAP record, at offset 0x1AE of the MBR</param>
    /// <param name="partitions">Partitions found so far</param>
    /// <param name="sectorOffset">Sector where the MBR is</param>
    /// <param name="sectorSize">Sector size</param>
    /// <param name="counter">Partition sequence counter</param>
    static void ApplyAap(IMediaImage imagePlugin, PartitionEntry aap, List<Partition> partitions, ulong sectorOffset,
                         uint        sectorSize,  ref ulong      counter)
    {
        var startSector   = (byte)(aap.start_sector & 0x3F);
        var startCylinder = (ushort)((aap.start_sector & 0xC0) << 2 | aap.start_cylinder);

        AaruLogging.Debug(MODULE_NAME, "aap.drive {0:X2}",       aap.status);
        AaruLogging.Debug(MODULE_NAME, "aap.start_cylinder {0}", startCylinder);
        AaruLogging.Debug(MODULE_NAME, "aap.start_head {0}",     aap.start_head);
        AaruLogging.Debug(MODULE_NAME, "aap.start_sector {0}",   startSector);
        AaruLogging.Debug(MODULE_NAME, "aap.type {0:X2}",        aap.type);
        AaruLogging.Debug(MODULE_NAME, "aap.end_cylinder {0}",   aap.end_cylinder);
        AaruLogging.Debug(MODULE_NAME, "aap.end_head {0}",       aap.end_head);
        AaruLogging.Debug(MODULE_NAME, "aap.end_sector {0:X2}",  aap.end_sector);
        AaruLogging.Debug(MODULE_NAME, "aap.lba_start {0}",      aap.lba_start);
        AaruLogging.Debug(MODULE_NAME, "aap.lba_sectors {0}",    aap.lba_sectors);

        // 00h is not used, 01h-7Fh and FFh are reserved
        if(aap.status is < AAP_FIRST_DRIVE or > AAP_LAST_DRIVE) return;

        if(aap.status != AAP_FIRST_DRIVE)
        {
            AaruLogging.Debug(MODULE_NAME, "AAP is on another drive, ignoring it.");

            return;
        }

        ulong lbaStart = aap.lba_start;

        if(lbaStart == 0)
        {
            if(startSector == 0) return;

            lbaStart = CHS.ToLBA(startCylinder,
                                 aap.start_head,
                                 startSector,
                                 imagePlugin.Info.Heads,
                                 imagePlugin.Info.SectorsPerTrack);
        }

        if(lbaStart == 0) return;

        ulong start = lbaStart + sectorOffset;

        for(var i = 0; i < partitions.Count; i++)
        {
            Partition part = partitions[i];

            if(part.Start != start) continue;

            part.Description = string.IsNullOrEmpty(part.Description)
                                   ? Localization.Partition_is_AAP
                                   : part.Description + "\n" + Localization.Partition_is_AAP;

            partitions[i] = part;

            return;
        }

        if(aap.lba_sectors == 0 || start + aap.lba_sectors > imagePlugin.Info.Sectors)
        {
            AaruLogging.Debug(MODULE_NAME, "AAP does not match any partition and its size is unknown, ignoring it.");

            return;
        }

        partitions.Add(new Partition
        {
            Start       = start,
            Length      = aap.lba_sectors,
            Offset      = start           * sectorSize,
            Size        = aap.lba_sectors * sectorSize,
            Type        = "AAP",
            Name        = Localization.Advanced_Active_Partition,
            Description = Localization.Partition_is_AAP,
            Sequence    = counter,
            Scheme      = Localization.MBR_Name
        });

        counter++;
    }

#region Nested type: AapMasterBootRecord

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    readonly struct AapMasterBootRecord
    {
        /// <summary>Boot code</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 428)]
        public readonly byte[] boot_code;
        /// <summary>
        ///     <see cref="MBR.AAP_MAGIC" />
        /// </summary>
        public readonly ushort         aap_magic;
        /// <summary>AAP record, with the physical drive where the status byte would be</summary>
        public readonly PartitionEntry aap;
        /// <summary>Partitions</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)]
        public readonly PartitionEntry[] entries;
        /// <summary>
        ///     <see cref="MBR.MBR_MAGIC" />
        /// </summary>
        public readonly ushort magic;
    }

#endregion
}