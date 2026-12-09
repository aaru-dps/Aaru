// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : MBR.BootManager.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Partitioning scheme plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes the IBM OS/2 Boot Manager and OS/2 LVM extensions to the MBR.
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
using System.Runtime.InteropServices;
using System.Text;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Logging;
using Marshal = Aaru.Helpers.Marshal;

namespace Aaru.Partitions;

// Layouts from IBM's OS/2 LVM engine (lvm_data.h, extboot.h, BootManager.c and Partition_Manager.c), which reads
// the pre-LVM FDISK structures to migrate them.
public sealed partial class MBR
{
    /// <summary>Partition type of the IBM Boot Manager partition</summary>
    const byte   BOOT_MANAGER_TYPE              = 0x0A;
    /// <summary>Signature in the OEM name of the IBM Boot Manager boot sector</summary>
    const string BOOT_MANAGER_OEM               = "APJ&WN";
    /// <summary>Offset of the OEM name in the IBM Boot Manager boot sector</summary>
    const int    BOOT_MANAGER_OEM_OFFSET        = 3;
    /// <summary>Offset of the IBM Boot Manager version in its boot sector</summary>
    const int    BOOT_MANAGER_VERSION_OFFSET    = 9;
    /// <summary>Sector, relative to the Boot Manager partition, holding the boot path and options</summary>
    const int    BOOT_PATH_SECTOR               = 1;
    /// <summary>Sector, relative to the Boot Manager partition, where the primary partition alias table starts</summary>
    const int    ALIAS_TABLE_SECTOR             = 3;
    /// <summary>Sectors used by the primary partition alias table</summary>
    const int    ALIAS_TABLE_SECTORS            = 3;
    /// <summary>Drives in the primary partition alias table</summary>
    const int    ALIAS_TABLE_DRIVES             = 24;
    /// <summary>Boot Manager timeout value meaning the timer is disabled</summary>
    const ushort BOOT_MANAGER_NO_TIMEOUT        = 0xFFFF;
    /// <summary>Boot Manager timer ticks per second</summary>
    const double BOOT_MANAGER_TICKS_PER_SECOND  = 18.2;
    /// <summary>Index of the default entry in the Boot Manager alias arrays</summary>
    const int    BOOT_MANAGER_DEFAULT_ALIAS     = 0;
    /// <summary>Index of the last booted entry in the Boot Manager alias arrays</summary>
    const int    BOOT_MANAGER_LAST_BOOTED_ALIAS = 5;
    /// <summary>Offset of the Boot Manager alias entry in an EBR</summary>
    const int    EBR_ALIAS_OFFSET               = 0x18A;
    /// <summary>Length of a Boot Manager menu name</summary>
    const int    ALIAS_NAME_LENGTH              = 8;
    /// <summary>Placeholder OS/2 LVM writes in the old alias locations, followed by a space or an asterisk</summary>
    const string LVM_PLACEHOLDER                = "--> LVM";
    /// <summary>First signature of the OS/2 LVM Drive Letter Assignment Table</summary>
    const uint   DLAT_SIGNATURE1                = 0x424D5202;
    /// <summary>Second signature of the OS/2 LVM Drive Letter Assignment Table</summary>
    const uint   DLAT_SIGNATURE2                = 0x44464D50;
    /// <summary>Sectors per track OS/2 assumes when the geometry is unknown</summary>
    const ulong  OS2_SECTORS_PER_TRACK          = 63;
    /// <summary>Size of the sectors holding the OS/2 structures</summary>
    const int    OS2_SECTOR_SIZE                = 512;

    /// <summary>Converts an OS/2 fixed-length name to a string, stopping at the first NUL and trimming spaces</summary>
    /// <param name="buffer">Buffer containing the name</param>
    /// <param name="start">Offset of the name in the buffer</param>
    /// <param name="length">Maximum length of the name</param>
    /// <returns>The name, or <c>null</c> if it is empty or contains non-printable characters</returns>
    internal static string TrimOs2Name(byte[] buffer, int start, int length)
    {
        if(buffer is null || start < 0 || start + length > buffer.Length) return null;

        int end = Array.IndexOf(buffer, (byte)0, start, length);

        if(end < 0) end = start + length;

        for(int i = start; i < end; i++)
            if(buffer[i] < 0x20 || buffer[i] == 0x7F)
                return null;

        string name = Encoding.ASCII.GetString(buffer, start, end - start).TrimEnd(' ');

        return name.Trim().Length == 0 ? null : name;
    }

