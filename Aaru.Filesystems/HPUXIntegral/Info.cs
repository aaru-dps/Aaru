// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Info.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : HP-UX Integral PC filesystem plugin.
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
using Aaru.Helpers;
using Partition = Aaru.CommonTypes.Partition;

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class HPUXIntegral
{
#region IFilesystem Members

    /// <inheritdoc />
    public bool Identify(IMediaImage imagePlugin, Partition partition)
    {
        if(ReadSuperBlock(imagePlugin, partition, out SuperBlock superBlock) != ErrorNumber.NoError) return false;

        // There is no magic number, so the root directory must look right
        return ReadInode(imagePlugin, partition, superBlock, ROOT_INODE, out Inode root) == ErrorNumber.NoError &&
               IsRootDirectory(imagePlugin, partition, superBlock, root);
    }

    /// <inheritdoc />
    public void GetInformation(IMediaImage imagePlugin, Partition partition, Encoding encoding, out string information,
                               out FileSystem metadata)
    {
        information = "";
        metadata    = new FileSystem();
        encoding    ??= Encoding.GetEncoding("iso-8859-1");

        if(ReadSuperBlock(imagePlugin, partition, out SuperBlock superBlock) != ErrorNumber.NoError) return;

        StringBuilder sb = new();

        sb.AppendLine(Localization.HPUXIntegral_Name);

        bool hasHeader = ReadVolumeHeader(imagePlugin, partition, out VolumeHeader header);

        if(hasHeader)
        {
            string label = StringHandlers.CToString(header.label, encoding);

            if(!string.IsNullOrWhiteSpace(label)) sb.AppendFormat(Localization.Volume_name_0, label).AppendLine();

            sb.AppendFormat(Localization.Volume_created_on_0, DateHandlers.LifToDateTime(header.date)).AppendLine();
        }

        sb.AppendFormat(Localization.Volume_has_0_blocks_of_1_bytes_each, superBlock.s_fsize, BLOCK_SIZE).AppendLine();
        sb.AppendFormat(Localization.Volume_has_0_free_blocks, superBlock.s_tfree).AppendLine();
        sb.AppendFormat(Localization.Inode_list_uses_0_blocks, superBlock.s_isize - FIRST_INODE_BLOCK).AppendLine();
        sb.AppendFormat(Localization.Volume_has_0_inodes, GetInodeCount(superBlock)).AppendLine();
        sb.AppendFormat(Localization._0_free_inodes, superBlock.s_tinode).AppendLine();

        string fsName = StringHandlers.CToString(superBlock.s_fname, encoding);
        string fsPack = StringHandlers.CToString(superBlock.s_fpack, encoding);

        if(!string.IsNullOrWhiteSpace(fsName)) sb.AppendFormat(Localization.File_system_name_0, fsName).AppendLine();

        if(!string.IsNullOrWhiteSpace(fsPack))
            sb.AppendFormat(Localization.File_system_pack_name_0, fsPack).AppendLine();

        sb.AppendFormat(Localization.Volume_last_modified_on_0, DateHandlers.UnixToDateTime(superBlock.s_time))
          .AppendLine();

        sb.AppendFormat(Localization.HPUXIntegral_Free_block_interleave_0, superBlock.s_gap).AppendLine();

        metadata = BuildMetadata(superBlock, hasHeader ? header : null, encoding);

        information = sb.ToString();
    }

#endregion
}