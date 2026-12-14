// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Properties.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains properties for 86Box floppy images (86F).
//
// --[ License ] --------------------------------------------------------------
//
//     Permission is hereby granted, free of charge, to any person obtaining a
//     copy of this software and associated documentation files (the
//     "Software"), to deal in the Software without restriction, including
//     without limitation the rights to use, copy, modify, merge, publish,
//     distribute, sublicense, and/or sell copies of the Software, and to
//     permit persons to whom the Software is furnished to do so, subject to
//     the following conditions:
//
//     The above copyright notice and this permission notice shall be included
//     in all copies or substantial portions of the Software.
//
//     THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS
//     OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF
//     MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT.
//     IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY
//     CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT,
//     TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE
//     SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Aaru.CommonTypes;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;

namespace Aaru.Images;

[SuppressMessage("ReSharper", "UnusedType.Global")]
public sealed partial class D86F
{
#region IWritableBitstreamImage Members

    /// <inheritdoc />

    // ReSharper disable once ConvertToAutoProperty
    public ImageInfo Info => _imageInfo;

    /// <inheritdoc />
    public string Name => Localization.D86F_Name;

    /// <inheritdoc />
    public Guid Id => new("8925F009-2199-4A28-A2F0-C7E71D60FC62");

    /// <inheritdoc />
    public string Author => Authors.NataliaPortillo;

    /// <inheritdoc />
    public string Format => "86F";

    /// <inheritdoc />
    public List<DumpHardware> DumpHardware => null;

    /// <inheritdoc />
    public Metadata AaruMetadata => null;

    /// <inheritdoc />
    public IEnumerable<string> KnownExtensions => [".86f"];

    /// <inheritdoc />
    public IEnumerable<MediaTagType> SupportedMediaTags => [];

    /// <inheritdoc />
    public IEnumerable<MediaType> SupportedMediaTypes =>
    [
        // IBM PC/DOS formats - 5.25"
        MediaType.DOS_525_SS_DD_8, MediaType.DOS_525_SS_DD_9, MediaType.DOS_525_DS_DD_8, MediaType.DOS_525_DS_DD_9,
        MediaType.DOS_525_HD,

        // IBM PC/DOS formats - 3.5"
        MediaType.DOS_35_SS_DD_8, MediaType.DOS_35_SS_DD_9, MediaType.DOS_35_DS_DD_8, MediaType.DOS_35_DS_DD_9,
        MediaType.DOS_35_HD, MediaType.DOS_35_ED,

        // Microsoft and other PC formats
        MediaType.DMF, MediaType.DMF_82, MediaType.XDF_525, MediaType.XDF_35, MediaType.FDFORMAT_525_DD,
        MediaType.FDFORMAT_525_HD, MediaType.FDFORMAT_35_DD, MediaType.FDFORMAT_35_HD,

        // NEC formats
        MediaType.NEC_525_SS, MediaType.NEC_525_DS, MediaType.NEC_525_HD, MediaType.NEC_35_HD_8,
        MediaType.NEC_35_HD_15, MediaType.NEC_35_TD,

        // Atari ST and Amiga formats
        MediaType.ATARI_35_SS_DD, MediaType.ATARI_35_DS_DD, MediaType.ATARI_35_SS_DD_11, MediaType.ATARI_35_DS_DD_11,
        MediaType.CBM_AMIGA_35_DD, MediaType.CBM_AMIGA_35_HD,

        // Other formats
        MediaType.ACORN_35_DS_DD, MediaType.ACORN_35_DS_HD, MediaType.Apricot_35,

        // Unknown/fallback
        MediaType.Unknown
    ];

    /// <inheritdoc />
    public IEnumerable<(string name, Type type, string description, object @default)> SupportedOptions => [];

    /// <inheritdoc />
    public IEnumerable<SectorTagType> SupportedSectorTags => [];

    /// <inheritdoc />
    public BitstreamImageCapabilities BitstreamCapabilities =>
        BitstreamImageCapabilities.CanStoreWeakMasks | BitstreamImageCapabilities.CanStoreCellTimes;

    /// <inheritdoc />
    public bool IsWriting { get; private set; }

    /// <inheritdoc />
    public string ErrorMessage { get; private set; }

#endregion
}