    /// <summary>Checks if a menu name is the placeholder OS/2 LVM writes in the pre-LVM locations</summary>
    static bool IsLvmPlaceholder(string name) => name?.StartsWith(LVM_PLACEHOLDER, StringComparison.Ordinal) == true;

    /// <summary>Decodes the IBM Boot Manager menu entry of a logical partition from its EBR</summary>
    /// <param name="ebr">EBR sector</param>
    /// <returns>The menu name, or <c>null</c> if there is none</returns>
    internal static string DecodeEbrAlias(byte[] ebr)
    {
        if(ebr is null || ebr.Length < OS2_SECTOR_SIZE) return null;

        if(ebr[EBR_ALIAS_OFFSET] == 0) return null;

        string name = TrimOs2Name(ebr, EBR_ALIAS_OFFSET + 1, ALIAS_NAME_LENGTH);

        return IsLvmPlaceholder(name) ? null : name;
    }

    /// <summary>Checks if the boot code area of an EBR before the Boot Manager alias is empty</summary>
    /// <param name="ebr">EBR sector</param>
    static bool IsEbrBootCodeEmpty(byte[] ebr)
    {
        for(var i = 0; i < EBR_ALIAS_OFFSET; i++)
            if(ebr[i] != 0)
                return false;

        return true;
    }

    /// <summary>Decodes the IBM Boot Manager partition</summary>
    /// <param name="bootSector">First sector of the Boot Manager partition</param>
    /// <param name="pathSector">Boot path and options sector</param>
    /// <param name="aliasTable">Sectors holding the primary partition alias table, may be <c>null</c></param>
    /// <returns>The decoded Boot Manager data, or <c>null</c> if this is not an IBM Boot Manager partition</returns>
    internal static BootManagerData? DecodeBootManager(byte[] bootSector, byte[] pathSector, byte[] aliasTable)
    {
        if(bootSector is null || bootSector.Length < OS2_SECTOR_SIZE) return null;

        if(Encoding.ASCII.GetString(bootSector, BOOT_MANAGER_OEM_OFFSET, BOOT_MANAGER_OEM.Length) != BOOT_MANAGER_OEM)
            return null;

        var data = new BootManagerData
        {
            Version = bootSector[BOOT_MANAGER_VERSION_OFFSET],
            Aliases = []
        };

        if(pathSector is not null && pathSector.Length >= Marshal.SizeOf<BootPathRecord>())
        {
            BootPathRecord path = Marshal.ByteArrayToStructureLittleEndian<BootPathRecord>(pathSector);

            AaruLogging.Debug(MODULE_NAME, "bootPath.migration_flag = {0}", path.migration_flag);
            AaruLogging.Debug(MODULE_NAME, "bootPath.timeout = {0}",        path.timeout);
            AaruLogging.Debug(MODULE_NAME, "bootPath.boot_index = {0}",     path.boot_index);
            AaruLogging.Debug(MODULE_NAME, "bootPath.advanced_mode = {0}",  path.advanced_mode);
            AaruLogging.Debug(MODULE_NAME, "bootPath.reboot_flag = {0}",    path.reboot_flag);

            data.HasOptions      = true;
            data.Timeout         = path.timeout;
            data.AdvancedMode    = path.advanced_mode != 0;
            data.DefaultEntry    = GetBootPathAlias(path, BOOT_MANAGER_DEFAULT_ALIAS);
            data.LastBootedEntry = GetBootPathAlias(path, BOOT_MANAGER_LAST_BOOTED_ALIAS);
        }

        if(aliasTable is null) return data;

        int entrySize = Marshal.SizeOf<AliasTableEntry>();
        var aliases   = new List<BootManagerAlias>();

        for(var i = 0; i < ALIAS_TABLE_DRIVES * 4 && (i + 1) * entrySize <= aliasTable.Length; i++)
        {
            AliasTableEntry entry =
                Marshal.ByteArrayToStructureLittleEndian<AliasTableEntry>(aliasTable, i * entrySize, entrySize);

            if(entry.bootable == 0) continue;

            string name = TrimOs2Name(entry.name, 0, ALIAS_NAME_LENGTH);

            if(name is null || IsLvmPlaceholder(name)) continue;

            AaruLogging.Debug(MODULE_NAME,
                              "bootManager.alias[{0}] = drive 0x{1:X2}, CHS {2}/{3}/{4}, \"{5}\"",
                              i,
                              entry.drive,
                              entry.cylinder,
                              entry.head,
                              entry.sector,
                              name);

            aliases.Add(new BootManagerAlias
            {
                Drive    = entry.drive,
                Head     = entry.head,
                Sector   = entry.sector,
                Cylinder = entry.cylinder,
                Name     = name
            });
        }

        data.Aliases = aliases.ToArray();

        return data;
    }

