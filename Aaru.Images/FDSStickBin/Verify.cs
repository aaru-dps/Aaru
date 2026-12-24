// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Verify.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Verifies FDSStick controller byte dumps of Famicom Disk System disks.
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

using System.Collections.Generic;

namespace Aaru.Images;

public sealed partial class FdsStickBin
{
#region IVerifiableSectorsImage Members

    /// <inheritdoc />
    public bool? VerifySector(ulong sectorAddress) =>
        _sectorChecksums.TryGetValue(sectorAddress, out bool? status) ? status : null;

    /// <inheritdoc />
    public bool? VerifySectors(ulong           sectorAddress, uint length, out List<ulong> failingLbas,
                               out List<ulong> unknownLbas)
    {
        failingLbas = [];
        unknownLbas = [];

        for(ulong i = sectorAddress; i < sectorAddress + length; i++)
        {
            switch(VerifySector(i))
            {
                case false:
                    failingLbas.Add(i);

                    break;
                case null:
                    unknownLbas.Add(i);

                    break;
            }
        }

        if(failingLbas.Count > 0) return false;

        return unknownLbas.Count > 0 ? null : true;
    }

#endregion
}