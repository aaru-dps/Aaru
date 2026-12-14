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
//     Contains enumerations for MAME floppy images (MFI).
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

using System.Diagnostics.CodeAnalysis;

namespace Aaru.Images;

[SuppressMessage("ReSharper", "UnusedType.Global")]
public sealed partial class MFI
{
#region Nested type: CellType

    /// <summary>What a word of a track of the current format records at its position</summary>
    enum CellType : byte
    {
        /// <summary>A flux reversal</summary>
        Flux = 0,
        /// <summary>The start of a zone not magnetised, that reads as noise</summary>
        Neutral = 1,
        /// <summary>The start of a damaged zone, that reads as noise and cannot be written</summary>
        Damaged = 2,
        /// <summary>The end of a neutral or damaged zone</summary>
        End = 3
    }

#endregion

#region Nested type: OldCellType

    /// <summary>The level of a cell of a track of the old (MESS) format, that lasts the cell's length</summary>
    enum OldCellType : byte
    {
        /// <summary>Magnetised one way</summary>
        LevelA = 0,
        /// <summary>Magnetised the other way: a reversal where the level changes from A</summary>
        LevelB = 1,
        /// <summary>Not magnetised</summary>
        Neutral = 2,
        /// <summary>Damaged</summary>
        Damaged = 3
    }

#endregion

#region Nested type: FormFactor

    /// <summary>MAME's form factors, four ASCII characters read as a little-endian number</summary>
    enum FormFactor : uint
    {
        Unknown = 0,
        /// <summary>"3   ", 3 inch</summary>
        Inch3 = 0x20202033,
        /// <summary>"35  ", 3.5 inch</summary>
        Inch35 = 0x20203533,
        /// <summary>"525 ", 5.25 inch</summary>
        Inch525 = 0x20353235,
        /// <summary>"8   ", 8 inch</summary>
        Inch8 = 0x20202038,
        /// <summary>"TWIG", Apple Twiggy</summary>
        Twiggy = 0x47495754
    }

#endregion

#region Nested type: MediaTypeCode

    /// <summary>The form factor and variant to write, from the media type</summary>
    struct MediaTypeCode
    {
        public FormFactor FormFactor;
        public uint       Variant;
    }

#endregion
}