    /// <summary>Gets one of the named entries of the Boot Manager options, preferring the long name</summary>
    static string GetBootPathAlias(BootPathRecord path, int index)
    {
        BootPathAlias2 alias2 = path.aliases2[index];

        if(alias2.valid_length is > 0 and <= 20)
        {
            string longName = TrimOs2Name(alias2.name, 0, alias2.valid_length);

            if(longName is not null) return longName;
        }

        return TrimOs2Name(path.aliases[index].name, 0, ALIAS_NAME_LENGTH);
    }

    /// <summary>Decodes an OS/2 LVM Drive Letter Assignment Table sector</summary>
    /// <param name="sector">Sector to decode</param>
    /// <returns>The decoded table, or <c>null</c> if the sector is not a DLAT</returns>
    internal static LvmData? DecodeDlat(byte[] sector)
    {
        if(sector is null || sector.Length < Marshal.SizeOf<DlatSector>()) return null;

        DlatSector dlat = Marshal.ByteArrayToStructureLittleEndian<DlatSector>(sector);

        if(dlat.signature1 != DLAT_SIGNATURE1 || dlat.signature2 != DLAT_SIGNATURE2) return null;

        AaruLogging.Debug(MODULE_NAME, "dlat.crc = 0x{0:X8}",              dlat.crc);
        AaruLogging.Debug(MODULE_NAME, "dlat.disk_serial = 0x{0:X8}",      dlat.disk_serial);
        AaruLogging.Debug(MODULE_NAME, "dlat.boot_disk_serial = 0x{0:X8}", dlat.boot_disk_serial);
        AaruLogging.Debug(MODULE_NAME, "dlat.install_flags = 0x{0:X8}",    dlat.install_flags);
        AaruLogging.Debug(MODULE_NAME, "dlat.geometry = {0}/{1}/{2}",      dlat.cylinders, dlat.heads, dlat.sectors);
        AaruLogging.Debug(MODULE_NAME, "dlat.reboot = {0}",                dlat.reboot);

        var data = new LvmData
        {
            DiskName = TrimOs2Name(dlat.disk_name, 0, dlat.disk_name.Length),
            Entries  = new LvmEntry[dlat.entries.Length]
        };

        AaruLogging.Debug(MODULE_NAME, "dlat.disk_name = \"{0}\"", data.DiskName);

        for(var i = 0; i < dlat.entries.Length; i++)
        {
            DlatEntry entry = dlat.entries[i];

            data.Entries[i] = new LvmEntry
            {
                PartitionStart = entry.partition_start,
                PartitionSize  = entry.partition_size,
                OnMenu         = entry.on_boot_manager_menu != 0,
                Installable    = entry.installable          != 0,
                DriveLetter    = entry.drive_letter is >= (byte)'A' and <= (byte)'Z' ? (char)entry.drive_letter : '\0',
                VolumeName     = TrimOs2Name(entry.volume_name,    0, entry.volume_name.Length),
                PartitionName  = TrimOs2Name(entry.partition_name, 0, entry.partition_name.Length)
            };

            AaruLogging.Debug(MODULE_NAME,
                              "dlat.entries[{0}] = start {1}, size {2}, menu {3}, installable {4}, letter 0x{5:X2}, volume \"{6}\", partition \"{7}\"",
                              i,
                              entry.partition_start,
                              entry.partition_size,
                              entry.on_boot_manager_menu,
                              entry.installable,
                              entry.drive_letter,
                              data.Entries[i].VolumeName,
                              data.Entries[i].PartitionName);
        }

        return data;
    }

