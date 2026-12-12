// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : IWritableBitstreamImage.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Defines the interface to be implemented by writable images that store bitstreams.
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
using Aaru.Localization;


using System.Diagnostics.CodeAnalysis;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;

namespace Aaru.CommonTypes.Interfaces;

/// <inheritdoc cref="IWritableImage" />
/// <summary>Abstract class to implement bitstream writing plugins.</summary>
[SuppressMessage("ReSharper", "UnusedMember.Global")]
[SuppressMessage("ReSharper", "UnusedParameter.Global")]
[SuppressMessage("ReSharper", "UnusedMethodReturnValue.Global")]
public interface IWritableBitstreamImage : IBitstreamImage, IBaseWritableImage
{
    /// <summary>What the format can store of a bitstream besides its cells, so a conversion can tell what it loses</summary>
    BitstreamImageCapabilities BitstreamCapabilities { get; }

    /// <summary>
    ///     Writes the bitstream of a track, replacing any the image has for the same head, track and sub-track.
    /// </summary>
    /// <returns>
    ///     Error number. A format that cannot store the bitstream (too long, an encoding it does not have…) returns
    ///     <see cref="ErrorNumber.NotSupported" /> and writes nothing.
    /// </returns>
    /// <param name="info">
    ///     Description of the bitstream. Its counts are ignored: the lengths of the arrays given are used, and
    ///     <see cref="BitstreamFlags.HasWeakMask" /> is set by whether <paramref name="weakMask" /> is given.
    /// </param>
    /// <param name="bits">The cells, ceil(BitLength / 8) bytes, most significant bit first</param>
    /// <param name="indexOffsets">Index offsets in cells, increasing, or null for none</param>
    /// <param name="weakMask">Weak mask, one bit per cell, or null</param>
    /// <param name="cellTimes">Cell time runs by increasing first cell, or null</param>
    /// <param name="sources">Sources, or null</param>
    /// <param name="provenance">How the bitstream was made, as a JSON object, or null</param>
    ErrorNumber WriteBitstream(BitstreamInfo info, byte[] bits, uint[] indexOffsets, byte[] weakMask,
                               BitstreamCellRun[] cellTimes, BitstreamSource[] sources, string provenance);
}