// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Super.cs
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

using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class NSS
{
    /// <inheritdoc />
    public ErrorNumber StatFs(out FileSystemInfo stat)
    {
        stat = null;

        if(!_mounted) return ErrorNumber.AccessDenied;

        stat = new FileSystemInfo
        {
            Blocks         = _superBlock.TotalBlocks,
            FilenameLength = MAX_NAME_LENGTH,
            Type           = FS_TYPE,
            PluginId       = Id,
            Id = new FileSystemId
            {
                IsGuid = true,
                uuid   = new System.Guid(_volumeData.InternalId)
            }
        };

        if(GetPoolBlocksInUse(out ulong inUse) == ErrorNumber.NoError && inUse <= _superBlock.TotalBlocks)
            stat.FreeBlocks = _superBlock.TotalBlocks - inUse;

        if(ReadLoggedVolumeData(out LoggedVolumeDataBlock logged) == ErrorNumber.NoError) stat.Files = logged.Objects;

        return ErrorNumber.NoError;
    }
}