    /// <summary>Searches the OS/2 LVM Drive Letter Assignment Table of a partition table</summary>
    /// <param name="imagePlugin">Image</param>
    /// <param name="tableSector">Sector containing the MBR or EBR</param>
    /// <param name="firstDataSector">First sector of the first partition described by the table, or 0</param>
    /// <returns>The decoded table, or <c>null</c> if none is found</returns>
    static LvmData? FindDlat(IMediaImage imagePlugin, ulong tableSector, ulong firstDataSector)
    {
        var candidates = new List<ulong>();

        if(imagePlugin.Info.SectorsPerTrack is > 1 and <= 255)
            candidates.Add(tableSector + imagePlugin.Info.SectorsPerTrack - 1);

        if(firstDataSector > tableSector + 1) candidates.Add(firstDataSector - 1);

        candidates.Add(tableSector + OS2_SECTORS_PER_TRACK - 1);

        var tried = new HashSet<ulong>();

        foreach(ulong candidate in candidates)
        {
            if(candidate >= imagePlugin.Info.Sectors || !tried.Add(candidate)) continue;

            ErrorNumber errno = imagePlugin.ReadSector(candidate, false, out byte[] sector, out _);

            if(errno != ErrorNumber.NoError) continue;

            LvmData? dlat = DecodeDlat(sector);

            if(dlat is null) continue;

            AaruLogging.Debug(MODULE_NAME, "Found OS/2 LVM DLAT at sector {0}", candidate);

            return dlat;
        }

        return null;
    }

    /// <summary>Reads and decodes the IBM Boot Manager partition</summary>
    /// <param name="imagePlugin">Image</param>
    /// <param name="start">First sector of the Boot Manager partition</param>
    /// <returns>The decoded Boot Manager data, or <c>null</c> if this is not an IBM Boot Manager partition</returns>
    static BootManagerData? ReadBootManager(IMediaImage imagePlugin, ulong start)
    {
        ErrorNumber errno = imagePlugin.ReadSector(start, false, out byte[] bootSector, out _);

        if(errno != ErrorNumber.NoError) return null;

        errno = imagePlugin.ReadSector(start + BOOT_PATH_SECTOR, false, out byte[] pathSector, out _);

        if(errno != ErrorNumber.NoError) pathSector = null;

        errno = imagePlugin.ReadSectors(start + ALIAS_TABLE_SECTOR,
                                        false,
                                        ALIAS_TABLE_SECTORS,
                                        out byte[] aliasTable,
                                        out _);

        if(errno != ErrorNumber.NoError) aliasTable = null;

        return DecodeBootManager(bootSector, pathSector, aliasTable);
    }

    /// <summary>Finds the OS/2 LVM entry describing the partition starting at the given absolute sector</summary>
    static LvmEntry? FindLvmEntry(LvmData? dlat, ulong start)
    {
        if(dlat is null) return null;

        foreach(LvmEntry entry in dlat.Value.Entries)
            if(entry.PartitionStart == start && entry.PartitionSize != 0)
                return entry;

        return null;
    }

