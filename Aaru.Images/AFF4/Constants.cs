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
//     Contains constants for AFF4 images.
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

public sealed partial class Aff4
{
    /// <summary>AFF4 standard 1.0 namespace</summary>
    const string NAMESPACE_AFF4 = "http://aff4.org/Schema#";
    /// <summary>Namespace used before the AFF4 standard</summary>
    const string NAMESPACE_AFF4_LEGACY = "http://afflib.org/2009/aff4#";
    /// <summary>Namespace of legacy symbolic streams repeating a byte</summary>
    const string NAMESPACE_SYMBOLIC_LEGACY = "http://afflib.org/2012/SymbolicStream#";
    const string RDF_TYPE = "http://www.w3.org/1999/02/22-rdf-syntax-ns#type";

    const string MEMBER_INFORMATION = "information.turtle";
    const string MEMBER_VERSION     = "version.txt";
    const string MEMBER_DESCRIPTION = "container.description";
    const string MEMBER_MAP         = "map";
    const string MEMBER_MAP_INDEX   = "idx";

    /// <summary>Size of the tile symbolic streams of unknown and unreadable data repeat their text in</summary>
    const int SYMBOLIC_TILE_SIZE = 1048576;
    const string UNKNOWN_DATA_TEXT    = "UNKNOWN";
    const string UNREADABLE_DATA_TEXT = "UNREADABLEDATA";

    const int MAX_CACHE_SIZE = 16777216;

    /// <summary>Size of a map entry: mapped offset, length, target offset and target index</summary>
    const int MAP_ENTRY_SIZE = 28;
    /// <summary>Size of an image stream index entry: offset and length</summary>
    const int INDEX_ENTRY_SIZE = 12;

    const uint ZIP_LOCAL_HEADER_SIGNATURE      = 0x04034B50;
    const uint ZIP_CENTRAL_HEADER_SIGNATURE    = 0x02014B50;
    const uint ZIP_END_SIGNATURE               = 0x06054B50;
    const uint ZIP64_END_SIGNATURE             = 0x06064B50;
    const uint ZIP64_END_LOCATOR_SIGNATURE     = 0x07064B50;
    const int  ZIP_END_SIZE                    = 22;
    const int  ZIP_CENTRAL_HEADER_SIZE         = 46;
    const int  ZIP_LOCAL_HEADER_SIZE           = 30;
    const int  ZIP64_END_LOCATOR_SIZE          = 20;
    const int  ZIP64_END_SIZE                  = 56;
    const int  ZIP_MAX_COMMENT_SIZE            = 65535;
    const ushort ZIP64_EXTRA_FIELD             = 0x0001;
    const ushort ZIP_METHOD_STORED             = 0;
    const ushort ZIP_METHOD_DEFLATE            = 8;
}