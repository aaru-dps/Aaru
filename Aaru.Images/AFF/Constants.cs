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
//     Contains constants for Advanced Forensic Format (AFF) images.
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

namespace Aaru.Images;

public sealed partial class Aff
{
    /// <summary>File header, "AFF10\r\n\0"</summary>
    static readonly byte[] _fileMagic = "AFF10\r\n\0"u8.ToArray();
    /// <summary>Segment head magic, "AFF\0"</summary>
    static readonly byte[] _segmentHeadMagic = "AFF\0"u8.ToArray();
    /// <summary>Segment tail magic, "ATT\0"</summary>
    static readonly byte[] _segmentTailMagic = "ATT\0"u8.ToArray();

    /// <summary>Size of the segment head: magic, name length, data length and argument</summary>
    const int SEGMENT_HEAD_SIZE = 16;
    /// <summary>Size of the segment tail: magic and segment length</summary>
    const int SEGMENT_TAIL_SIZE = 8;
    /// <summary>Longest segment name AFFLIB accepts</summary>
    const int MAX_NAME_LENGTH = 64;

    /// <summary>Page data is compressed</summary>
    const uint PAGE_COMPRESSED = 0x0001;
    /// <summary>Mask for the page compression algorithm</summary>
    const uint PAGE_COMPRESSION_MASK = 0x00F0;
    const uint PAGE_COMPRESSION_ZLIB = 0x0000;
    const uint PAGE_COMPRESSION_LZMA = 0x0020;
    /// <summary>Page is all zeroes, data holds its length</summary>
    const uint PAGE_COMPRESSION_ZERO = 0x0030;

    /// <summary>Size of the header AFFLIB puts before LZMA data: properties and uncompressed size</summary>
    const int LZMA_HEADER_SIZE = 13;
    const int LZMA_PROPERTIES_SIZE = 5;

    const int MAX_CACHE_SIZE = 16777216;

    const string SEGMENT_PAGE_SIZE                = "pagesize";
    const string SEGMENT_PAGE_SIZE_OLD            = "segsize";
    const string SEGMENT_SECTOR_SIZE              = "sectorsize";
    const string SEGMENT_IMAGE_SIZE               = "imagesize";
    const string SEGMENT_BAD_FLAG                 = "badflag";
    const string SEGMENT_FILE_TYPE                = "aff_file_type";
    const string SEGMENT_RAW_EXTENSION            = "raw_image_file_extension";
    const string SEGMENT_PAGES_PER_RAW_FILE       = "pages_per_raw_image_file";
    const string SEGMENT_MD5                      = "md5";
    const string SEGMENT_SHA1                     = "sha1";
    const string SEGMENT_SHA256                   = "sha256";
    const string SEGMENT_CREATOR                  = "creator";
    const string SEGMENT_AFFLIB_VERSION           = "afflib_version";
    const string SEGMENT_ACQUISITION_DATE         = "acquisition_date";
    const string SEGMENT_ACQUISITION_NOTES        = "acquisition_notes";
    const string SEGMENT_CASE_NUMBER              = "case_num";
    const string SEGMENT_DEVICE_MANUFACTURER      = "device_manufacturer";
    const string SEGMENT_DEVICE_MODEL             = "device_model";
    const string SEGMENT_DEVICE_SERIAL            = "device_sn";
    const string SEGMENT_DEVICE_FIRMWARE          = "device_firmware";
    const string SEGMENT_CYLINDERS                = "cylinders";
    const string SEGMENT_HEADS                    = "heads";
    const string SEGMENT_SECTORS_PER_TRACK        = "sectors_per_track";
    const string SEGMENT_ENCRYPTION_KEY           = "affkey_aes256";
    const string SEGMENT_ENCRYPTION_KEY_PREFIX    = "affkey_evp";
    const string SEGMENT_ENCRYPTED_SUFFIX         = "/aes256";
    const string PAGE_PREFIX                      = "page";
    const string PAGE_PREFIX_OLD                  = "seg";
    const string FILE_TYPE_AFM                    = "AFM";
    const string DEFAULT_RAW_EXTENSION            = "000";
}