    /// <summary>Adds the IBM Boot Manager and OS/2 LVM information to the partitions found</summary>
    /// <param name="partitions">Partitions</param>
    /// <param name="annotations">OS/2 information found for each partition</param>
    /// <param name="bootManager">Boot Manager data, if any</param>
    static void ApplyOs2Annotations(List<Partition>  partitions, List<Os2Annotation> annotations,
                                    BootManagerData? bootManager)
    {
        foreach(Os2Annotation annotation in annotations)
        {
            if(annotation.Index < 0 || annotation.Index >= partitions.Count) continue;

            string menuName = annotation.EbrAlias;

            // The EBR alias has no signature, trust it only when a Boot Manager exists or the EBR has no boot code
            if(menuName is not null && bootManager is null && !annotation.EbrBootCodeEmpty) menuName = null;

            if(annotation.Primary && bootManager is not null)
            {
                foreach(BootManagerAlias alias in bootManager.Value.Aliases)
                {
                    if(alias.Head     != annotation.Head   ||
                       alias.Sector   != annotation.Sector ||
                       alias.Cylinder != annotation.Cylinder)
                        continue;

                    menuName = alias.Name;

                    break;
                }
            }

            BootManagerData? ownBootManager = annotation.IsBootManager ? bootManager : null;

            if(menuName is null && annotation.Lvm is null && ownBootManager is null) continue;

            Partition part        = partitions[annotation.Index];
            var       description = new List<string>();

            if(!string.IsNullOrEmpty(part.Description)) description.Add(part.Description);

            string newName = annotation.Lvm?.VolumeName ?? annotation.Lvm?.PartitionName ?? menuName;

            if(ownBootManager is not null) newName = Localization.IBM_Boot_Manager;

            if(newName is not null)
            {
                description.Insert(0, part.Name);
                part.Name = newName;
            }

            if(menuName is not null)
                description.Add(string.Format(Localization.IBM_Boot_Manager_menu_entry_0, menuName));

            if(annotation.Lvm is {} lvm)
            {
                if(lvm.VolumeName is not null)
                    description.Add(string.Format(Localization.LVM_volume_0, lvm.VolumeName));

                if(lvm.PartitionName is not null)
                    description.Add(string.Format(Localization.LVM_partition_0, lvm.PartitionName));

                if(lvm.DriveLetter != '\0')
                    description.Add(string.Format(Localization.Drive_letter_0, lvm.DriveLetter));

                if(lvm.OnMenu) description.Add(Localization.On_Boot_Manager_menu);

                if(lvm.Installable) description.Add(Localization.Installable_volume);

                if(annotation.LvmDiskName is not null)
                    description.Add(string.Format(Localization.LVM_disk_name_0, annotation.LvmDiskName));
            }

            if(ownBootManager is {} bm)
            {
                description.Add(string.Format(Localization.Boot_Manager_version_0, bm.Version));

                if(bm.HasOptions)
                {
                    description.Add(bm.Timeout == BOOT_MANAGER_NO_TIMEOUT
                                        ? Localization.Boot_Manager_timer_disabled
                                        : string.Format(Localization.Boot_Manager_timeout_0_seconds,
                                                        Math.Round(bm.Timeout / BOOT_MANAGER_TICKS_PER_SECOND)));

                    description.Add(bm.AdvancedMode
                                        ? Localization.Boot_Manager_advanced_mode
                                        : Localization.Boot_Manager_normal_mode);

                    if(bm.DefaultEntry is not null)
                        description.Add(string.Format(Localization.Boot_Manager_default_entry_0, bm.DefaultEntry));

                    if(bm.LastBootedEntry is not null)
                        description.Add(string.Format(Localization.Boot_Manager_last_booted_0, bm.LastBootedEntry));
                }
            }

            part.Description             = string.Join("\n", description);
            partitions[annotation.Index] = part;
        }
    }

#region Nested type: AliasTableEntry

    /// <summary>Entry of the IBM Boot Manager primary partition alias table</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    readonly struct AliasTableEntry
    {
        /// <summary>BIOS drive number</summary>
        public readonly byte drive;
        /// <summary>Starting head</summary>
        public readonly byte head;
        /// <summary>Starting sector and high bits of the cylinder</summary>
        public readonly byte sector;
        /// <summary>Starting cylinder, low 8 bits</summary>
        public readonly byte cylinder;
        /// <summary>Non-zero if the partition is on the Boot Manager menu</summary>
        public readonly byte bootable;
        /// <summary>Menu name</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
        public readonly byte[] name;
        /// <summary>Reserved</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 3)]
        public readonly byte[] reserved;
    }

#endregion

#region Nested type: BootManagerAlias

