// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Info.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : NetWare 386 file system plugin.
//
// --[ Description ] ----------------------------------------------------------
//
//     The on-disk structures follow the NetWare file system reference written
//     by Jeff V. Merkey (Copyright © 1997-2022 Jeff V. Merkey, LGPL 2.1+).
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
using System.Linq;
using System.Text;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Partition = Aaru.CommonTypes.Partition;

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class NWFS386
{
#region IFilesystem Members

    /// <inheritdoc />
    public bool Identify(IMediaImage imagePlugin, Partition partition)
    {
        return ReadVolumeTable(imagePlugin, partition, out _, out _) == ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public void GetInformation(IMediaImage imagePlugin, Partition partition, Encoding encoding, out string information,
                               out FileSystem metadata)
    {
        information =   "";
        metadata    =   new FileSystem();
        encoding    ??= Encoding.GetEncoding("IBM437");

        if(ReadVolumeTable(imagePlugin, partition, out HotFixSector hotFix, out List<VolumeTableEntry> entries) !=
           ErrorNumber.NoError)
            return;

        StringBuilder sb = new();

        sb.AppendLine(Localization.NWFS386_Name);

        if(HasPartitionSignature(imagePlugin, partition))
            sb.AppendLine(Localization.NWFS386_Partition_was_created_by_NetWare_4_or_later);

        sb.AppendFormat(Localization.NWFS386_Partition_ID_0, hotFix.PartitionId).AppendLine();

        sb.AppendFormat(Localization.NWFS386_Hotfix_area_has_0_sectors_data_area_has_1,
                        hotFix.HotFixSize,
                        hotFix.TotalSectors)
          .AppendLine();

        List<VolumeInfo> volumes = GetVolumes(entries, encoding);

        foreach(VolumeInfo volume in volumes)
        {
            sb.AppendFormat(Localization.NWFS386_Volume_0_has_1_clusters_of_2_bytes,
                            volume.Name,
                            volume.Entry.VolumeClusters,
                            volume.ClusterSize)
              .AppendLine();

            int here = volume.Segments.Count(s => s.HasValue);

            sb.AppendFormat(Localization.NWFS386_Volume_has_0_segments_1_in_this_partition,
                            volume.Segments.Length,
                            here)
              .AppendLine();
        }

        if(Initialize(imagePlugin, partition, encoding, null) == ErrorNumber.NoError)
        {
            sb.AppendFormat(Localization.NWFS386_Mounted_volume_0, _volume.Name).AppendLine();

            if(ToDateTime(_root.CreateDateAndTime) is {} created)
                sb.AppendFormat(Localization.Volume_created_on_0, created).AppendLine();

            if(ToDateTime(_root.LastModifiedDateAndTime) is {} modified)
                sb.AppendFormat(Localization.Volume_last_modified_on_0, modified).AppendLine();

            sb.AppendFormat(Localization._0_free_clusters, CountFreeClusters()).AppendLine();

            sb.AppendFormat(Localization.NWFS386_Name_spaces_0,
                            string.Join(", ", GetNameSpaces().Select(GetNameSpaceName)))
              .AppendLine();

            if(_root.VolumeFlags.HasFlag(VolumeFlags.Suballocation))
                sb.AppendLine(Localization.NWFS386_Volume_has_block_suballocation);

            if(_root.VolumeFlags.HasFlag(VolumeFlags.Compression))
                sb.AppendLine(Localization.NWFS386_Volume_has_file_compression);

            if(_root.VolumeFlags.HasFlag(VolumeFlags.Migration))
                sb.AppendLine(Localization.NWFS386_Volume_has_data_migration);

            if(_root.VolumeFlags.HasFlag(VolumeFlags.Auditing)) sb.AppendLine(Localization.NWFS386_Volume_has_auditing);

            metadata = BuildMetadata();
        }
        else
        {
            VolumeInfo first = volumes.FirstOrDefault();

            if(first is not null)
            {
                metadata = new FileSystem
                {
                    Type        = FS_TYPE,
                    VolumeName  = first.Name,
                    Clusters    = first.Entry.VolumeClusters,
                    ClusterSize = first.ClusterSize
                };
            }
        }

        Clear();

        information = sb.ToString();
    }

#endregion
}