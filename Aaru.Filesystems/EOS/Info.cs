// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Info.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Coleco Adam Elementary Operating System filesystem plugin.
//
// --[ Description ] ----------------------------------------------------------
//
//     Identifies the Coleco Adam EOS filesystem and shows information.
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
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the GNU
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

public sealed partial class EOS
{
#region IFilesystem Members

    /// <inheritdoc />
    public bool Identify(IMediaImage imagePlugin, Partition partition)
    {
        BlockMapping mapping = GetMapping(imagePlugin, partition);

        return ReadVolumeRecord(imagePlugin, partition, mapping, out _, out _) == ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public void GetInformation(IMediaImage imagePlugin, Partition partition, Encoding encoding, out string information,
                               out FileSystem metadata)
    {
        encoding    ??= Encoding.ASCII;
        information =   "";
        metadata    =   new FileSystem();

        BlockMapping mapping = GetMapping(imagePlugin, partition);

        if(ReadVolumeRecord(imagePlugin, partition, mapping, out VolumeRecord volume, out byte[] firstBlock) !=
           ErrorNumber.NoError)
            return;

        ErrorNumber errno = ReadDirectory(imagePlugin,
                                          partition,
                                          mapping,
                                          volume,
                                          firstBlock,
                                          out List<DirectoryEntry> entries,
                                          out DirectoryEntry? blocksLeft);

        StringBuilder sb = new();

        sb.AppendLine(Localization.Coleco_Adam_EOS_filesystem);
        sb.AppendFormat(Localization.Volume_name_0, DecodeName(volume.Name, encoding)).AppendLine();
        sb.AppendFormat(Localization.Volume_has_0_blocks_of_1_bytes_each, volume.VolumeSize, BLOCK_SIZE).AppendLine();

        sb.AppendFormat(Localization.Directory_takes_0_blocks, volume.DirectorySize & DIRECTORY_SIZE_MASK)
          .AppendLine();

        if((volume.DirectorySize & VOLUME_DELETE_PROTECTED) != 0)
            sb.AppendLine(Localization.Volume_is_delete_protected);

        if(DecodeDate(volume.Year, volume.Month, volume.Day) is { } created)
            sb.AppendFormat(Localization.Volume_created_on_0, created).AppendLine();

        int files = entries.Count(static e => !e.Attributes.HasFlag(EntryAttributes.Deleted));

        if(errno == ErrorNumber.NoError)
        {
            sb.AppendFormat(Localization.Volume_contains_0_files, files).AppendLine();

            if(blocksLeft is { } left)
            {
                sb.AppendFormat(Localization.Volume_has_0_free_blocks, left.AllocatedBlocks).AppendLine();
                sb.AppendFormat(Localization.Free_space_starts_at_block_0, left.StartBlock).AppendLine();
            }
            else
                sb.AppendLine(Localization.Directory_has_no_BLOCKS_LEFT_entry);
        }

        information = sb.ToString();

        metadata = new FileSystem
        {
            Type         = FS_TYPE,
            ClusterSize  = BLOCK_SIZE,
            Clusters     = volume.VolumeSize,
            VolumeName   = DecodeName(volume.Name, encoding),
            CreationDate = DecodeDate(volume.Year, volume.Month, volume.Day),
            Files        = errno == ErrorNumber.NoError ? (ulong)files : null,
            FreeClusters = blocksLeft?.AllocatedBlocks,
            Bootable     = entries.Any(static e => !e.Attributes.HasFlag(EntryAttributes.Deleted) &&
                                                   e.StartBlock == 0                                &&
                                                   e.UsedBlocks > 0)
        };
    }

#endregion
}