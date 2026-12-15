// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Mount.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Coleco Adam Elementary Operating System filesystem plugin.
//
// --[ Description ] ----------------------------------------------------------
//
//     Mounts the Coleco Adam EOS filesystem.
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
using Aaru.CommonTypes.Structs;
using Partition = Aaru.CommonTypes.Partition;

namespace Aaru.Filesystems;

public sealed partial class EOS
{
#region IReadOnlyFilesystem Members

    /// <inheritdoc />
    public ErrorNumber Mount(IMediaImage                imagePlugin, Partition partition, Encoding encoding,
                             Dictionary<string, string> options,     string    @namespace)
    {
        _encoding = encoding ?? Encoding.ASCII;
        _mapping  = GetMapping(imagePlugin, partition);

        ErrorNumber errno = ReadVolumeRecord(imagePlugin, partition, _mapping, out _volume, out byte[] firstBlock);

        if(errno != ErrorNumber.NoError) return errno;

        errno = ReadDirectory(imagePlugin,
                              partition,
                              _mapping,
                              _volume,
                              firstBlock,
                              out List<DirectoryEntry> entries,
                              out _blocksLeft);

        if(errno != ErrorNumber.NoError) return errno;

        _files = [];

        foreach(DirectoryEntry entry in entries.Where(static e => !e.Attributes.HasFlag(EntryAttributes.Deleted)))
        {
            string name = DecodeName(entry.Name, _encoding);

            if(string.IsNullOrEmpty(name)) continue;

            // Two files of one name would hide each other: the later ones get a number
            string unique = name;

            for(int i = 2; _files.ContainsKey(unique); i++) unique = $"{name}~{i}";

            _files[unique] = entry;
        }

        _imagePlugin = imagePlugin;
        _partition   = partition;

        _statFs = new FileSystemInfo
        {
            Blocks         = _volume.VolumeSize,
            FilenameLength = NAME_LENGTH - 1,
            Files          = (ulong)_files.Count,
            FreeBlocks     = _blocksLeft?.AllocatedBlocks ?? 0,
            PluginId       = Id,
            Type           = FS_TYPE
        };

        Metadata = new FileSystem
        {
            Type         = FS_TYPE,
            ClusterSize  = BLOCK_SIZE,
            Clusters     = _volume.VolumeSize,
            Files        = (ulong)_files.Count,
            FreeClusters = _blocksLeft?.AllocatedBlocks,
            VolumeName   = DecodeName(_volume.Name, _encoding),
            CreationDate = DecodeDate(_volume.Year, _volume.Month, _volume.Day),
            Bootable     = _files.Values.Any(static e => e.StartBlock == 0 && e.UsedBlocks > 0)
        };

        _mounted = true;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber Unmount()
    {
        if(!_mounted) return ErrorNumber.AccessDenied;

        _mounted     = false;
        _files       = null;
        _blocksLeft  = null;
        _imagePlugin = null;

        return ErrorNumber.NoError;
    }

#endregion
}