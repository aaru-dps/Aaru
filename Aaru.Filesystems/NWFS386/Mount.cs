// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Mount.cs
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

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Helpers;
using Aaru.Logging;
using Partition = Aaru.CommonTypes.Partition;

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class NWFS386
{
    /// <inheritdoc />
    public ErrorNumber Mount(IMediaImage                imagePlugin, Partition partition, Encoding encoding,
                             Dictionary<string, string> options,     string    @namespace)
    {
        AaruLogging.Debug(MODULE_NAME, "Mounting NetWare volume");

        switch(@namespace?.ToLowerInvariant())
        {
            case null:
            case "best":
                _namespace = null;

                break;
            case "dos":
                _namespace = NameSpace.Dos;

                break;
            case "mac":
                _namespace = NameSpace.Mac;

                break;
            case "nfs":
                _namespace = NameSpace.Nfs;

                break;
            case "long":
                _namespace = NameSpace.Long;

                break;
            default:
                return ErrorNumber.InvalidArgument;
        }

        string volumeName = null;

        options?.TryGetValue("volume", out volumeName);

        ErrorNumber errno = Initialize(imagePlugin, partition, encoding, volumeName);

        if(errno != ErrorNumber.NoError) return errno;

        Metadata = BuildMetadata();

        _mounted = true;

        AaruLogging.Debug(MODULE_NAME, "Volume mounted successfully");

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber Unmount()
    {
        if(!_mounted) return ErrorNumber.AccessDenied;

        Clear();

        _mounted = false;

        return ErrorNumber.NoError;
    }

    /// <summary>Frees everything read from the volume</summary>
    void Clear()
    {
        _directoryCache.Clear();
        _binChains.Clear();
        _bins              = null;
        _children          = null;
        _directory         = null;
        _entries           = null;
        _extendedDirectory = null;
        _fatIndex          = null;
        _fatNext           = null;
        _imagePlugin       = null;
        _redirections      = null;
        _volume            = null;
    }

    /// <summary>Reads the structures of a volume needed to read its files</summary>
    /// <param name="imagePlugin">Image to read from</param>
    /// <param name="partition">Partition that holds the volume</param>
    /// <param name="encoding">Encoding for names, code page 437 if <c>null</c></param>
    /// <param name="volumeName">Name of the volume to read, the first one if <c>null</c></param>
    /// <returns>Error number</returns>
    ErrorNumber Initialize(IMediaImage imagePlugin, Partition partition, Encoding encoding, string volumeName)
    {
        Clear();

        _imagePlugin = imagePlugin;
        _partition   = partition;
        _encoding    = encoding ?? Encoding.GetEncoding("IBM437");
        _macEncoding = Encoding.GetEncoding("macintosh");

        ErrorNumber errno = ReadVolumeTable(imagePlugin, partition, out _hotFix, out List<VolumeTableEntry> entries);

        if(errno != ErrorNumber.NoError) return errno;

        List<VolumeInfo> volumes = GetVolumes(entries, _encoding);

        _volume = volumeName is null
                      ? volumes.FirstOrDefault(static v => v.Complete) ?? volumes.FirstOrDefault()
                      : volumes.FirstOrDefault(v => v.Name.Equals(volumeName, StringComparison.OrdinalIgnoreCase));

        if(_volume is null) return ErrorNumber.NoSuchFile;

        // Volumes that span partitions are not supported, but a segment in this partition can be the only one needed
        if(!_volume.Complete)
        {
            AaruLogging.Debug(MODULE_NAME, "Volume {0} has segments in other partitions", _volume.Name);

            return ErrorNumber.NotSupported;
        }

        AaruLogging.Debug(MODULE_NAME,
                          "Volume {0}, {1} clusters of {2} bytes",
                          _volume.Name,
                          _volume.Entry.VolumeClusters,
                          _volume.ClusterSize);

        errno = LoadRedirections();

        if(errno != ErrorNumber.NoError)
        {
            AaruLogging.Debug(MODULE_NAME, "Error reading the hotfix tables: {0}", errno);

            return errno;
        }

        errno = LoadFat();

        if(errno != ErrorNumber.NoError)
        {
            AaruLogging.Debug(MODULE_NAME, "Error reading the file allocation table: {0}", errno);

            return errno;
        }

        errno = ReadDirectory(_volume.Entry.FirstDirectory, out _directory);

        if(errno != ErrorNumber.NoError)
        {
            AaruLogging.Debug(MODULE_NAME, "Error reading the directory, trying its copy: {0}", errno);

            errno = ReadDirectory(_volume.Entry.SecondDirectory, out _directory);

            if(errno != ErrorNumber.NoError) return errno;
        }

        _root = Marshal.ByteArrayToStructureLittleEndian<RootRecord>(_directory, 0, RECORD_SIZE);

        LoadBins();

        // The extended directory keeps long names and extended attributes, NetWare 3.x volumes may not have one
        _extendedDirectory = ReadExtendedDirectory(_root.ExtendedDirectoryChain0) ??
                             ReadExtendedDirectory(_root.ExtendedDirectoryChain1);

        LoadEntries();

        return ErrorNumber.NoError;
    }

    /// <summary>Reads a copy of the extended directory</summary>
    /// <param name="head">First cluster of the extended directory</param>
    /// <returns>The extended directory contents, <c>null</c> if there is none or it cannot be read</returns>
    byte[] ReadExtendedDirectory(uint head)
    {
        if(head is 0 or END_OF_CHAIN) return null;

        ErrorNumber errno = ReadChain(head, out byte[] extendedDirectory);

        if(errno == ErrorNumber.NoError) return extendedDirectory;

        AaruLogging.Debug(MODULE_NAME, "Error reading the extended directory at cluster {0}: {1}", head, errno);

        return null;
    }

    /// <summary>Reads a copy of the directory and checks it starts with the root record</summary>
    /// <param name="head">First cluster of the directory</param>
    /// <param name="directory">The directory contents</param>
    /// <returns>Error number</returns>
    ErrorNumber ReadDirectory(uint head, out byte[] directory)
    {
        ErrorNumber errno = ReadChain(head, out directory);

        if(errno != ErrorNumber.NoError) return errno;

        if(directory.Length < RECORD_SIZE || BitConverter.ToInt32(directory, 0) != ROOT_NODE)
            return ErrorNumber.InvalidArgument;

        return ErrorNumber.NoError;
    }

    /// <summary>Gets the name spaces the volume has, from its root record</summary>
    /// <returns>Name spaces</returns>
    List<NameSpace> GetNameSpaces()
    {
        // DOS is always there, even when the volume lists no name spaces
        List<NameSpace> nameSpaces = [];
        int             count      = Math.Min((int)_root.NameSpaceCount, 10);

        if(count == 0) nameSpaces.Add(NameSpace.Dos);

        // NetWare 4.x keeps them in nibbles after the Directory Services object ID, NetWare 3.x one per byte
        bool nibbles = (_root.VolumeFlags & (VolumeFlags.NewTrusteeCount | VolumeFlags.DirectoryServices)) != 0;

        for(int i = 0; i < count; i++)
        {
            byte value = nibbles
                             ? (byte)(i / 2 + 4 < _root.NameSpaceTable.Length
                                          ? _root.NameSpaceTable[i / 2 + 4] >> (i % 2 == 0 ? 0 : 4) & 0x0F
                                          : 0)
                             : _root.NameSpaceTable[i];

            nameSpaces.Add((NameSpace)value);
        }

        return nameSpaces;
    }

    /// <summary>Gets the name of a name space</summary>
    /// <param name="nameSpace">Name space</param>
    /// <returns>Its name</returns>
    static string GetNameSpaceName(NameSpace nameSpace)
    {
        return nameSpace switch
               {
                   NameSpace.Dos  => "DOS",
                   NameSpace.Mac  => "MAC",
                   NameSpace.Nfs  => "NFS",
                   NameSpace.Ftam => "FTAM",
                   NameSpace.Long => "LONG",
                   _              => $"{(byte)nameSpace}"
               };
    }

    /// <summary>Converts a NetWare date and time to a date</summary>
    /// <param name="dateAndTime">DOS date in the upper half, DOS time in the lower half</param>
    /// <returns>The date, <c>null</c> if not set</returns>
    static DateTime? ToDateTime(uint dateAndTime)
    {
        if(dateAndTime == 0) return null;

        return DateHandlers.DosToDateTime((ushort)(dateAndTime >> 16), (ushort)(dateAndTime & 0xFFFF));
    }

    /// <summary>Builds the filesystem metadata of an initialized volume</summary>
    /// <returns>The metadata</returns>
    FileSystem BuildMetadata()
    {
        return new FileSystem
        {
            Type             = FS_TYPE,
            VolumeName       = _volume.Name,
            Clusters         = _volume.Entry.VolumeClusters,
            ClusterSize      = _volume.ClusterSize,
            FreeClusters     = CountFreeClusters(),
            Files            = (ulong)_entries.Count,
            CreationDate     = ToDateTime(_root.CreateDateAndTime),
            ModificationDate = ToDateTime(_root.LastModifiedDateAndTime),
            BackupDate       = ToDateTime(_root.LastArchivedDateAndTime)
        };
    }
}