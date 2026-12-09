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
//     Decodes the Ontrack Disk Manager extensions to the MBR.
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

namespace Aaru.Partitions;

public sealed partial class MBR
{
    /// <summary>Entries in the main partition table of a Disk Manager MBR</summary>
    const int DM_PRIMARY_ENTRIES = 4;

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
}