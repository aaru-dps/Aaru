// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Mounts.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Linux direct device access.
//
// --[ Description ] ----------------------------------------------------------
//
//     Detects and unmounts filesystems mounted from a Linux device.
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
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Sentry;

namespace Aaru.Devices.Linux;

/// <summary>A filesystem mounted from a device</summary>
/// <param name="Source">Block device the filesystem is mounted from</param>
/// <param name="MountPoint">Directory where the filesystem is mounted</param>
/// <param name="FileSystem">Kernel filesystem type</param>
public readonly record struct MountEntry(string Source, string MountPoint, string FileSystem);

/// <summary>Detects and unmounts filesystems mounted from a Linux device</summary>
[SupportedOSPlatform("linux")]
public static class Mounts
{
    const string SYS_BLOCK = "/sys/class/block/";

    /// <summary>
    ///     Gets all filesystems mounted from the specified device, its partitions, or any device stacked on top of them
    ///     (device mapper, software RAID)
    /// </summary>
    /// <param name="devicePath">Device path as given to the dump command</param>
    /// <returns>Mounted filesystems, deepest mount point first, so they can be unmounted in order</returns>
    public static List<MountEntry> GetMounts(string devicePath)
    {
        List<MountEntry> mounts = [];

        if(string.IsNullOrEmpty(devicePath) || devicePath.Contains("://")) return mounts;

        try
        {
            string disk = GetWholeDiskName(devicePath);

            if(disk is null) return mounts;

            HashSet<string> devNumbers = [];
            HashSet<string> devNames   = [];
            CollectDevices(disk, devNumbers, devNames, 0);

            if(devNumbers.Count == 0) return mounts;

            foreach(string line in File.ReadLines("/proc/self/mountinfo"))
            {
                string[] fields = line.Split(' ');

                if(fields.Length < 7) continue;

                int separator = Array.IndexOf(fields, "-", 6);

                if(separator < 0 || separator + 2 >= fields.Length) continue;

                string source = Unescape(fields[separator + 2]);

                // Filesystems like btrfs report an anonymous device number, so match the source device too
                if(!devNumbers.Contains(fields[2]) && !devNames.Contains(GetKernelName(source))) continue;

                mounts.Add(new MountEntry(source,
                                          Unescape(fields[4]),
                                          Unescape(fields[separator + 1])));
            }
        }
        catch(Exception ex)
        {
            // Not being able to read sysfs or procfs means we cannot tell, so do not block dumping
            SentrySdk.CaptureException(ex);

            return [];
        }

        return mounts.OrderByDescending(static m => m.MountPoint.Count(static c => c == '/'))
                     .ThenByDescending(static m => m.MountPoint.Length)
                     .ToList();
    }

    /// <summary>
    ///     Unmounts a filesystem, trying first with udisks (works for desktop automounts without root) and then with the
    ///     umount2 system call
    /// </summary>
    /// <param name="entry">Filesystem to unmount</param>
    /// <param name="error">Reason why the filesystem could not be unmounted</param>
    /// <returns><c>true</c> if the filesystem was unmounted</returns>
    public static bool Unmount(MountEntry entry, out string error)
    {
        error = null;
        string udisksError = null;
        string udisksctl   = FindInPath("udisksctl");

        if(udisksctl is not null && entry.Source.StartsWith("/dev/", StringComparison.Ordinal))
        {
            try
            {
                var psi = new ProcessStartInfo(udisksctl)
                {
                    RedirectStandardError  = true,
                    RedirectStandardOutput = true,
                    UseShellExecute        = false
                };

                psi.ArgumentList.Add("unmount");
                psi.ArgumentList.Add("-b");
                psi.ArgumentList.Add(entry.Source);
                psi.ArgumentList.Add("--no-user-interaction");

                using Process process = Process.Start(psi);

                if(process is not null)
                {
                    process.StandardOutput.ReadToEnd();
                    udisksError = process.StandardError.ReadToEnd().Trim();
                    process.WaitForExit();

                    if(process.ExitCode == 0) return true;
                }
            }
            catch(Exception ex)
            {
                SentrySdk.CaptureException(ex);
                udisksError = ex.Message;
            }
        }

        if(Extern.umount2(entry.MountPoint, 0) == 0) return true;

        error = Marshal.GetLastPInvokeErrorMessage();

        if(!string.IsNullOrEmpty(udisksError)) error = udisksError + "; " + error;

        return false;
    }

