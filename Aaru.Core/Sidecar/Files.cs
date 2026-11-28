// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Files.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Creates sidecar information of files contained in supported read-only
//     filesystems.
//
// --[ License ] --------------------------------------------------------------
//
//     This program is free software: you can redistribute it and/or modify
//     it under the terms of the GNU General Public License as
//     published by the Free Software Foundation, either version 3 of the
//     License, or (at your option) any later version.
//
//     This program is distributed in the hope that it will be useful,
//     but WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//     GNU General Public License for more details.
//
//     You should have received a copy of the GNU General Public License
//     along with this program.  If not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;
using System.Collections.Generic;
using System.Linq;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Logging;
using Sentry;
using Spectre.Console;
using Directory = Aaru.CommonTypes.AaruMetadata.Directory;
using FileAttributes = Aaru.CommonTypes.Structs.FileAttributes;

namespace Aaru.Core;

public sealed partial class Sidecar
{
    FilesystemContents Files(IReadOnlyFilesystem filesystem)
    {
        var contents = new FilesystemContents();

        ErrorNumber ret = filesystem.OpenDir("/", out IDirNode node);

        if(ret != ErrorNumber.NoError) return null;

        List<Directory>    directories = [];
        List<ContentsFile> files       = [];

        while(filesystem.ReadDir(node, out string dirent) == ErrorNumber.NoError && dirent is not null)
        {
            ret = filesystem.Stat(dirent, out FileEntryInfo stat);

            if(ret != ErrorNumber.NoError)
            {
                AaruLogging.Debug(MODULE_NAME, Localization.Core.Cannot_stat_0, dirent);

                continue;
            }

            if(stat.Attributes.HasFlag(FileAttributes.Directory))
            {
                try
                {
                    directories.Add(SidecarDirectory(filesystem, "", dirent, stat));
                }
                catch(Exception ex)
                {
                    SentrySdk.CaptureException(ex);
                }

                continue;
            }

            try
            {
                files.Add(SidecarFile(filesystem, "", dirent, stat));
            }
            catch(Exception ex)
            {
                SentrySdk.CaptureException(ex);
            }
        }

        filesystem.CloseDir(node);

        if(files.Count > 0) contents.Files = files.Where(static f => f != null).OrderBy(static f => f.Name, StringComparer.Ordinal).ToList();

        if(directories.Count > 0)
            contents.Directories = directories.Where(static d => d != null).OrderBy(static d => d.Name, StringComparer.Ordinal).ToList();

        return contents;
    }

    Directory SidecarDirectory(IReadOnlyFilesystem filesystem, string path, string filename, FileEntryInfo stat)
    {
        var directory = new Directory
        {
            AccessTime       = stat.AccessTimeUtc,
            Attributes       = (ulong)stat.Attributes,
            BackupTime       = stat.BackupTimeUtc,
            CreationTime     = stat.CreationTimeUtc,
            DeviceNumber     = stat.DeviceNo,
            Inode            = stat.Inode,
            LastWriteTime    = stat.LastWriteTimeUtc,
            Links            = stat.Links,
            Name             = filename,
            PosixGroupId     = stat.GID,
            PosixMode        = stat.Mode,
            PosixUserId      = stat.UID,
            StatusChangeTime = stat.StatusChangeTimeUtc
        };

        ErrorNumber ret = filesystem.OpenDir(path + "/" + filename, out IDirNode node);

        if(ret != ErrorNumber.NoError) return null;

        List<Directory>    directories = [];
        List<ContentsFile> files       = [];

        while(filesystem.ReadDir(node, out string dirent) == ErrorNumber.NoError && dirent is not null)
        {
            ret = filesystem.Stat(path + "/" + filename + "/" + dirent, out FileEntryInfo entryStat);

            if(ret != ErrorNumber.NoError)
            {
                AaruLogging.Debug(MODULE_NAME, Localization.Core.Cannot_stat_0, dirent);

                continue;
            }

            if(entryStat.Attributes.HasFlag(FileAttributes.Directory))
            {
                try
                {
                    directories.Add(SidecarDirectory(filesystem, path + "/" + filename, dirent, entryStat));
                }
                catch(Exception ex)
                {
                    SentrySdk.CaptureException(ex);
                }

                continue;
            }

            try
            {
                files.Add(SidecarFile(filesystem, path + "/" + filename, dirent, entryStat));
            }
            catch(Exception ex)
            {
                SentrySdk.CaptureException(ex);
            }
        }

        if(files.Count > 0) directory.Files = files.Where(static f => f != null).OrderBy(static f => f.Name, StringComparer.Ordinal).ToList();

        if(directories.Count > 0)
            directory.Directories = directories.Where(static d => d != null).OrderBy(static d => d.Name, StringComparer.Ordinal).ToList();

        return directory;
    }

