// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Constants.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains constants for HxC Floppy Emulator (HFE) images.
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

public sealed partial class HFE
{
    const int BLOCK_SIZE = 512;
    /// <summary>Bytes of one side in each block of a track</summary>
    const int SIDE_CHUNK = 256;
    /// <summary>Format revision of version 1, and of version 3 under its own signature</summary>
    const byte REVISION_1 = 0;
    /// <summary>
    ///     Format revision of version 2, HxC's "HFE Rev 2": the layout of version 1 under the same signature
    /// </summary>
    const byte REVISION_2 = 1;
    /// <summary>
    ///     Most bytes of one side of a track: the track length is 16 bits and counts both sides, and HxC's writer
    ///     limits each side to this
    /// </summary>
    const int MAX_SIDE_LENGTH = 0x7FFF;
    /// <summary>Cell time in picoseconds for a bit rate of 1 kbit/s: cells run at twice the bit rate</summary>
    const ulong PICOSECONDS_PER_KBPS_CELL = 500_000_000;

    /// <summary>
    ///     Clock of HxC's floppy emulator, in Hz: the argument of a version 3 bit rate opcode divides it into the
    ///     cells of a track
    /// </summary>
    const ulong EMULATOR_CLOCK = 36_000_000;

    /// <summary>
    ///     Version 3 opcodes, in the order of the cells (bits reversed from the file): a byte whose first four cells
    ///     are all set, which no valid MFM byte at a byte boundary of the track starts with
    /// </summary>
    const byte OPCODE_MASK = 0xF0;
    /// <summary>Does nothing; pads tracks</summary>
    const byte NOP_OPCODE = 0xF0;
    /// <summary>The index pulse starts at the next cell</summary>
    const byte SETINDEX_OPCODE = 0xF1;
    /// <summary>The next byte divides <see cref="EMULATOR_CLOCK" /> into the cells that follow</summary>
    const byte SETBITRATE_OPCODE = 0xF2;
    /// <summary>The next byte, 1 to 7, is how many of the first cells of the byte after it are left out</summary>
    const byte SKIPBITS_OPCODE = 0xF3;
    /// <summary>Eight cells, or those a skip leaves, of random flux: weak bits</summary>
    const byte RAND_OPCODE = 0xF4;

    static readonly byte[] _signature   = "HXCPICFE"u8.ToArray();
    static readonly byte[] _signatureV3 = "HXCHFEV3"u8.ToArray();
}