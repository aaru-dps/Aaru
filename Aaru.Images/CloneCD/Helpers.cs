// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Helpers.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains helpers for CloneCD disc images.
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
using Aaru.CommonTypes.Structs;

namespace Aaru.Images;

public sealed partial class CloneCd
{
    static ulong GetLba(int minute, int second, int frame) => (ulong)(minute * 60 * 75 + second * 75 + frame - 150);

    static long MsfToLba((byte minute, byte second, byte frame) msf) =>
        msf.minute * 60 * 75 + msf.second * 75 + msf.frame - 150;

    /// <summary>Gets the sector where index 1 of a track starts</summary>
    /// <param name="track">Track</param>
    /// <returns>Sector where index 1 starts</returns>
    static ulong TrackIndex1(Track track)
    {
        if(track.Indexes?.TryGetValue(1, out int index1) == true && index1 >= 0 &&
           (ulong)index1 >= track.StartSector && (ulong)index1 <= track.EndSector)
            return (ulong)index1;

        return track.StartSector + track.Pregap;
    }

    /// <summary>
    ///     Skips the leading sectors of a write that fall in a pregap that CloneCD does not store, that of the first
    ///     track of each session after the first
    /// </summary>
    /// <param name="sectorAddress">First sector to write, moved past the skipped sectors</param>
    /// <param name="length">Sectors to write, reduced by the skipped sectors</param>
    /// <param name="skipped">How many sectors were skipped</param>
    /// <returns><c>true</c> if none of the sectors are stored in the image</returns>
    bool SkipUnstoredSectors(ref ulong sectorAddress, ref uint length, out uint skipped)
    {
        skipped = 0;

        if(_unstoredPregaps is null) return false;

        foreach((ulong start, ulong end) in _unstoredPregaps)
        {
            if(sectorAddress < start || sectorAddress > end) continue;

            skipped = (uint)Math.Min(length, end - sectorAddress + 1);

            sectorAddress += skipped;
            length        -= skipped;

            return length == 0;
        }

        return false;
    }
}