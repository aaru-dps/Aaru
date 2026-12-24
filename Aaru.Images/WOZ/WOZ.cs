// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : WOZ.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Manages Applesauce WOZ disk images.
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
using Aaru.CommonTypes.Interfaces;

namespace Aaru.Images;

/// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IWritableBitstreamImage" />
/// <summary>Implements reading and writing Applesauce WOZ disk images, versions 1.0, 2.0 and 2.1</summary>
/// <remarks>
///     Apple II disks: 5.25" ones by quarter track, 3.5" ones by track and side. Version 1 stores every track in 6656
///     bytes with its write splice; version 2 in 512-byte blocks, with the bit timing of the disk, and version 2.1 may
///     store tracks as flux. Images are always written as version 2.0, or 2.1 when they have flux tracks.
/// </remarks>
[SuppressMessage("ReSharper", "UnusedType.Global")]
public sealed class Woz : ApplesauceBitstreamImage, IWritableBitstreamImage, IWritableFluxImage, IVerifiableImage
{
    /// <inheritdoc />
    protected override ApplesauceFamily Family => ApplesauceFamily.Woz;

    /// <inheritdoc />
    protected override string ModuleName => "WOZ plugin";

    /// <inheritdoc />
    public override string Name => Localization.Woz_Name;

    /// <inheritdoc />
    public override Guid Id => new("6A3D0F2E-9B47-4C1A-8E55-2F0D7C3B9A41");

    /// <inheritdoc />
    public override string Format => "WOZ";

    /// <inheritdoc />
    public override IEnumerable<string> KnownExtensions => [".woz"];

    /// <inheritdoc />
    public override IEnumerable<MediaType> SupportedMediaTypes =>
    [
        MediaType.Apple32SS, MediaType.Apple33SS, MediaType.AppleSonySS, MediaType.AppleSonyDS, MediaType.Unknown
    ];

    /// <inheritdoc />
    protected override bool IsMagic(ReadOnlySpan<byte> magic)
    {
        return magic.SequenceEqual("WOZ1"u8) || magic.SequenceEqual("WOZ2"u8);
    }
}