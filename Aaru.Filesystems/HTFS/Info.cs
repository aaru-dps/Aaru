// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Info.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : SCO High Throughput File System plugin.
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
public sealed partial class HTFS
{
#region IFilesystem Members

    /// <inheritdoc />
    public bool Identify(IMediaImage imagePlugin, Partition partition)
    {
        return ReadSuperBlock(imagePlugin, partition, out _) == ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public void GetInformation(IMediaImage imagePlugin, Partition partition, Encoding encoding, out string information,
                               out FileSystem metadata)
    {
        information = "";
        metadata    = new FileSystem();
        encoding    ??= Encoding.GetEncoding("iso-8859-1");

        if(ReadSuperBlock(imagePlugin, partition, out SuperBlock superBlock) != ErrorNumber.NoError) return;

        uint blockSize = GetBlockSize(superBlock);

        StringBuilder sb = new StringBuilder();

        sb.AppendLine(Localization.HTFS_Name);
        sb.AppendFormat(Localization.Volume_version_0, superBlock.s_version).AppendLine();
        sb.AppendFormat(Localization.Volume_has_0_blocks_of_1_bytes_each, superBlock.s_fsize, blockSize).AppendLine();
        sb.AppendFormat(Localization.Volume_has_0_free_blocks, superBlock.s_tfree).AppendLine();
        sb.AppendFormat(Localization.HTFS_Inode_list_takes_0_blocks, superBlock.s_isize - 2).AppendLine();
        sb.AppendFormat(Localization.Volume_has_0_inodes, (ulong)(superBlock.s_isize - 2) * (blockSize / INODE_SIZE))
          .AppendLine();
        sb.AppendFormat(Localization._0_free_inodes, superBlock.s_totinode).AppendLine();

        string fsName = StringHandlers.CToString(superBlock.s_fname, encoding);
        string fsPack = StringHandlers.CToString(superBlock.s_fpack, encoding);

        if(!string.IsNullOrWhiteSpace(fsName)) sb.AppendFormat(Localization.File_system_name_0, fsName).AppendLine();

        if(!string.IsNullOrWhiteSpace(fsPack))
            sb.AppendFormat(Localization.File_system_pack_name_0, fsPack).AppendLine();

        sb.AppendFormat(Localization.Volume_last_modified_on_0, DateHandlers.UnixToDateTime(superBlock.s_time))
          .AppendLine();

        if(superBlock.s_logino != 0)
            sb.AppendFormat(Localization.HTFS_Intent_log_is_inode_0, superBlock.s_logino).AppendLine();

        if(superBlock.s_slogino != 0)
            sb.AppendFormat(Localization.HTFS_Sync_log_is_inode_0, superBlock.s_slogino).AppendLine();

        if(superBlock.s_txid != 0)
            sb.AppendFormat(Localization.HTFS_Last_transaction_0, superBlock.s_txid).AppendLine();

        switch(superBlock.s_state)
        {
            case STATE_BAD:
                sb.AppendLine(Localization.HTFS_Root_directory_is_marked_bad);

                break;
            case STATE_BAD_BLOCK:
                sb.AppendLine(Localization.HTFS_Volume_was_damaged_by_a_bad_block);

                break;
            default:
                sb.AppendLine(IsClean(superBlock) ? Localization.Volume_is_clean : Localization.Volume_is_dirty);

                break;
        }

        metadata = BuildMetadata(superBlock, encoding);

        // The creation date is the one of the root directory
        if(Initialize(imagePlugin, partition, encoding) == ErrorNumber.NoError)
        {
            if(_rootInode.di_crtime != 0)
            {
                sb.AppendFormat(Localization.Volume_created_on_0, DateHandlers.UnixToDateTime(_rootInode.di_crtime))
                  .AppendLine();
            }

            metadata = BuildMetadata();
        }

        _directoryCache.Clear();
        _imagePlugin = null;
        _logInodes   = null;

        information = sb.ToString();
    }

#endregion
}