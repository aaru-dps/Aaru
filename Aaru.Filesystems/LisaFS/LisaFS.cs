// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : LisaFS.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Apple Lisa filesystem plugin.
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
using System.Text;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;

namespace Aaru.Filesystems;

// All information by Natalia Portillo
// Variable names from Lisa API
/// <inheritdoc />
/// <summary>Implements the Apple Lisa File System</summary>
public sealed partial class LisaFS : IReadOnlyFilesystem
{
    const string MODULE_NAME = "LisaFS plugin";
    bool         _debug;
    IMediaImage  _device;
    int          _devTagSize;
    Encoding     _encoding;
    MDDF         _mddf;
    bool         _mounted;
    bool         _interleaved;
    SRecord[]    _srecords;
    SectorTagType _tagType;
    Dictionary<ulong, ulong> _twiggyBadBlockMap;
    ulong        _volumePrefix;

    /// <summary>
    ///     Sector tag types an image may report the Lisa tags as, in order of preference: images that report every Lisa
    ///     tag as a Sony tag, whatever its format, report no other
    /// </summary>
    static readonly SectorTagType[] _lisaTagTypes =
    [
        SectorTagType.AppleWidgetTag, SectorTagType.AppleProfileTag, SectorTagType.PriamDataTowerTag,
        SectorTagType.AppleSonyTag
    ];

    /// <summary>Gets the type the image reports the Lisa sector tags as.</summary>
    /// <remarks>
    ///     Some images report all Lisa tags as Sony tags whatever their size, others as ProFile, Widget or Priam tags in
    ///     their own format.
    /// </remarks>
    /// <param name="image">Media image.</param>
    /// <param name="tagType">Sector tag type the image reports the tags as.</param>
    /// <returns><c>true</c> if the image has Lisa sector tags, <c>false</c> otherwise.</returns>
    static bool TryGetTagType(IMediaImage image, out SectorTagType tagType)
    {
        tagType = SectorTagType.AppleSonyTag;

        if(image.Info.ReadableSectorTags is null) return false;

        foreach(SectorTagType type in _lisaTagTypes)
        {
            if(!image.Info.ReadableSectorTags.Contains(type)) continue;

            tagType = type;

            return true;
        }

        return false;
    }

    static Dictionary<string, string> GetDefaultOptions() => new()
    {
        {
            "debug", false.ToString()
        }
    };

#region IReadOnlyFilesystem Members

    /// <inheritdoc />
    public string Name => "Apple Lisa File System";

    /// <inheritdoc />
    public FileSystem Metadata { get; private set; }

    /// <inheritdoc />
    public Guid Id => new("7E6034D1-D823-4248-A54D-239742B28391");

    /// <inheritdoc />
    public string Author => Authors.NataliaPortillo;

    // TODO: Implement Lisa 7/7 namespace (needs decoding {!CATALOG} file)
    /// <inheritdoc />
    public IEnumerable<(string name, Type type, string description)> SupportedOptions => [];

    /// <inheritdoc />
    public Dictionary<string, string> Namespaces => new()
    {
        {
            "workshop", "Filenames as shown by the Lisa Pascal Workshop (default)"
        },
        {
            "office", "Filenames as shown by the Lisa Office System (not yet implemented)"
        }
    };

#endregion

#region Caches

    /// <summary>Caches Extents Files</summary>
    Dictionary<short, ExtentFile> _extentCache;
    /// <summary>Caches system files</summary>
    Dictionary<short, byte[]> _systemFileCache;
    /// <summary>Caches user files files</summary>
    Dictionary<short, byte[]> _fileCache;
    /// <summary>Caches catalogs</summary>
    List<CatalogEntry> _catalogCache;
    /// <summary>Caches file size</summary>
    Dictionary<short, int> _fileSizeCache;
    /// <summary>Lists Extents Files already printed in debug mode to not repeat them</summary>
    List<short> _printedExtents;
    /// <summary>Caches the creation times for subdirectories as to not have to traverse the Catalog File on each stat</summary>
    Dictionary<short, DateTime> _directoryDtcCache;

#endregion Caches
}
