// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FluxCapture.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : SuperCard Pro.
//
// --[ Description ] ----------------------------------------------------------
//
//     Flux the SuperCard Pro reads into its memory, as Aaru keeps it.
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
using System.Buffers.Binary;
using System.Collections.Generic;

namespace Aaru.Devices.SuperCardPro;

/// <summary>A revolution of the last flux read, as <see cref="Command.GetFluxInfo" /> tells it</summary>
/// <param name="IndexTime">Ticks from its index pulse to the next</param>
/// <param name="Cells">16-bit entries of its flux in the board's memory, overflow entries counted</param>
public readonly record struct RevolutionInfo(uint IndexTime, uint Cells);

/// <summary>
///     Flux of one or more reads of the SuperCard Pro, as Aaru keeps it: ticks between consecutive transitions, and
///     ticks from the start of the capture to each index pulse. Each read starts at an index pulse, so the capture
///     starts with one at 0; a read that follows another goes on from the index pulse that ended the other, as if the
///     reads were one.
/// </summary>
public sealed class FluxCapture
{
    /// <summary>Bytes <see cref="Command.GetFluxInfo" /> answers: index time and cells of five revolutions</summary>
    public const int INFO_SIZE = Protocol.MAX_REVOLUTIONS * 8;

    /// <summary>Time of the last transition, in ticks from the start of the capture</summary>
    ulong _last;

    /// <summary>Ticks between consecutive flux transitions, the first from the start of the capture</summary>
    public List<uint> Intervals { get; } = [];

    /// <summary>Ticks from the start of the capture to each index pulse</summary>
    public List<ulong> Indexes { get; } = [];

    /// <summary>Revolutions captured: index pulses but the first</summary>
    public int Revolutions => Math.Max(0, Indexes.Count - 1);

    /// <summary>The revolutions a read captured, from what <see cref="Command.GetFluxInfo" /> answers</summary>
    /// <param name="info">Its five big-endian pairs of index time and cells</param>
    /// <returns>The revolutions read, up to the first with no index time</returns>
    public static RevolutionInfo[] ParseInfo(ReadOnlySpan<byte> info)
    {
        List<RevolutionInfo> revolutions = [];

        for(int i = 0; i + 8 <= info.Length && i < INFO_SIZE; i += 8)
        {
            uint indexTime = BinaryPrimitives.ReadUInt32BigEndian(info[i..]);
            uint cells     = BinaryPrimitives.ReadUInt32BigEndian(info[(i + 4)..]);

            if(indexTime == 0) break;

            revolutions.Add(new RevolutionInfo(indexTime, cells));
        }

        return revolutions.ToArray();
    }

    /// <summary>Bytes of the board's memory the flux of some revolutions takes</summary>
    /// <param name="revolutions">The revolutions</param>
    /// <param name="cellBytes">Bytes a cell takes: 2, or 1 in 8-bit cells</param>
    /// <returns>The bytes</returns>
    public static long Bytes(IEnumerable<RevolutionInfo> revolutions, int cellBytes = 2)
    {
        long bytes = 0;

        foreach(RevolutionInfo revolution in revolutions) bytes += revolution.Cells * (long)cellBytes;

        return bytes;
    }

    /// <summary>
    ///     Adds a read to the capture. Each 16-bit big-endian entry, or byte in 8-bit cells, is the ticks from the
    ///     previous transition; 0 adds 65536 ticks, or 256, to the next. The index pulses come from the revolutions'
    ///     index times.
    /// </summary>
    /// <param name="ram">The board's memory from the start, as many bytes as the revolutions' cells take</param>
    /// <param name="revolutions">The revolutions read</param>
    /// <param name="cellBytes">Bytes a cell takes: 2, or 1 in 8-bit cells</param>
    /// <returns><c>false</c> if the memory holds less than the revolutions take</returns>
    public bool Append(ReadOnlySpan<byte> ram, IReadOnlyList<RevolutionInfo> revolutions, int cellBytes = 2)
    {
        long bytes = Bytes(revolutions, cellBytes);

        if(bytes > ram.Length) return false;

        // The read starts at an index pulse: the capture's first, or the one that ended the read before
        if(Indexes.Count == 0) Indexes.Add(0);

        ulong time    = Indexes[^1];
        ulong pending = 0;
        int   offset  = 0;

        foreach(RevolutionInfo revolution in revolutions)
        {
            for(uint cell = 0; cell < revolution.Cells; cell++, offset += cellBytes)
            {
                ushort ticks = cellBytes == 1 ? ram[offset] : BinaryPrimitives.ReadUInt16BigEndian(ram[offset..]);

                if(ticks == 0)
                {
                    pending += cellBytes == 1 ? 0x100UL : 0x10000UL;

                    continue;
                }

                time    += pending + ticks;
                pending =  0;

                Intervals.Add((uint)(time - _last));
                _last = time;
            }

            Indexes.Add(Indexes[^1] + revolution.IndexTime);
        }

        return true;
    }
}