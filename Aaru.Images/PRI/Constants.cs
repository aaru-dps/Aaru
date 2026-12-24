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
//     Contains constants for PCE raw bitstream images (PRI).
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

namespace Aaru.Images;

public sealed partial class PRI
{
    /// <summary>ID of the header chunk, "PRI "</summary>
    const uint CHUNK_PRI = 0x50524920;
    /// <summary>ID of the weak bits chunk of older images, same as WEAK</summary>
    const uint CHUNK_FUZZ = 0x46555A5A;
    /// <summary>ID of the cell rate changes chunk</summary>
    const uint CHUNK_BCLK = 0x42434C4B;

    /// <summary>The only version of the format</summary>
    const ushort VERSION = 0;

    /// <summary>Picoseconds in a second, to turn cell rates into cell times</summary>
    const ulong PICOSECONDS_PER_SECOND = 1000000000000;

    /// <summary>A cell rate change gives the new rate in 65536ths of the track's</summary>
    const ulong CLOCK_UNIT = 65536;
}