// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Info.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Novell Storage Services plugin.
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
using System.Text;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Helpers;
using Partition = Aaru.CommonTypes.Partition;

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class NSS
{
#region IFilesystem Members

    /// <inheritdoc />
    public bool Identify(IMediaImage imagePlugin, Partition partition) =>
        FindPool(imagePlugin, partition, out _, out _) == ErrorNumber.NoError;

    /// <inheritdoc />
    public void GetInformation(IMediaImage imagePlugin, Partition partition, Encoding encoding, out string information,
                               out FileSystem metadata)
    {
        information = "";
        metadata    = new FileSystem();

        if(FindPool(imagePlugin, partition, out ulong poolOffset, out SuperBlockHeader superBlock) !=
           ErrorNumber.NoError)
            return;

        StringBuilder sb = new();

        sb.AppendLine(Localization.NSS_Name);
        sb.AppendFormat(Localization.NSS_Pool_0, GetName(superBlock.Name, 0, VOLUME_NAME_SIZE)).AppendLine();
        sb.AppendFormat(Localization.NSS_Pool_GUID_0, GuidToString(superBlock.InternalId)).AppendLine();

        sb.AppendFormat(Localization.NSS_Media_format_version_0_1, superBlock.MediaMajor, superBlock.MediaMinor)
          .AppendLine();

        if(superBlock.CreationTime != 0)
        {
            sb.AppendFormat(Localization.NSS_Pool_created_on_0,
                            DateHandlers.UnixUnsignedToDateTime(superBlock.CreationTime))
              .AppendLine();
        }

        _imagePlugin = imagePlugin;
        _partition   = partition;
        _poolOffset  = poolOffset;
        _superBlock  = superBlock;
        _wide        = superBlock.Signature == SUPERBLOCK64_MAGIC;

        if(_wide) sb.AppendLine(Localization.NSS_Pool_has_64_bit_block_numbers);

        GetPoolBlocksInUse(out ulong inUse);

        sb.AppendFormat(Localization.NSS_Pool_has_0_blocks_of_1_bytes_2_in_use,
                        superBlock.TotalBlocks,
                        BLOCK_SIZE,
                        inUse)
          .AppendLine();

        _clean = IsClean();

        if(!_clean) sb.AppendLine(Localization.NSS_Pool_was_not_deactivated_cleanly);

        if(GetVolumes(out List<VolumeInfo> volumes) == ErrorNumber.NoError)
        {
            foreach(VolumeInfo volume in volumes)
            {
                if(ReadVolumeData(volume.VolumeDataBlock, out VolumeDataBlock volumeData, out _) != ErrorNumber.NoError)
                    continue;

                sb.AppendFormat(volume.IsInternal ? Localization.NSS_Internal_volume_0_GUID_1
                                                  : Localization.NSS_Volume_0_GUID_1,
                                volume.Name,
                                GuidToString(volumeData.InternalId))
                  .AppendLine();
            }
        }

        if(Initialize(imagePlugin, partition, null) == ErrorNumber.NoError)
        {
            sb.AppendFormat(Localization.NSS_Mounted_volume_0, _volume.Name).AppendLine();

            if(_volumeData.CreationTime != 0)
            {
                sb.AppendFormat(Localization.Volume_created_on_0,
                                DateHandlers.UnixUnsignedToDateTime(_volumeData.CreationTime))
                  .AppendLine();
            }

            if(ReadLoggedVolumeData(out LoggedVolumeDataBlock logged) == ErrorNumber.NoError)
            {
                sb.AppendFormat(Localization.NSS_Volume_has_0_files_and_1_objects_in_2_blocks,
                                logged.Files,
                                logged.Objects,
                                logged.InUseBlocks)
                  .AppendLine();

                if(logged.DeletedFiles > 0)
                    sb.AppendFormat(Localization.NSS_Volume_has_0_deleted_files, logged.DeletedFiles).AppendLine();
            }

            sb.AppendFormat(Localization.NSS_Name_spaces_0, GetNameSpaceNames(_volumeData.NameSpaceMask))
              .AppendLine();

            metadata = BuildMetadata();
        }

        Clear();

        information = sb.ToString();
    }

#endregion

    /// <summary>Gets the names of the name spaces in a mask</summary>
    /// <param name="mask">Name space mask</param>
    /// <returns>The names, separated by commas</returns>
    static string GetNameSpaceNames(uint mask)
    {
        List<string> names = [];

        if((mask & 1u << (int)NameSpace.Dos) != 0) names.Add("DOS");

        if((mask & 1u << (int)NameSpace.Mac) != 0) names.Add("Macintosh");

        if((mask & 1u << (int)NameSpace.Nfs) != 0) names.Add("NFS");

        if((mask & 1u << (int)NameSpace.Long) != 0) names.Add("Long");

        return string.Join(", ", names);
    }
}