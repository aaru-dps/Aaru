// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Enums.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Manages SPS Interchangeable Preservation Format (IPF) images.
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
using System.Diagnostics.CodeAnalysis;

namespace Aaru.Images;

[SuppressMessage("ReSharper", "UnusedType.Global")]
public sealed partial class IPF
{
#region Nested type: BlockEncoder

    /// <summary>How the cells of a block are made from its streams</summary>
    enum BlockEncoder : uint
    {
        /// <summary>Data bits MFM-encoded, two cells per bit</summary>
        Mfm = 1,
        /// <summary>Samples copied as cells</summary>
        Raw = 2
    }

#endregion

#region Nested type: BlockFlags

    /// <summary>Flags of a block descriptor, written by the SPS encoder only</summary>
    [Flags]
    enum BlockFlags : uint
    {
        None = 0,
        /// <summary>The block has a forward gap stream</summary>
        ForwardGap = 0x01,
        /// <summary>The block has a backward gap stream</summary>
        BackwardGap = 0x02,
        /// <summary>The sizes of the data stream are in bits, not bytes</summary>
        DataInBits = 0x04
    }

#endregion

#region Nested type: DataElement

    /// <summary>Elements of a data stream</summary>
    enum DataElement : byte
    {
        End = 0,
        /// <summary>Cells copied as they are, such as sync marks</summary>
        Mark = 1,
        /// <summary>Data bits, encoded</summary>
        Data = 2,
        /// <summary>Gap bytes inside a block, encoded</summary>
        Gap = 3,
        /// <summary>Cells of a raw block</summary>
        Raw = 4,
        /// <summary>Weak (fuzzy) bits, no sample</summary>
        Weak = 5
    }

#endregion

#region Nested type: DensityType

    /// <summary>Cell timing profile of a track</summary>
    enum DensityType : uint
    {
        /// <summary>Unformatted: no recorded signal</summary>
        Noise = 1,
        /// <summary>Cells sized evenly</summary>
        Automatic = 2,
        CopylockAmiga = 3,
        CopylockAmigaNew = 4,
        CopylockSt = 5,
        SpeedlockAmiga = 6,
        SpeedlockAmigaOld = 7,
        AdamBrierleyAmiga = 8,
        /// <summary>Adam Brierley, the profile taken from the gap value of the first block</summary>
        AdamBrierleyKeyAmiga = 9
    }

#endregion

#region Nested type: GapElement

    /// <summary>Elements of a gap stream</summary>
    enum GapElement : byte
    {
        End = 0,
        /// <summary>Length in data bits of the next sample</summary>
        Length = 1,
        /// <summary>A pattern of data bits</summary>
        Sample = 2
    }

#endregion

#region Nested type: Platform

    /// <summary>Platforms a disk is for</summary>
    enum Platform : uint
    {
        None = 0,
        Amiga = 1,
        AtariSt = 2,
        Pc = 3,
        AmstradCpc = 4,
        Spectrum = 5,
        SamCoupe = 6,
        Archimedes = 7,
        C64 = 8,
        Atari8Bit = 9
    }

#endregion
}