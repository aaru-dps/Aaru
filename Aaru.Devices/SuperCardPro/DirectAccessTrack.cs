// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DirectAccessTrack.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : SuperCard Pro.
//
// --[ Description ] ----------------------------------------------------------
//
//     FlashFloppy's HxC direct access track: its cells, status sector and commands.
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
using System.Text;

namespace Aaru.Devices.SuperCardPro;

/// <summary>What FlashFloppy's HxC direct access status sector says</summary>
/// <param name="Firmware">FlashFloppy's version</param>
/// <param name="Lba">Sector of the SD card or USB stick the data sectors map</param>
/// <param name="Commands">Commands taken, counted from the last seek</param>
/// <param name="LastStatus">Status of the last command: 0 done</param>
/// <param name="WriteLocked">Whether writing is locked</param>
/// <param name="Sectors">Data sectors on the track</param>
/// <param name="CurrentIndex">Slot of the image selected</param>
public readonly record struct DirectAccessStatus(
    string Firmware,
    uint   Lba,
    byte   Commands,
    byte   LastStatus,
    byte   WriteLocked,
    byte   Sectors,
    ushort CurrentIndex);

/// <summary>
///     One revolution of FlashFloppy's direct access track, an IBM MFM track at 250 kbit/s on cylinder 255 that no real
///     drive reaches, as cells from index to index; its status sector, and the command put in its place. Facts from
///     FlashFloppy's and HxC's public documentation of the HxC direct access protocol.
/// </summary>
public sealed class DirectAccessTrack
{
    /// <summary>Signature of the status and command sectors</summary>
    public static readonly byte[] Signature = "HxCFEDA\0"u8.ToArray();

    /// <summary>Command that selects an image by its slot, little-endian 16-bit</summary>
    public const byte CMD_SELECT_IMAGE = 4;

    /// <summary>Command that selects an image by its file name, NUL-terminated</summary>
    public const byte CMD_SELECT_NAME = 10;

    /// <summary>Cell of the track: 2 µs, double density MFM</summary>
    public const double CELL_SECONDS = 2e-6;

    /// <summary>Gap bytes written after the command sector's CRC</summary>
    const int GAP_BYTES = 4;

    /// <summary>A1 sync with its missing clock, three times</summary>
    static readonly byte[] _sync = Bits(0x4489, 16, 3);

    readonly double _cellTicks;

    /// <summary>The track from one revolution of flux</summary>
    /// <param name="intervals">Ticks between transitions, the first from the index pulse that starts it</param>
    /// <param name="revolution">Ticks from that index pulse to the next</param>
    /// <param name="cellTicks">Ticks of a cell</param>
    public DirectAccessTrack(IReadOnlyList<uint> intervals, ulong revolution, double cellTicks)
    {
        _cellTicks = cellTicks;

        List<byte> cells    = [];
        ulong      time     = 0;
        ulong      previous = 0;

        foreach(uint interval in intervals)
        {
            time += interval;

            if(time > revolution) break;

            int n = Math.Max(1, (int)Math.Round((time - previous) / cellTicks));

            for(int i = 1; i < n; i++) cells.Add(0);

            cells.Add(1);
            previous = time;
        }

        int tail = Math.Max(0, (int)Math.Round((revolution - previous) / cellTicks));

        for(int i = 0; i < tail; i++) cells.Add(0);

        Cells = cells.ToArray();
    }

    /// <summary>Cells from the index, 1 where a transition is</summary>
    public byte[] Cells { get; }

    /// <summary>
    ///     Where each sector's data starts, by sector number, and its size: the first data field after each ID field
    /// </summary>
    /// <returns>Cell of the first data cell, and bytes, by sector number</returns>
    public Dictionary<byte, (int Cell, int Size)> FindSectors()
    {
        Dictionary<byte, (int Cell, int Size)> found = [];
        byte[]                                 id    = null;

        for(int i = IndexOf(0); i >= 0; i = IndexOf(i + _sync.Length))
        {
            int  mark = i + _sync.Length;
            byte type = ByteAt(mark);

            if(type == 0xFE)
                id = BytesAt(mark + 16, 4);
            else if(type is 0xFB or 0xF8 && id is not null)
            {
                found.TryAdd(id[2], (mark + 16, 128 << (id[3] & 7)));
                id = null;
            }
        }

        return found;
    }

    /// <summary>A byte, from the data cells after a cell</summary>
    /// <param name="cell">Cell of the clock before its first data bit</param>
    /// <returns>The byte</returns>
    public byte ByteAt(int cell)
    {
        int value = 0;

        for(int k = 0; k < 8; k++)
        {
            int at = cell + 1 + 2 * k;
            value = value << 1 | (at < Cells.Length ? Cells[at] : 0);
        }

        return (byte)value;
    }

    /// <summary>Bytes, from the cells after a cell</summary>
    /// <param name="cell">Cell of the clock before the first data bit</param>
    /// <param name="count">Bytes</param>
    /// <returns>The bytes</returns>
    public byte[] BytesAt(int cell, int count)
    {
        byte[] bytes = new byte[count];

        for(int i = 0; i < count; i++) bytes[i] = ByteAt(cell + 16 * i);

        return bytes;
    }

