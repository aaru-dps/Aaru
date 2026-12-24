// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Structs.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains structures for PCE flux images (PFI).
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

using System.Collections.Generic;

namespace Aaru.Images;

public sealed partial class Pfi
{
    /// <summary>The capture of a track: where its flux is in the image, its index pulses and clock</summary>
    sealed class Capture
    {
        /// <summary>Data of the DATA chunks of the track, in order: offset in the image and size</summary>
        public readonly List<(long offset, int size)> Chunks = [];
        /// <summary>Positions of the index pulses, in ticks from the start of the capture</summary>
        public readonly List<uint> Index = [];
        /// <summary>Clock rate, in Hz</summary>
        public uint Clock;
    }

    /// <summary>A capture given to write</summary>
    struct CaptureToWrite
    {
        /// <summary>Clock rate, in Hz</summary>
        public uint Clock;
        /// <summary>Positions of the index pulses, in ticks from the start of the capture</summary>
        public uint[] Index;
        /// <summary>Ticks between transitions</summary>
        public uint[] Flux;
    }
}