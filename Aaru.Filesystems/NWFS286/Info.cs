// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Info.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : NetWare 286 file system plugin.
//
// --[ Description ] ----------------------------------------------------------
//
//     The on-disk structures were reverse engineered from VREPAIR and the kernel
//     of NetWare 2.2.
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

using System.Text;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Partition = Aaru.CommonTypes.Partition;

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class NWFS286
{
#region IFilesystem Members

    /// <inheritdoc />
    public bool Identify(IMediaImage imagePlugin, Partition partition)
    {
        return ReadDisk(imagePlugin, partition, Encoding.ASCII, out _) == ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public void GetInformation(IMediaImage imagePlugin, Partition partition, Encoding encoding, out string information,
                               out FileSystem metadata)
    {
        information =   "";
        metadata    =   new FileSystem();
        encoding    ??= Encoding.GetEncoding("IBM437");

        if(ReadDisk(imagePlugin, partition, encoding, out DiskInfo disk) != ErrorNumber.NoError) return;

        StringBuilder sb = new();

        sb.AppendLine(Localization.NWFS286_Name);

        if(!disk.Stamped) sb.AppendLine(Localization.NWFS286_Disk_has_no_drive_stamp);

        if(disk.HotFixStart > 0)
        {
            sb.AppendFormat(Localization.NWFS286_Hot_fix_area_of_0_blocks_starts_at_block_1_2_blocks_redirected,
                            disk.HotFixBlocks,
                            disk.HotFixStart,
                            disk.Redirections.Count)
              .AppendLine();
        }

        foreach(VolumeInfo volume in disk.Volumes)
        {
            sb.AppendFormat(Localization.NWFS286_Volume_0_has_1_blocks_from_block_2,
                            volume.Name,
                            volume.Blocks,
                            volume.Start)
              .AppendLine();
        }

        if(Initialize(imagePlugin, partition, encoding, null) == ErrorNumber.NoError)
        {
            metadata = BuildMetadata();

            sb.AppendFormat(Localization.NWFS286_Volume_0_has_1_free_blocks_and_2_files_and_directories,
                            _volume.Name,
                            metadata.FreeClusters,
                            metadata.Files)
              .AppendLine();

            if(metadata.CreationDate is not null)
                sb.AppendFormat(Localization.Volume_created_on_0, metadata.CreationDate).AppendLine();

            if(_dirStamp is null) sb.AppendLine(Localization.NWFS286_Volume_has_no_DIRSTAMP_SYS);
        }
        else
        {
            VolumeInfo first = disk.Volumes[0];

            metadata = new FileSystem
            {
                Type        = FS_TYPE,
                VolumeName  = first.Name,
                Clusters    = first.Blocks,
                ClusterSize = BLOCK_SIZE
            };
        }

        Clear();

        information = sb.ToString();
    }

#endregion
}