    /// <summary>MFM-encodes bytes in place: a clock cell is 1 only between two 0 data cells</summary>
    /// <param name="cell">Cell of the clock before the first data bit</param>
    /// <param name="data">The bytes</param>
    public void PutBytes(int cell, ReadOnlySpan<byte> data)
    {
        byte previous = cell > 0 ? Cells[cell - 1] : (byte)0;

        foreach(byte b in data)
        {
            for(int k = 7; k >= 0; k--)
            {
                byte bit = (byte)(b >> k & 1);
                Cells[cell]     = previous == 0 && bit == 0 ? (byte)1 : (byte)0;
                Cells[cell + 1] = bit;
                cell            += 2;
                previous        =  bit;
            }
        }

        // The clock after the bytes follows their last bit
        if(cell >= Cells.Length) return;

        byte next = cell + 1 < Cells.Length ? Cells[cell + 1] : (byte)0;
        Cells[cell] = previous == 0 && next == 0 ? (byte)1 : (byte)0;
    }

    /// <summary>Ticks between transitions from the index, up to a number of cells</summary>
    /// <param name="cells">Cells to write</param>
    /// <returns>The intervals; the last is the run of cells with no transition at the end</returns>
    public List<uint> Flux(int cells)
    {
        List<uint> flux = [];
        int        run  = 0;

        for(int i = 0; i < Math.Min(cells, Cells.Length); i++)
        {
            run++;

            if(Cells[i] == 0) continue;

            flux.Add((uint)Math.Round(run * _cellTicks));
            run = 0;
        }

        if(run > 0) flux.Add((uint)Math.Round(run * _cellTicks));

        return flux;
    }

    /// <summary>
    ///     The status sector, sector 0, if it is FlashFloppy's: its CRC right and its signature HxC's
    /// </summary>
    /// <param name="cell">Cell of its first data byte</param>
    /// <param name="size">Its size</param>
    /// <param name="status">What it says</param>
    /// <returns><c>true</c> if it is a direct access status sector</returns>
    public bool ReadStatus(out int cell, out int size, out DirectAccessStatus status)
    {
        status = default(DirectAccessStatus);
        cell   = 0;
        size   = 0;

        if(!FindSectors().TryGetValue(0, out (int Cell, int Size) sector) || sector.Size < 40) return false;

        cell = sector.Cell;
        size = sector.Size;

        byte[] data = BytesAt(cell, size + 2);

        if(Crc(data) != 0 || !data.AsSpan(0, Signature.Length).SequenceEqual(Signature)) return false;

        status = ParseStatus(data);

        return true;
    }

    /// <summary>Puts a command in place of the status sector, with its CRC</summary>
    /// <param name="cell">Cell of the sector's first data byte</param>
    /// <param name="size">The sector's size</param>
    /// <param name="command">Command</param>
    /// <param name="parameters">Its parameters</param>
    /// <returns>Cells to write from the index: up to a few gap bytes past the sector</returns>
    public int PutCommand(int cell, int size, byte command, ReadOnlySpan<byte> parameters)
    {
        byte[] sector = new byte[size + 2];
        Signature.CopyTo(sector, 0);
        sector[Signature.Length] = command;
        parameters.CopyTo(sector.AsSpan(Signature.Length + 1));

        ushort crc = Crc(sector.AsSpan(0, size));
        sector[size]     = (byte)(crc >> 8);
        sector[size + 1] = (byte)crc;

        PutBytes(cell, sector);

        // The data sectors after it are never written again
        return Math.Min(Cells.Length, cell + 16 * (size + 2 + GAP_BYTES));
    }

    /// <summary>What a status sector says</summary>
    /// <param name="data">The sector</param>
    /// <returns>The status</returns>
    public static DirectAccessStatus ParseStatus(ReadOnlySpan<byte> data)
    {
        ReadOnlySpan<byte> version = data.Slice(8, 12);
        int                end     = version.IndexOf((byte)0);

        return new DirectAccessStatus(Encoding.ASCII.GetString(end < 0 ? version : version[..end]),
                                      BinaryPrimitives.ReadUInt32LittleEndian(data[20..]), data[24], data[27],
                                      data[28], data[33], BinaryPrimitives.ReadUInt16LittleEndian(data[34..]));
    }

    /// <summary>CRC-CCITT of a data field with its A1 A1 A1 FB mark: 0 over the field and its CRC when right</summary>
    /// <param name="data">The field's bytes</param>
    /// <returns>The CRC</returns>
    public static ushort Crc(ReadOnlySpan<byte> data)
    {
        ushort crc = 0xFFFF;

        crc = Update(crc, [0xA1, 0xA1, 0xA1, 0xFB]);

        return Update(crc, data);
    }

    static ushort Update(ushort crc, ReadOnlySpan<byte> data)
    {
        foreach(byte b in data)
        {
            crc ^= (ushort)(b << 8);

            for(int i = 0; i < 8; i++) crc = (crc & 0x8000) != 0 ? (ushort)(crc << 1 ^ 0x1021) : (ushort)(crc << 1);
        }

        return crc;
    }

    /// <summary>Cells of a value, most significant first, repeated</summary>
    static byte[] Bits(int value, int width, int times)
    {
        byte[] bits = new byte[width * times];

        for(int t = 0; t < times; t++)
            for(int i = 0; i < width; i++)
                bits[t * width + i] = (byte)(value >> width - 1 - i & 1);

        return bits;
    }

    /// <summary>Where the three syncs are next, from a cell on; -1 if nowhere</summary>
    int IndexOf(int from)
    {
        if(from >= Cells.Length) return -1;

        int at = Cells.AsSpan(from).IndexOf(_sync);

        return at < 0 ? -1 : at + from;
    }
}