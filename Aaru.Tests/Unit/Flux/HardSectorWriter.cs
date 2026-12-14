// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : HardSectorWriter.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru unit testing.
//
// --[ License ] --------------------------------------------------------------
//
//     This program is free software: you can redistribute it and/or modify
//     it under the terms of the GNU General Public License as
//     published by the Free Software Foundation, either version 3 of the
//     License, or (at your option) any later version.
//
//     This program is distributed in the hope that it will be useful,
//     but WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//     GNU General Public License for more details.
//
//     You should have received a copy of the GNU General Public License
//     along with this program.  If not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;
using System.Collections.Generic;
using System.Linq;
using Aaru.Flux;

namespace Aaru.Tests.Unit.Flux;

/// <summary>
///     Builds hard-sectored tracks as a controller writes them: each sector starts a little after its hole with its
///     preamble, sync, bytes and check, and the rest of the sector is zeros. The index hole is half way between the
///     last sector hole and the first one, so a revolution starts half a sector before sector 0.
/// </summary>
internal sealed class HardSectorWriter(bool mfm)
{
    readonly List<bool> _cells = [];

    /// <summary>Cells written so far</summary>
    public int Count => _cells.Count;

    /// <summary>Writes a byte, most significant bit first: a clock cell and a data cell per bit</summary>
    public void Byte(byte value)
    {
        for(int i = 7; i >= 0; i--)
        {
            bool data  = (value >> i & 1) != 0;
            bool clock = !mfm || !data && !(_cells.Count > 0 && _cells[^1]);

            _cells.Add(clock);
            _cells.Add(data);
        }
    }

    /// <summary>Writes bytes</summary>
    public void Bytes(IEnumerable<byte> values)
    {
        foreach(byte b in values) Byte(b);
    }

    /// <summary>Writes zero bytes</summary>
    public void Zeros(int count)
    {
        for(int i = 0; i < count; i++) Byte(0);
    }

    /// <summary>Writes zero bits until the writer holds a number of cells</summary>
    public void PadTo(int cells)
    {
        while(_cells.Count < cells) Byte(0);

        _cells.RemoveRange(cells, _cells.Count - cells);
    }

    /// <summary>The cells written</summary>
    public IReadOnlyList<bool> Cells => _cells;

    /// <summary>
    ///     A track of sectors
    /// </summary>
    /// <param name="mfm">Whether the cells are MFM, FM if not</param>
    /// <param name="sectors">Sectors, and sector holes, a revolution has</param>
    /// <param name="sectorCells">Cells between two sector holes</param>
    /// <param name="write">Writes the sector of a number, from the cell after the hole's gap</param>
    /// <returns>
    ///     The cells of the revolution from the index hole, and the cell of each sector hole
    /// </returns>
    public static (bool[] cells, uint[] holes) Track(bool mfm, int sectors, int sectorCells,
                                                      Action<HardSectorWriter, int> write)
    {
        bool[] cells = new bool[sectors * sectorCells];
        uint[] holes = new uint[sectors];

        for(int s = 0; s < sectors; s++)
        {
            // The index hole is half a sector before the first sector hole
            int hole = sectorCells / 2 + s * sectorCells;

            holes[s] = (uint)(hole % cells.Length);

            HardSectorWriter writer = new(mfm);

            // The controller starts writing a short while after the hole
            writer.Zeros(1);
            write(writer, s);
            writer.PadTo(sectorCells - 1);

            for(int i = 0; i < writer.Cells.Count && i < sectorCells - 4; i++)
                cells[(hole + i) % cells.Length] = writer.Cells[i];
        }

        return (cells, holes.OrderBy(static h => h).ToArray());
    }

    /// <summary>Packs cells, most significant bit first</summary>
    public static byte[] Pack(bool[] cells)
    {
        byte[] bits = new byte[(cells.Length + 7) / 8];

        for(int i = 0; i < cells.Length; i++)
            if(cells[i]) bits[i / 8] |= (byte)(0x80 >> i % 8);

        return bits;
    }

    /// <summary>Flux of the revolution, with jitter on every transition</summary>
    public static Revolution Flux(bool[] cells, uint[] holes, double cellTime, int seed, double jitter = 0.03)
    {
        Random       random      = new(seed);
        List<double> transitions = [];

        for(int i = 0; i < cells.Length; i++)
        {
            if(!cells[i]) continue;

            double u1 = 1.0 - random.NextDouble();
            double u2 = random.NextDouble();

            transitions.Add((i + 0.5) * cellTime +
                            Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2) * jitter * cellTime);
        }

        return new Revolution
        {
            Transitions = transitions.ToArray(),
            Duration    = cells.Length * cellTime,
            SectorHoles = holes.Select(h => h * cellTime).ToArray()
        };
    }
}