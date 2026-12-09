// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : MBR.DiskManager.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Partitioning scheme plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes the Ontrack Disk Manager and EZ-Drive extensions to the MBR.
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
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Logging;

namespace Aaru.Partitions;

public sealed partial class MBR
{
    /// <summary>Partition type of the Ontrack Disk Manager 6 Dynamic Drive Overlay</summary>
    const byte DM6_DDO_TYPE = 0x54;
    /// <summary>Partition type of the EZ-Drive overlay</summary>
    const byte EZ_DRIVE_TYPE = 0x55;
    /// <summary>Sectors the Dynamic Drive Overlay shifts the whole disk, one track</summary>
    const ulong DDO_OFFSET = 63;
    /// <summary>Entries in the main partition table of a Disk Manager MBR</summary>
    const int DM_PRIMARY_ENTRIES = 4;

    /// <summary>Reads a MBR that an overlay moved to another sector</summary>
    /// <param name="imagePlugin">Media image</param>
    /// <param name="sectorAddress">Sector where the moved MBR should be</param>
    /// <returns>The sector, or <c>null</c> if it cannot be read or is not a MBR</returns>
    static byte[] ReadRelocatedMbr(IMediaImage imagePlugin, ulong sectorAddress)
    {
        if(sectorAddress >= imagePlugin.Info.Sectors) return null;

        ErrorNumber errno = imagePlugin.ReadSector(sectorAddress, false, out byte[] sector, out _);

        if(errno != ErrorNumber.NoError || sector is null || sector.Length < 512) return null;

        var magic = (ushort)(sector[510] | sector[511] << 8);

        AaruLogging.Debug(MODULE_NAME, "Relocated MBR at {0}, magic = {1:X4}", sectorAddress, magic);

        return magic == MBR_MAGIC ? sector : null;
    }

    /// <summary>
    ///     Gets the partitions behind an Ontrack Disk Manager 6 Dynamic Drive Overlay. The overlay shifts the whole disk by
    ///     one track, so the real MBR is at sector 63 and all its addresses are relative to it.
    /// </summary>
    /// <param name="imagePlugin">Media image</param>
    /// <param name="sectorOffset">Sector where the overlay MBR is</param>
    /// <returns>The partitions, or <c>null</c> if there is no valid MBR behind the overlay</returns>
    List<Partition> GetDdoPartitions(IMediaImage imagePlugin, ulong sectorOffset)
    {
        ulong realMbr = sectorOffset + DDO_OFFSET;

        if(ReadRelocatedMbr(imagePlugin, realMbr) is null) return null;

        if(!GetInformation(imagePlugin, out List<Partition> partitions, realMbr, true)) return null;

        AaruLogging.Debug(MODULE_NAME, "Found {0} partitions behind Disk Manager overlay", partitions.Count);

        AppendDescription(partitions, Localization.Partition_is_behind_Disk_Manager_overlay);

        return partitions;
    }

    /// <summary>
    ///     Orders the 16 entries of a Disk Manager MBR. The first four are the normal partition table at 0x1BE, and the
    ///     rest grow backwards from it, so entry 5 is at 0x1AE and entry 16 is at 0xFE.
    /// </summary>
    /// <param name="mbr">Disk Manager MBR</param>
    /// <returns>Entries in Disk Manager order</returns>
    static PartitionEntry[] GetDiskManagerEntries(DiskManagerMasterBootRecord mbr)
    {
        var entries = new PartitionEntry[mbr.entries.Length];
        int extra   = mbr.entries.Length - DM_PRIMARY_ENTRIES;

        for(var i = 0; i < DM_PRIMARY_ENTRIES; i++) entries[i] = mbr.entries[extra + i];

        for(var i = 0; i < extra; i++) entries[DM_PRIMARY_ENTRIES + i] = mbr.entries[extra - 1 - i];

        return entries;
    }

    /// <summary>Adds a line to a partition description</summary>
    /// <param name="description">Current description</param>
    /// <param name="line">Line to add</param>
    /// <returns>The new description</returns>
    static string AddDescriptionLine(string description, string line) =>
        string.IsNullOrEmpty(description) ? line : description + "\n" + line;

    /// <summary>Adds a line to the description of every partition</summary>
    /// <param name="partitions">Partitions</param>
    /// <param name="line">Line to add</param>
    static void AppendDescription(List<Partition> partitions, string line)
    {
        for(var i = 0; i < partitions.Count; i++)
        {
            Partition part = partitions[i];
            part.Description = AddDescriptionLine(part.Description, line);
            partitions[i]    = part;
        }
    }
}