// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : IBitstreamDecoder.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Defines the interface of decoders of the sectors of floppy bitstreams.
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


using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;

namespace Aaru.CommonTypes.Interfaces;

/// <summary>
///     Decodes the sectors of a floppy track from its bitstream, into what <see cref="IWritableFloppyImage" /> takes: the
///     track, its sectors in physical order with their ID fields, bit offsets, flags and status, and their data.
/// </summary>
public interface IBitstreamDecoder
{
    /// <summary>Encodings the decoder reads</summary>
    FloppyEncoding[] Encodings { get; }

    /// <summary>Decodes a track</summary>
    /// <param name="info">Description of the bitstream</param>
    /// <param name="bits">Cells, most significant bit first, from the index</param>
    /// <param name="indexOffsets">Index offsets: the index first, then the sector holes of hard-sectored media</param>
    /// <param name="weakMask">Weak mask, or <c>null</c></param>
    /// <param name="track">The track</param>
    /// <param name="sectors">Its sectors, in physical order; offsets and lengths are into <paramref name="data" /></param>
    /// <param name="data">Data of the sectors</param>
    /// <returns>Error number; <see cref="ErrorNumber.NoData" /> if the track has nothing this decoder reads</returns>
    ErrorNumber Decode(BitstreamInfo info, byte[] bits, uint[] indexOffsets, byte[] weakMask,
                       out FloppyTrackInfo track, out FloppySectorInfo[] sectors, out byte[] data);
}