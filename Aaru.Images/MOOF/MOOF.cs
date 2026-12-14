// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : MOOF.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Manages Applesauce MOOF disk images.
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
/// <summary>Implements reading and writing Applesauce MOOF disk images</summary>
/// <remarks>
///     Macintosh 400 KiB and 800 KiB GCR disks, 1.44 MiB MFM disks and Lisa's Twiggy disks, by track and side, in the
///     chunks of WOZ 2: each track in 512-byte blocks, the bit timing of the disk, and tracks that may be stored as
///     flux.
/// </remarks>
[SuppressMessage("ReSharper", "UnusedType.Global")]
public sealed class Moof : ApplesauceBitstreamImage, IWritableBitstreamImage, IWritableFluxImage, IVerifiableImage
{
    /// <inheritdoc />
    protected override ApplesauceFamily Family => ApplesauceFamily.Moof;

    /// <inheritdoc />
    protected override string ModuleName => "MOOF plugin";

    /// <inheritdoc />
    public override string Name => Localization.Moof_Name;

    /// <inheritdoc />
    public override Guid Id => new("C1F6E3A8-27D4-4B9E-A0C5-5E8B19D2F763");

    /// <inheritdoc />
    public override string Format => "MOOF";

    /// <inheritdoc />
    public override IEnumerable<string> KnownExtensions => [".moof"];

    /// <inheritdoc />
    public override IEnumerable<MediaType> SupportedMediaTypes =>
    [
        MediaType.AppleSonySS, MediaType.AppleSonyDS, MediaType.DOS_35_HD, MediaType.AppleFileWare, MediaType.Unknown
    ];

    /// <inheritdoc />
    protected override bool IsMagic(ReadOnlySpan<byte> magic)
    {
        return magic.SequenceEqual("MOOF"u8);
    }
}