    ContentsFile SidecarFile(IReadOnlyFilesystem filesystem, string path, string filename, FileEntryInfo stat)
    {
        Checksum fileChkWorker =
            _enableSpamsum ? new Checksum() : new Checksum(EnableChecksum.All & ~EnableChecksum.SpamSum);

        var file = new ContentsFile
        {
            AccessTime       = stat.AccessTimeUtc,
            Attributes       = (ulong)stat.Attributes,
            BackupTime       = stat.BackupTimeUtc,
            CreationTime     = stat.CreationTimeUtc,
            DeviceNumber     = stat.DeviceNo,
            Inode            = stat.Inode,
            LastWriteTime    = stat.LastWriteTimeUtc,
            Length           = (ulong)stat.Length,
            Links            = stat.Links,
            Name             = filename,
            PosixGroupId     = stat.GID,
            PosixMode        = stat.Mode,
            PosixUserId      = stat.UID,
            StatusChangeTime = stat.StatusChangeTimeUtc
        };

        byte[] data = null;

        if(stat.Length > 0)
        {
            long position = 0;

#pragma warning disable PH2069
            UpdateStatus("{0}",
                         string.Format(Localization.Core.Hashing_file_0_1,
                                       Markup.Escape(path.Replace("{", "{{").Replace("}", "}}")),
                                       Markup.Escape(filename.Replace("{", "{{").Replace("}", "}}"))));
#pragma warning restore PH2069

            InitProgress2();

            ErrorNumber error = filesystem.OpenFile(path + "/" + filename, out IFileNode fileNode);

            if(error == ErrorNumber.NoError)
            {
                data = new byte[1048576];

                while(position < stat.Length - 1048576)
                {
                    if(_aborted) return file;

                    // TODO: Better error handling
                    filesystem.ReadFile(fileNode, 1048576, data, out _);

                    UpdateProgress2(Localization.Core.Hashing_file_byte_0_of_1, position, stat.Length);

                    fileChkWorker.Update(data);

                    position += 1048576;
                }

                data = new byte[stat.Length - position];
                filesystem.ReadFile(fileNode, data.Length, data, out _);

                UpdateProgress2(Localization.Core.Hashing_file_byte_0_of_1, position, stat.Length);

                fileChkWorker.Update(data);
                filesystem.CloseFile(fileNode);
            }

            EndProgress2();

            file.Checksums = fileChkWorker.End();
        }
        else
            file.Checksums = _emptyChecksums;

        ErrorNumber ret = filesystem.ListXAttr(path + "/" + filename, out List<string> xattrs);

        if(ret != ErrorNumber.NoError) return file;

        List<ExtendedAttribute> xattrTypes = [];

        foreach(string xattr in xattrs)
        {
            ret = filesystem.GetXattr(path + "/" + filename, xattr, ref data);

            if(ret != ErrorNumber.NoError) continue;

            Checksum xattrChkWorker =
                _enableSpamsum ? new Checksum() : new Checksum(EnableChecksum.All & ~EnableChecksum.SpamSum);

            xattrChkWorker.Update(data);

            xattrTypes.Add(new ExtendedAttribute
            {
                Checksums = xattrChkWorker.End(),
                Length    = (ulong)data.Length,
                Name      = xattr
            });
        }

        if(xattrTypes.Count > 0) file.ExtendedAttributes = xattrTypes.OrderBy(static x => x.Name, StringComparer.Ordinal).ToList();

        return file;
    }
}