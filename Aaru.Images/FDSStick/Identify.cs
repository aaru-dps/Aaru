// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Identify.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Identifies FDSStick flux dumps of Famicom Disk System disks.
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

using System;
using System.IO;
using Aaru.CommonTypes.Interfaces;
using Aaru.Helpers;

namespace Aaru.Images;

public sealed partial class FdsStick
{
#region IFluxImage Members

    /// <inheritdoc />
    public bool Identify(IFilter imageFilter)
    {
        // Neither kind has a header: the name, the size and a block of the Famicom Disk System that checks tell them
        string extension = Path.GetExtension(imageFilter.Filename ?? "");

        if(!extension.Equals(".raw", StringComparison.OrdinalIgnoreCase) &&
           !extension.Equals(".raw03", StringComparison.OrdinalIgnoreCase))
            return false;

        Stream stream = imageFilter.GetDataForkStream();

        if(stream.Length is < MIN_SIDE_SIZE or > MAX_SIDE_SIZE) return false;

        byte[] side = new byte[stream.Length];
        stream.Seek(0, SeekOrigin.Begin);
        stream.EnsureRead(side, 0, side.Length);

        return Decode(side, extension.Equals(".raw03", StringComparison.OrdinalIgnoreCase)) is not null;
    }

#endregion

    /// <summary>The flux of a side's file, if it holds a Famicom Disk System side</summary>
    /// <param name="side">The file</param>
    /// <param name="packedOnly">Whether the file can only be a raw03 one</param>
    /// <returns>The flux, <c>null</c> if no block of the side checks in any of the kinds</returns>
    static SideCapture Decode(byte[] side, bool packedOnly)
    {
        // One interval a byte, at the clock the commonest interval suggests first: a side whose data is mostly of
        // one pattern can make another length the commonest
        if(!packedOnly)
        {
            double likely = FamicomDiskSide.DetectClock(side);

            foreach(double clock in new[]
                    {
                        likely,
                        likely == FamicomDiskSide.CLOCK_6MHZ ? FamicomDiskSide.CLOCK_9MHZ : FamicomDiskSide.CLOCK_6MHZ
                    })
            {
                double halfBit = FamicomDiskSide.HalfBitTicks(clock);
                byte[] classes = new byte[side.Length];

                for(int i = 0; i < side.Length; i++) classes[i] = FamicomDiskSide.Classify(side[i], halfBit);

                if(!FamicomDiskSide.HasValidBlock(FamicomDiskSide.Bits(classes))) continue;

                uint[] ticks = new uint[side.Length];

                for(int i = 0; i < side.Length; i++) ticks[i] = side[i];

                return new SideCapture
                {
                    Resolution = (ulong)Math.Round(1e12 / clock),
                    Ticks      = ticks
                };
            }
        }

        // Four classes a byte, the first in the high bits as the FDSStick sends them, or in the low ones
        foreach(bool highFirst in new[]
                {
                    true, false
                })
        {
            byte[] classes = FamicomDiskSide.UnpackRaw03(side, highFirst);

            if(!FamicomDiskSide.HasValidBlock(FamicomDiskSide.Bits(classes))) continue;

            // As the FDSStick would have sampled them
            double halfBit = FamicomDiskSide.HalfBitTicks(FamicomDiskSide.CLOCK_6MHZ);
            uint[] ticks   = new uint[classes.Length];

            for(int i = 0; i < classes.Length; i++)
            {
                int halves = classes[i] == FamicomDiskSide.OUT_OF_RANGE ? OUT_OF_RANGE_HALF_BITS : classes[i] + 2;
                ticks[i] = (uint)Math.Round(halves * halfBit);
            }

            return new SideCapture
            {
                Resolution = (ulong)Math.Round(1e12 / FamicomDiskSide.CLOCK_6MHZ),
                Ticks      = ticks
            };
        }

        return null;
    }
}