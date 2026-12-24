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
//     Contains properties for Applesauce WOZ and MOOF bitstream images.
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
public abstract partial class ApplesauceBitstreamImage
{
    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IBaseImage.Info" />
    // ReSharper disable once ConvertToAutoProperty
    public ImageInfo Info => _imageInfo;

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IBaseImage.Name" />
    public abstract string Name { get; }

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IBaseImage.Id" />
    public abstract Guid Id { get; }

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IBaseImage.Author" />
    public string Author => Authors.NataliaPortillo;

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IBaseImage.Format" />
    public abstract string Format { get; }

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IBaseImage.DumpHardware" />
    public List<DumpHardware> DumpHardware => null;

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IBaseImage.AaruMetadata" />
    public Metadata AaruMetadata => _metadata;

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IBaseWritableImage.KnownExtensions" />
    public abstract IEnumerable<string> KnownExtensions { get; }

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IBaseWritableImage.SupportedMediaTags" />
    public IEnumerable<MediaTagType> SupportedMediaTags => [];

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IBaseWritableImage.SupportedMediaTypes" />
    public abstract IEnumerable<MediaType> SupportedMediaTypes { get; }

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IBaseWritableImage.SupportedOptions" />
    public IEnumerable<(string name, Type type, string description, object @default)> SupportedOptions => [];

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IBaseWritableImage.SupportedSectorTags" />
    public IEnumerable<SectorTagType> SupportedSectorTags => [];

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IWritableBitstreamImage.BitstreamCapabilities" />
    /// <remarks>
    ///     Tracks need not start at the index: images of unsynchronised disks do not say where it was. WOZ also keeps
    ///     quarter tracks of 5.25" disks and where to start writing each track back.
    /// </remarks>
    public BitstreamImageCapabilities BitstreamCapabilities => Family == ApplesauceFamily.Woz
                                                                   ? BitstreamImageCapabilities.CanStoreSubTracks   |
                                                                     BitstreamImageCapabilities.CanStoreWriteSplice |
                                                                     BitstreamImageCapabilities
                                                                        .CanStoreTracksWithoutIndex
                                                                   : BitstreamImageCapabilities
                                                                      .CanStoreTracksWithoutIndex;

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IBaseWritableImage.IsWriting" />
    public bool IsWriting { get; private set; }

    /// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IBaseWritableImage.ErrorMessage" />
    public string ErrorMessage { get; private set; }
}