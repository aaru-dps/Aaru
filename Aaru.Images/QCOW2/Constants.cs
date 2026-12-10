// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Constants.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains constants for QEMU Copy-On-Write v2 disk images.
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

using System.Diagnostics.CodeAnalysis;

namespace Aaru.Images;

[SuppressMessage("ReSharper", "UnusedMember.Local")]
public sealed partial class Qcow2
{
    /// <summary>Magic number: 'Q', 'F', 'I', 0xFB</summary>
    const uint QCOW_MAGIC           = 0x514649FB;
    const uint QCOW_VERSION2        = 2;
    const uint QCOW_VERSION3        = 3;
    const uint QCOW_ENCRYPTION_NONE = 0;
    const uint QCOW_ENCRYPTION_AES  = 1;

    const ulong QCOW_FEATURE_DIRTY   = 0x01;
    const ulong QCOW_FEATURE_CORRUPT = 0x02;
    /// <summary>Compressed clusters use the algorithm in the header's compression type byte instead of zlib</summary>
    const ulong QCOW_FEATURE_COMPRESSION_TYPE = 0x08;
    const ulong QCOW_FEATURE_MASK             = 0xFFFFFFFFFFFFFFF4;

    /// <summary>Offset of the compression type byte, right after the version 3 header</summary>
    const uint QCOW_COMPRESSION_TYPE_OFFSET = 104;
    const byte QCOW_COMPRESSION_ZLIB         = 0;
    const byte QCOW_COMPRESSION_ZSTD         = 1;
    /// <summary>Magic number at the start of a zstd frame, little-endian</summary>
    const uint ZSTD_FRAME_MAGIC = 0xFD2FB528;

    const ulong QCOW_COMPAT_FEATURE_LAZY_REFCOUNTS = 0x01;
    const ulong QCOW_AUTO_CLEAR_FEATURE_BITMAP     = 0x01;

    const ulong QCOW_FLAGS_MASK = 0x3FFFFFFFFFFFFFFF;
    const ulong QCOW_COPIED     = 0x8000000000000000;
    const ulong QCOW_COMPRESSED = 0x4000000000000000;

    /// <summary>Host offset of a standard cluster, bits 9 to 55 of its descriptor</summary>
    const ulong QCOW_OFFSET_MASK = 0x00FFFFFFFFFFFE00;

    /// <summary>Bit 0 of a standard cluster descriptor, cluster reads as all zeros (v3)</summary>
    const ulong QCOW_ALL_ZEROS = 0x01;

    const uint  QCOW_HEADER_EXTENSION_END            = 0x00000000;
    const uint  QCOW_HEADER_EXTENSION_BACKING_FORMAT = 0xE2792ACA;
    const uint  QCOW_HEADER_EXTENSION_FEATURE_TABLE  = 0x6803F857;
    const uint  QCOW_HEADER_EXTENSION_BITMAPS        = 0x23852875;

    const int MAX_CACHE_SIZE     = 16777216;
    const int MAX_CACHED_SECTORS = MAX_CACHE_SIZE / 512;

    /// <summary>Size of a version 2 header, where its header extensions start</summary>
    const uint QCOW_VERSION2_HEADER_LENGTH = 72;
    /// <summary>Longest backing filename QEMU reads</summary>
    const ulong MAX_BACKING_FILENAME = 1023;
    /// <summary>Size of QEMU's backing format buffer, including the terminating NUL</summary>
    const uint MAX_BACKING_FORMAT = 16;
}