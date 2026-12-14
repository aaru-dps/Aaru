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
//     Contains constants for PCE flux images (PFI).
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

public sealed partial class Pfi
{
    /// <summary>ID of the header chunk, "PFI "</summary>
    const uint CHUNK_PFI = 0x50464920;
    /// <summary>ID of the index positions chunk</summary>
    const uint CHUNK_INDX = 0x494E4458;

    /// <summary>The only version of the format</summary>
    const uint VERSION = 0;

    /// <summary>Picoseconds in a second, to turn clock rates into resolutions</summary>
    const ulong PICOSECONDS_PER_SECOND = 1000000000000;

    /// <summary>
    ///     Clock rates of flux devices, preferred when writing to the rate a resolution in whole picoseconds rounds
    ///     back to: KryoFlux's sample clock and twice it, Greaseweazle F1 and F7
    /// </summary>
    static readonly uint[] _knownClocks = [24027428, 48054857, 72000000, 84000000];
}