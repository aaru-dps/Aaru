// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : CellCode.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Describes the run lengths an encoding allows, for the recovery decoders.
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
using System.Linq;

namespace Aaru.Flux.Recovery;

/// <summary>
///     What the recovery decoders need to know of an encoding: the cells an interval between two transitions may span,
///     and the ones that are rare but real, as at write splices and in protections
/// </summary>
/// <param name="Classes">Run lengths of the code, in cells</param>
/// <param name="Violations">Run lengths outside the code that tracks still have, tried with a penalty</param>
public sealed record CellCode(int[] Classes, int[] Violations)
{
    /// <summary>MFM: 2, 3 or 4 cells between transitions</summary>
    public static readonly CellCode Mfm = new([2, 3, 4], [1, 5, 6]);

    /// <summary>FM: 1 or 2 cells</summary>
    public static readonly CellCode Fm = new([1, 2], [3]);

    /// <summary>GCR with at most two zeros in a row: 1, 2 or 3 cells</summary>
    public static readonly CellCode Gcr = new([1, 2, 3], [4]);

    /// <summary>Shortest run of the code</summary>
    public int Shortest => Classes.Min();

    /// <summary>Longest run of the code</summary>
    public int Longest => Classes.Max();

    /// <summary>Index of the class of a run, the nearest one for runs outside the code</summary>
    public int ClassOf(int cells) => Array.IndexOf(Classes, Math.Clamp(cells, Shortest, Longest)) is var i && i >= 0
                                         ? i
                                         : Array.IndexOf(Classes, Classes.OrderBy(c => Math.Abs(c - cells)).First());

    /// <summary>The code of an encoding family</summary>
    public static CellCode For(EncodingFamily family) => family switch
                                                         {
                                                             EncodingFamily.Fm  => Fm,
                                                             EncodingFamily.Gcr => Gcr,
                                                             _                  => Mfm
                                                         };
}