    /// <summary>Menu name of a primary partition, as stored by the IBM Boot Manager</summary>
    internal struct BootManagerAlias
    {
        /// <summary>BIOS drive number</summary>
        public byte   Drive;
        /// <summary>Starting head</summary>
        public byte   Head;
        /// <summary>Starting sector and high bits of the cylinder</summary>
        public byte   Sector;
        /// <summary>Starting cylinder, low 8 bits</summary>
        public byte   Cylinder;
        /// <summary>Menu name</summary>
        public string Name;
    }

#endregion

#region Nested type: BootManagerData

    /// <summary>Decoded IBM Boot Manager partition</summary>
    internal struct BootManagerData
    {
        /// <summary>Boot Manager version</summary>
        public byte               Version;
        /// <summary>Set if the options sector was read</summary>
        public bool               HasOptions;
        /// <summary>Menu timeout, in timer ticks</summary>
        public ushort             Timeout;
        /// <summary>Set if the menu is in advanced mode</summary>
        public bool               AdvancedMode;
        /// <summary>Default entry</summary>
        public string             DefaultEntry;
        /// <summary>Last booted entry</summary>
        public string             LastBootedEntry;
        /// <summary>Menu names of primary partitions</summary>
        public BootManagerAlias[] Aliases;
    }

#endregion

#region Nested type: BootPathAlias

    /// <summary>Short named entry in the IBM Boot Manager options</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    readonly struct BootPathAlias
    {
        /// <summary>Reserved</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)]
        public readonly byte[] reserved;
        /// <summary>Name</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
        public readonly byte[] name;
    }

#endregion

#region Nested type: BootPathAlias2

    /// <summary>Long named entry in the IBM Boot Manager options, added by later versions</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    readonly struct BootPathAlias2
    {
        /// <summary>Valid length of the name</summary>
        public readonly byte valid_length;
        /// <summary>Reserved</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 3)]
        public readonly byte[] reserved;
        /// <summary>Name</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 20)]
        public readonly byte[] name;
    }

#endregion

#region Nested type: BootPathRecord

    /// <summary>IBM Boot Manager boot path and options sector</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    readonly struct BootPathRecord
    {
        /// <summary>BIOS drive of the alias table</summary>
        public readonly byte   drive;
        /// <summary>Head of the alias table</summary>
        public readonly byte   head;
        /// <summary>Sector of the alias table</summary>
        public readonly byte   sector;
        /// <summary>Cylinder of the alias table</summary>
        public readonly byte   cylinder;
        /// <summary>Migration flag</summary>
        public readonly ushort migration_flag;
        /// <summary>Menu timeout in timer ticks, 0xFFFF if disabled</summary>
        public readonly ushort timeout;
        /// <summary>Boot index</summary>
        public readonly byte   boot_index;
        /// <summary>Non-zero if the menu is in advanced mode</summary>
        public readonly byte   advanced_mode;
        /// <summary>Drive letter for immediate boot</summary>
        public readonly byte   immediate_boot_drive_letter;
        /// <summary>Reboot flag</summary>
        public readonly byte   reboot_flag;
        /// <summary>Reserved</summary>
        public readonly uint   reserved;
        /// <summary>Named entries: 0 is the default, 4 the immediate boot and 5 the last booted</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)]
        public readonly BootPathAlias[] aliases;
        /// <summary>Long versions of the named entries</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)]
        public readonly BootPathAlias2[] aliases2;
    }

#endregion

#region Nested type: DlatEntry

    /// <summary>Entry of the OS/2 LVM Drive Letter Assignment Table</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    readonly struct DlatEntry
    {
        /// <summary>Volume serial number</summary>
        public readonly uint volume_serial;
        /// <summary>Partition serial number</summary>
        public readonly uint partition_serial;
        /// <summary>Partition size in sectors</summary>
        public readonly uint partition_size;
        /// <summary>Partition start, absolute sector</summary>
        public readonly uint partition_start;
        /// <summary>Non-zero if the volume is on the Boot Manager menu</summary>
        public readonly byte on_boot_manager_menu;
        /// <summary>Non-zero if the volume is the one to install to</summary>
        public readonly byte installable;
        /// <summary>Drive letter</summary>
        public readonly byte drive_letter;
        /// <summary>Reserved</summary>
        public readonly byte reserved;
        /// <summary>Volume name</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 20)]
        public readonly byte[] volume_name;
        /// <summary>Partition name</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 20)]
        public readonly byte[] partition_name;
    }

#endregion

#region Nested type: DlatSector

