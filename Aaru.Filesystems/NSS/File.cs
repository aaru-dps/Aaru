// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : File.cs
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

using System;
using System.Linq;
using System.Text;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Helpers;
using Aaru.Logging;
using FileAttributes = Aaru.CommonTypes.Structs.FileAttributes;

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class NSS
{
    /// <summary>UNIX file type bits of a mode</summary>
    const uint S_IFMT = 0xF000;
    /// <summary>UNIX file type of a symbolic link</summary>
    const uint S_IFLNK = 0xA000;

    /// <inheritdoc />
    public ErrorNumber Stat(string path, out FileEntryInfo stat)
    {
        stat = null;

        if(!_mounted) return ErrorNumber.AccessDenied;

        ErrorNumber errno = GetEntry(path, out Beast beast);

        if(errno != ErrorNumber.NoError) return errno;

        stat = ToEntryInfo(beast);

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadLink(string path, out string dest)
    {
        dest = null;

        if(!_mounted) return ErrorNumber.AccessDenied;

        ErrorNumber errno = GetEntry(path, out Beast beast);

        if(errno != ErrorNumber.NoError) return errno;

        if(!IsSymlink(beast)) return ErrorNumber.InvalidArgument;

        // The target is the data of the link
        errno = ReadStream(beast, out byte[] data);

        if(errno != ErrorNumber.NoError) return errno;

        dest = Encoding.UTF8.GetString(data).TrimEnd('\0');

        // Links to other volumes keep the target under a prefix
        if(dest.StartsWith(SYMLINK_PREFIX, StringComparison.Ordinal)) dest = dest[SYMLINK_PREFIX.Length..];

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber OpenFile(string path, out IFileNode node)
    {
        node = null;

        if(!_mounted) return ErrorNumber.AccessDenied;

        ErrorNumber errno = GetEntry(path, out Beast beast);

        if(errno != ErrorNumber.NoError) return errno;

        if(beast.Attributes.HasFlag(Attributes.Directory)) return ErrorNumber.IsDirectory;

        errno = CheckReadable(beast);

        if(errno != ErrorNumber.NoError) return errno;

        byte[] expanded = null;

        // Compressed data is expanded whole, the stream cannot be decoded from the middle
        if(IsCompressed(beast))
        {
            errno = ReadCompressed(beast, out expanded);

            if(errno != ErrorNumber.NoError) return errno;
        }

        node = new NssFileNode
        {
            Path        = path,
            Length      = (long)Math.Min(beast.Size, long.MaxValue),
            Offset      = 0,
            Beast       = beast,
            Expanded    = expanded,
            CachedBlock = -1
        };

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber CloseFile(IFileNode node)
    {
        if(node is not NssFileNode fileNode) return ErrorNumber.InvalidArgument;

        fileNode.BlockData   = null;
        fileNode.Expanded    = null;
        fileNode.CachedBlock = -1;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFile(IFileNode node, long length, byte[] buffer, out long read)
    {
        read = 0;

        if(!_mounted) return ErrorNumber.AccessDenied;

        if(node is not NssFileNode fileNode) return ErrorNumber.InvalidArgument;

        if(buffer is null || length < 0 || buffer.Length < length) return ErrorNumber.InvalidArgument;

        if(fileNode.Offset >= fileNode.Length) return ErrorNumber.NoError;

        if(length > fileNode.Length - fileNode.Offset) length = fileNode.Length - fileNode.Offset;

        if(fileNode.Expanded is not null)
        {
            length = Math.Min(length, fileNode.Expanded.Length - fileNode.Offset);

            if(length <= 0) return ErrorNumber.NoError;

            Array.Copy(fileNode.Expanded, fileNode.Offset, buffer, 0, length);

            read            =  length;
            fileNode.Offset += length;

            return ErrorNumber.NoError;
        }

        while(read < length)
        {
            long block   = fileNode.Offset >> BLOCK_SHIFT;
            int  inBlock = (int)(fileNode.Offset & BLOCK_SIZE - 1);
            int  toCopy  = (int)Math.Min(BLOCK_SIZE - inBlock, length - read);

            if(fileNode.CachedBlock != block)
            {
                ErrorNumber errno = ReadDataBlock(fileNode.Beast, (ulong)block, out byte[] data);

                if(errno != ErrorNumber.NoError)
                {
                    AaruLogging.Debug(MODULE_NAME,
                                      "Error reading block {0} of \"{1}\": {2}",
                                      block,
                                      fileNode.Path,
                                      errno);

                    return errno;
                }

                fileNode.BlockData   = data;
                fileNode.CachedBlock = block;
            }

            Array.Copy(fileNode.BlockData, inBlock, buffer, read, toCopy);

            read            += toCopy;
            fileNode.Offset += toCopy;
        }

        return ErrorNumber.NoError;
    }

    /// <summary>Checks that the data of a beast can be read</summary>
    /// <param name="beast">Beast</param>
    /// <returns>Error number</returns>
    static ErrorNumber CheckReadable(Beast beast)
    {
        // Data is mapped in pool blocks
        if(beast.BlockShift != BLOCK_SHIFT)
        {
            AaruLogging.Debug(MODULE_NAME, "Beast {0} has unsupported block shift {1}", beast.Zid, beast.BlockShift);

            return ErrorNumber.NotSupported;
        }

        return ErrorNumber.NoError;
    }

    /// <summary>Tells if the data of a beast must be read from its compressed copy</summary>
    /// <param name="beast">Beast</param>
    /// <returns><c>true</c> if only the compressed copy is valid</returns>
    static bool IsCompressed(Beast beast) =>
        beast.CompressionZid != 0 && beast.CompressedCopies != 0 && beast.UncompressedCopies == 0;

    /// <summary>Reads and expands the compressed copy of the data of a beast</summary>
    /// <param name="beast">Beast</param>
    /// <param name="data">The expanded data</param>
    /// <returns>Error number</returns>
    ErrorNumber ReadCompressed(Beast beast, out byte[] data)
    {
        data = null;

        ErrorNumber errno = GetBeast(beast.CompressionZid, out Beast compressed);

        if(errno != ErrorNumber.NoError) return errno;

        errno = ReadRawStream(compressed, out byte[] stream);

        if(errno != ErrorNumber.NoError) return errno;

        // The default layout is a NetWare compressed stream, the same NWFS uses; the chunked layout is not supported
        if(stream.Length < 4 || stream[1] != 1)
        {
            AaruLogging.Debug(MODULE_NAME, "Beast {0} has an unsupported compressed layout", beast.Zid);

            return ErrorNumber.NotSupported;
        }

        errno = NWFS386.Decompress(stream, out data);

        if(errno != ErrorNumber.NoError)
        {
            AaruLogging.Debug(MODULE_NAME, "Error expanding the compressed data of beast {0}: {1}", beast.Zid, errno);

            return errno;
        }

        if((ulong)data.Length != beast.Size)
        {
            AaruLogging.Debug(MODULE_NAME,
                              "Compressed data of beast {0} expands to {1} bytes instead of {2}",
                              beast.Zid,
                              data.Length,
                              beast.Size);

            Array.Resize(ref data, (int)Math.Min(beast.Size, int.MaxValue));
        }

        return ErrorNumber.NoError;
    }

    /// <summary>Reads a block of the data of a beast</summary>
    /// <param name="beast">Beast</param>
    /// <param name="block">Block of its data</param>
    /// <param name="data">Block contents, holes read as zeroes</param>
    /// <returns>Error number</returns>
    ErrorNumber ReadDataBlock(Beast beast, ulong block, out byte[] data)
    {
        data = null;

        ErrorNumber errno = MapBlock(beast, block, out ulong poolBlock);

        if(errno != ErrorNumber.NoError) return errno;

        if(poolBlock != 0) return ReadBlock(poolBlock, out data);

        data = new byte[BLOCK_SIZE];

        return ErrorNumber.NoError;
    }

    /// <summary>Reads all the data of a beast, expanding it if it is compressed</summary>
    /// <param name="beast">Beast</param>
    /// <param name="data">The data</param>
    /// <returns>Error number</returns>
    ErrorNumber ReadStream(Beast beast, out byte[] data) =>
        IsCompressed(beast) ? ReadCompressed(beast, out data) : ReadRawStream(beast, out data);

    /// <summary>Reads all the data a beast stores, without expanding it</summary>
    /// <param name="beast">Beast</param>
    /// <param name="data">The data</param>
    /// <returns>Error number</returns>
    ErrorNumber ReadRawStream(Beast beast, out byte[] data)
    {
        data = null;

        ErrorNumber errno = CheckReadable(beast);

        if(errno != ErrorNumber.NoError) return errno;

        if(beast.Size > int.MaxValue) return ErrorNumber.InvalidArgument;

        data = new byte[beast.Size];

        for(ulong offset = 0; offset < beast.Size; offset += BLOCK_SIZE)
        {
            errno = ReadDataBlock(beast, offset >> BLOCK_SHIFT, out byte[] block);

            if(errno != ErrorNumber.NoError) return errno;

            Array.Copy(block, 0, data, (long)offset, (long)Math.Min(BLOCK_SIZE, beast.Size - offset));
        }

        return ErrorNumber.NoError;
    }

    /// <summary>Tells if a beast is a symbolic link</summary>
    /// <param name="beast">Beast</param>
    /// <returns><c>true</c> if it is a symbolic link</returns>
    static bool IsSymlink(Beast beast) => !beast.Attributes.HasFlag(Attributes.Directory) &&
                                          (beast.Attributes.HasFlag(Attributes.Link) ||
                                           beast.HasUnixInfo && (beast.UnixMode & S_IFMT) == S_IFLNK);

    /// <summary>Converts a beast to file entry information</summary>
    /// <param name="beast">Beast</param>
    /// <returns>The file entry information</returns>
    static FileEntryInfo ToEntryInfo(Beast beast)
    {
        FileEntryInfo stat = new()
        {
            Inode     = beast.Zid,
            Length    = (long)Math.Min(beast.Size, long.MaxValue),
            BlockSize = BLOCK_SIZE,
            Blocks    = (long)Math.Min((beast.Size + BLOCK_SIZE - 1) / BLOCK_SIZE, long.MaxValue),
            Links     = (ulong)Math.Max(1, beast.Parents.Count(p => p.NameType == NameType.Normal))
        };

        if(beast.Attributes.HasFlag(Attributes.Directory))
            stat.Attributes = FileAttributes.Directory;
        else if(IsSymlink(beast))
            stat.Attributes = FileAttributes.Symlink;
        else
            stat.Attributes = FileAttributes.File;

        if(beast.Attributes.HasFlag(Attributes.ReadOnly)) stat.Attributes |= FileAttributes.ReadOnly;

        if(beast.Attributes.HasFlag(Attributes.Hidden)) stat.Attributes |= FileAttributes.Hidden;

        if(beast.Attributes.HasFlag(Attributes.System)) stat.Attributes |= FileAttributes.System;

        if(beast.Attributes.HasFlag(Attributes.Archive)) stat.Attributes |= FileAttributes.Archive;

        if(beast.Attributes.HasFlag(Attributes.Shareable)) stat.Attributes |= FileAttributes.Shared;

        if(beast.Attributes.HasFlag(Attributes.Migrated)) stat.Attributes |= FileAttributes.Offline;

        if(IsCompressed(beast) || beast.Attributes.HasFlag(Attributes.Compressed))
            stat.Attributes |= FileAttributes.Compressed;

        if(beast.Extents.Any(e => e.Block == 0)) stat.Attributes |= FileAttributes.Sparse;

        if(beast.HasUnixInfo)
        {
            stat.Mode = beast.UnixMode & 0xFFF;
            stat.UID  = beast.UnixUid;
            stat.GID  = beast.UnixGid;
        }

        if(!beast.HasTimes) return stat;

        stat.AccessTimeUtc       = DateHandlers.UnixUnsignedToDateTime(beast.AccessTime);
        stat.CreationTimeUtc     = DateHandlers.UnixUnsignedToDateTime(beast.CreationTime);
        stat.LastWriteTimeUtc    = DateHandlers.UnixUnsignedToDateTime(beast.ModificationTime);
        stat.StatusChangeTimeUtc = DateHandlers.UnixUnsignedToDateTime(beast.MetadataTime);

        if(beast.ArchiveTime != 0) stat.BackupTimeUtc = DateHandlers.UnixUnsignedToDateTime(beast.ArchiveTime);

        return stat;
    }
}