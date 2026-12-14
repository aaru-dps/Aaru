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
//     Contains constants for DiscFerret flux images.
//
// --[ License ] --------------------------------------------------------------
//
//     This library is free software; you can redistribute it and/or modify
//     it under the terms of the GNU Lesser General Public License as
//     published by the Free Software Foundation; either version 2.1 of the
//     License, or (at your option) any later version.
//
//     This library is distributed in the hope that it will be useful, but
//     WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU
//     Lesser General Public License for more details.
//
//     You should have received a copy of the GNU Lesser General Public
//     License along with this library; if not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

namespace Aaru.Images;

public sealed partial class DiscFerret
{
    /// <summary>"DFER"</summary>
    const uint DFI_MAGIC = 0x52454644;
    /// <summary>"DFE2"</summary>
    const uint DFI_MAGIC2 = 0x32454644;

    /// <summary>Size of a block header</summary>
    const int BLOCK_HEADER_SIZE = 10;

    /// <summary>Highest cylinder a block may have for the file to be taken as a DiscFerret image</summary>
    const ushort MAX_CYLINDER = 255;

    /// <summary>Highest head a block may have for the file to be taken as a DiscFerret image</summary>
    const ushort MAX_HEAD = 15;

    /// <summary>Value of the lower 7 bits of a byte that only carries 127 ticks over, in a DFE2 image</summary>
    const byte DFE2_CARRY = 0x7F;

    /// <summary>Bit of a byte telling an index pulse, in a DFE2 image</summary>
    const byte DFE2_INDEX = 0x80;

    /// <summary>Ticks a byte whose lower 7 bits are zero carries over, in a DFER image</summary>
    const uint DFER_CARRY = 127;

    /// <summary>
    ///     Sample clocks a DiscFerret acquires at, in hertz. The image does not say which one it was captured at, so it
    ///     is inferred from the rotation period
    /// </summary>
    static readonly ulong[] _sampleClocks = [25000000, 50000000, 100000000];

    /// <summary>Rotation speeds floppy drives spin at, in revolutions per minute</summary>
    static readonly double[] _driveSpeeds = [300, 360];

    /// <summary>Clock taken when no rotation period can be measured, in hertz: the DiscFerret's highest</summary>
    const ulong DEFAULT_SAMPLE_CLOCK = 100000000;

    /// <summary>Picoseconds in a second</summary>
    const ulong PICOSECONDS_PER_SECOND = 1000000000000;

    /// <summary>
    ///     Most a distance between index pulses, or between the capture's ends and an index pulse, may be from a whole
    ///     number of revolutions, as a fraction of one, to be taken as such
    /// </summary>
    const double REVOLUTION_TOLERANCE = 0.03;
}