    /// <summary>OS/2 LVM Drive Letter Assignment Table, in the last sector of the track holding a MBR or EBR</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    readonly struct DlatSector
    {
        /// <summary>
        ///     <see cref="MBR.DLAT_SIGNATURE1" />
        /// </summary>
        public readonly uint signature1;
        /// <summary>
        ///     <see cref="MBR.DLAT_SIGNATURE2" />
        /// </summary>
        public readonly uint signature2;
        /// <summary>CRC of the sector</summary>
        public readonly uint crc;
        /// <summary>Disk serial number</summary>
        public readonly uint disk_serial;
        /// <summary>Serial number of the disk the system booted from</summary>
        public readonly uint boot_disk_serial;
        /// <summary>Installation flags</summary>
        public readonly uint install_flags;
        /// <summary>Cylinders</summary>
        public readonly uint cylinders;
        /// <summary>Heads</summary>
        public readonly uint heads;
        /// <summary>Sectors per track</summary>
        public readonly uint sectors;
        /// <summary>Disk name</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 20)]
        public readonly byte[] disk_name;
        /// <summary>Reboot flag</summary>
        public readonly byte reboot;
        /// <summary>Reserved</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 3)]
        public readonly byte[] reserved;
        /// <summary>Entries, one per partition table entry</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)]
        public readonly DlatEntry[] entries;
    }

#endregion

#region Nested type: LvmData

    /// <summary>Decoded OS/2 LVM Drive Letter Assignment Table</summary>
    internal struct LvmData
    {
        /// <summary>Disk name</summary>
        public string     DiskName;
        /// <summary>Entries</summary>
        public LvmEntry[] Entries;
    }

#endregion

#region Nested type: LvmEntry

    /// <summary>Decoded OS/2 LVM Drive Letter Assignment Table entry</summary>
    internal struct LvmEntry
    {
        /// <summary>Partition start, absolute sector</summary>
        public uint   PartitionStart;
        /// <summary>Partition size in sectors</summary>
        public uint   PartitionSize;
        /// <summary>Set if the volume is on the Boot Manager menu</summary>
        public bool   OnMenu;
        /// <summary>Set if the volume is the one to install to</summary>
        public bool   Installable;
        /// <summary>Drive letter, or NUL if none</summary>
        public char   DriveLetter;
        /// <summary>Volume name</summary>
        public string VolumeName;
        /// <summary>Partition name</summary>
        public string PartitionName;
    }

#endregion

#region Nested type: Os2Annotation

    /// <summary>OS/2 information found for a partition while walking the partition tables</summary>
    struct Os2Annotation
    {
        /// <summary>Index of the partition in the list of partitions</summary>
        public int       Index;
        /// <summary>Set if this is a primary partition</summary>
        public bool      Primary;
        /// <summary>Set if this is the IBM Boot Manager partition</summary>
        public bool      IsBootManager;
        /// <summary>Starting head, as stored in the partition table</summary>
        public byte      Head;
        /// <summary>Starting sector, as stored in the partition table</summary>
        public byte      Sector;
        /// <summary>Starting cylinder, as stored in the partition table</summary>
        public byte      Cylinder;
        /// <summary>Boot Manager menu name found in the EBR</summary>
        public string    EbrAlias;
        /// <summary>Set if the EBR has no boot code before the Boot Manager menu name</summary>
        public bool      EbrBootCodeEmpty;
        /// <summary>OS/2 LVM entry</summary>
        public LvmEntry? Lvm;
        /// <summary>OS/2 LVM disk name</summary>
        public string    LvmDiskName;
    }

#endregion
}