    /// <summary>Gets the kernel name of the whole disk that contains the specified device</summary>
    /// <param name="devicePath">Device path</param>
    /// <returns>Kernel name, or <c>null</c> if it is not a block device</returns>
    static string GetWholeDiskName(string devicePath)
    {
        string resolved = devicePath;

        if(File.Exists(devicePath))
        {
            FileSystemInfo target = File.ResolveLinkTarget(devicePath, true);

            if(target is not null) resolved = target.FullName;
        }

        string name = Path.GetFileName(resolved);

        if(name.StartsWith("sg", StringComparison.Ordinal))
        {
            string blockDir = "/sys/class/scsi_generic/" + name + "/device/block";

            if(!Directory.Exists(blockDir)) return null;

            string[] blocks = Directory.GetFileSystemEntries(blockDir);

            if(blocks.Length == 0) return null;

            name = Path.GetFileName(blocks[0]);
        }

        if(!Directory.Exists(SYS_BLOCK + name)) return null;

        if(!File.Exists(SYS_BLOCK + name + "/partition")) return name;

        // A partition's sysfs directory is inside its disk's directory
        DirectoryInfo partDir = new DirectoryInfo(SYS_BLOCK + name).ResolveLinkTarget(true) as DirectoryInfo;

        return partDir?.Parent?.Name;
    }

    /// <summary>Gets the kernel name of a device path, following symbolic links (e.g. /dev/mapper/*)</summary>
    /// <param name="path">Device path</param>
    /// <returns>Kernel name, or <c>null</c> if it is not a path</returns>
    static string GetKernelName(string path)
    {
        if(!path.StartsWith('/')) return null;

        try
        {
            FileSystemInfo target = File.ResolveLinkTarget(path, true);

            return Path.GetFileName(target?.FullName ?? path);
        }
        catch(Exception ex)
        {
            SentrySdk.CaptureException(ex);

            return Path.GetFileName(path);
        }
    }

    /// <summary>Adds the major:minor numbers and kernel names of a block device, its partitions and its holders</summary>
    /// <param name="name">Kernel name of the block device</param>
    /// <param name="devNumbers">Set where to add the numbers</param>
    /// <param name="devNames">Set where to add the kernel names</param>
    /// <param name="depth">Recursion depth, to protect against loops</param>
    static void CollectDevices(string name, HashSet<string> devNumbers, HashSet<string> devNames, int depth)
    {
        if(depth > 8) return;

        string dir = SYS_BLOCK + name;

        if(!Directory.Exists(dir) || !devNames.Add(name)) return;

        if(File.Exists(dir + "/dev")) devNumbers.Add(File.ReadAllText(dir + "/dev").Trim());

        foreach(string sub in Directory.GetDirectories(dir).Where(static sub => File.Exists(sub + "/partition")))
            CollectDevices(Path.GetFileName(sub), devNumbers, devNames, depth + 1);

        if(!Directory.Exists(dir + "/holders")) return;

        foreach(string holder in Directory.GetFileSystemEntries(dir + "/holders"))
            CollectDevices(Path.GetFileName(holder), devNumbers, devNames, depth + 1);
    }

    /// <summary>Decodes the octal escapes (e.g. <c>\040</c> for space) used in /proc/self/mountinfo</summary>
    /// <param name="value">Escaped value</param>
    /// <returns>Decoded value</returns>
    static string Unescape(string value)
    {
        if(!value.Contains('\\')) return value;

        var sb = new StringBuilder(value.Length);

        for(int i = 0; i < value.Length; i++)
        {
            if(value[i] == '\\' &&
               i + 3 < value.Length &&
               value[i + 1] is >= '0' and <= '7' &&
               value[i + 2] is >= '0' and <= '7' &&
               value[i + 3] is >= '0' and <= '7')
            {
                sb.Append((char)((value[i + 1] - '0') * 64 + (value[i + 2] - '0') * 8 + (value[i + 3] - '0')));
                i += 3;

                continue;
            }

            sb.Append(value[i]);
        }

        return sb.ToString();
    }

    /// <summary>Finds an executable in the PATH</summary>
    /// <param name="executable">Executable name</param>
    /// <returns>Full path to the executable, or <c>null</c> if not found</returns>
    static string FindInPath(string executable)
    {
        string path = Environment.GetEnvironmentVariable("PATH");

        if(string.IsNullOrEmpty(path)) return null;

        return path.Split(':', StringSplitOptions.RemoveEmptyEntries)
                   .Select(dir => Path.Combine(dir, executable))
                   .FirstOrDefault(File.Exists);
    }
}