// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Structs.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains structures for Xbox 360 Secure Virtual Optical Disc (SVOD) images.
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

using System.Runtime.InteropServices;
using Aaru.CommonTypes.Attributes;

namespace Aaru.Images;

public sealed partial class Svod
{
#region Nested type: LicenseEntry

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)]
    [SwapEndian]
    partial struct LicenseEntry
    {
        public long LicenseId;
        public int  LicenseBits;
        public int  LicenseFlags;
    }

#endregion

#region Nested type: LocalizedString

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)]
    [SwapEndian]
    partial struct LocalizedString
    {
        /// <summary>UTF-16 big-endian string</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
        public byte[] Name;
    }

#endregion

#region Nested type: PackageMetadata

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)]
    [SwapEndian]
    partial struct PackageMetadata
    {
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
        public LicenseEntry[] Licensing;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 20)]
        public byte[] HeaderSha1Hash;
        public uint HeaderSize;
        public int  ContentType;
        public int  MetadataVersion;
        public long ContentSize;
        public int  MediaId;
        public int  Version;
        public int  BaseVersion;
        public int  TitleId;
        public byte Platform;
        public byte ExecutableType;
        public byte DiscNumber;
        public byte DiscInSet;
        public int  SaveGameId;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 5)]
        public byte[] ConsoleId;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
        public byte[] ProfileId;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 36)]
        public byte[] VolumeDescriptor;
        public int  DataFileCount;
        public long DataFileCombinedSize;
        public int  DescriptorType;
        public int  Reserved;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
        public byte[] SeriesId;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
        public byte[] SeasonId;
        public short SeasonNo;
        public short EpisodeNo;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 40)]
        public byte[] Padding;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 20)]
        public byte[] DeviceId;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 9)]
        public LocalizedString[] DisplayName;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 9)]
        public LocalizedString[] DisplayDescription;
        /// <summary>UTF-16 big-endian string</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 128)]
        public byte[] PublisherName;
        /// <summary>UTF-16 big-endian string</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 128)]
        public byte[] TitleName;
        public byte TransferFlags;
        public int  ThumbnailImageSize;
        public int  TitleThumbnailImageSize;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16384)]
        public byte[] ThumbnailImage;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16384)]
        public byte[] TitleThumbnailImage;
    }

#endregion

#region Nested type: Package

    /// <summary>Package header, console signed packages have the same size before the metadata</summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)]
    [SwapEndian]
    partial struct Package
    {
        public PackageMagic Magic;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
        public byte[] Signature;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 296)]
        public byte[] Padding;
        public PackageMetadata Metadata;
    }

#endregion

#region Nested type: VolumeDescriptor

    /// <summary>SVOD volume descriptor, its 24-bit fields have mixed endianness so it is decoded by hand</summary>
    struct VolumeDescriptor
    {
        public byte   Length;
        public byte   BlockCacheElementCount;
        public byte   WorkerThreadProcessor;
        public byte   WorkerThreadPriority;
        public byte[] TopHash;
        public byte   DeviceFeatures;
        /// <summary>
        ///     Data blocks stored, not counting the volume descriptor one in the enhanced GDF layout, big-endian 24-bit
        /// </summary>
        public uint DataBlockCount;
        /// <summary>
        ///     GDF block where the stored data starts, after the volume descriptor block in the enhanced GDF layout,
        ///     little-endian 24-bit
        /// </summary>
        public uint DataBlockOffset;
    }

#endregion
}