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
//     Identifies FluxEngine flux files.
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

public sealed partial class FluxEngine
{
#region IFluxImage Members

    /// <inheritdoc />
    public bool Identify(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();

        if(stream.Length < 16) return false;

        byte[] start = new byte[16];
        stream.Position = 0;
        stream.EnsureRead(start, 0, 16);

        // FL2: FluxEngine writes the magic field first, then the version, 1 or 2
        if(start.AsSpan(0, _fl2Start.Length).SequenceEqual(_fl2Start))
            return start[_fl2Start.Length] is 1 or (byte)FL2_VERSION;

        if(!start.AsSpan().SequenceEqual(_sqliteMagic)) return false;

        // Any SQLite database starts the same: a FluxEngine one has a table of flux by track and side
        try
        {
            return FindFluxTable(SqliteReader.Open(stream)?.Schema()) is not null;
        }
        catch(Exception)
        {
            return false;
        }
    }

#endregion
}