// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Info.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : SCO DeskTop File System plugin.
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
public sealed partial class DTFS
{
#region IFilesystem Members

    /// <inheritdoc />
    public bool Identify(IMediaImage imagePlugin, Partition partition)
    {
        return ReadSuperBlock(imagePlugin, partition, out _, out _) == ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public void GetInformation(IMediaImage imagePlugin, Partition partition, Encoding encoding, out string information,
                               out FileSystem metadata)
    {
        information = "";
        metadata    = new FileSystem();
        encoding    ??= Encoding.GetEncoding("iso-8859-1");

        if(ReadSuperBlock(imagePlugin, partition, out SuperBlock superBlock, out bool checksumOk) !=
           ErrorNumber.NoError)
            return;

        StringBuilder sb = new StringBuilder();

        sb.AppendLine(Localization.DTFS_Name);
        sb.AppendFormat(Localization.Volume_version_0, superBlock.s_version).AppendLine();
        sb.AppendFormat(Localization.Volume_has_0_blocks_of_1_bytes_each, superBlock.s_nblock, BLOCK_SIZE).AppendLine();
        sb.AppendFormat(Localization.Volume_has_0_free_blocks, superBlock.s_nfree).AppendLine();
        sb.AppendFormat(Localization.Volume_has_0_inodes, superBlock.s_ndtno).AppendLine();

        string fsName = StringHandlers.CToString(superBlock.s_fname, encoding);
        string vName  = StringHandlers.CToString(superBlock.s_vname, encoding);

        if(!string.IsNullOrWhiteSpace(fsName)) sb.AppendFormat(Localization.File_system_name_0, fsName).AppendLine();

        if(!string.IsNullOrWhiteSpace(vName)) sb.AppendFormat(Localization.Volume_name_0, vName).AppendLine();

        sb.AppendFormat(Localization.Volume_last_modified_on_0, DateHandlers.UnixToDateTime(superBlock.s_time))
          .AppendLine();

        // Same ratio the kernel reports, counting metadata as uncompressible
        ulong used         = (ulong)superBlock.s_ndblks  + superBlock.s_nmdblks;
        ulong uncompressed = (ulong)superBlock.s_nudblks + superBlock.s_nmdblks;

        if(uncompressed > 0)
        {
            sb.AppendFormat(Localization.DTFS_Compression_saves_0_of_the_space,
                            (1.0 - (double)used / uncompressed) * 100.0)
              .AppendLine();
        }

        if(!checksumOk)
        {
            if(ReadBlocks(imagePlugin, partition, SUPERBLOCK_BLOCK, 1, out byte[] data) == ErrorNumber.NoError)
            {
                sb.AppendFormat(Localization.DTFS_Superblock_checksum_0_is_incorrect_should_be_1,
                                superBlock.s_cksum,
                                Checksum(data))
                  .AppendLine();
            }
        }

        metadata = new FileSystem
        {
            Type             = FS_TYPE,
            VolumeName       = GetVolumeName(superBlock, encoding),
            Clusters         = superBlock.s_nblock,
            ClusterSize      = BLOCK_SIZE,
            FreeClusters     = superBlock.s_nfree,
            Files            = superBlock.s_ndtno,
            ModificationDate = DateHandlers.UnixToDateTime(superBlock.s_time)
        };

        // The creation date is the one of the root directory
        if(Initialize(imagePlugin, partition, encoding) == ErrorNumber.NoError)
        {
            sb.AppendFormat(Localization.Volume_created_on_0, DateHandlers.UnixToDateTime(_rootDnode.od_crtime))
              .AppendLine();

            metadata = BuildMetadata();
        }

        _directoryCache.Clear();
        _imagePlugin = null;

        information = sb.ToString();
    }

#endregion
}