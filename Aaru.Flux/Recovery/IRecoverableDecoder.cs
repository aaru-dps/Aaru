// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : IRecoverableDecoder.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     What a format decoder gives the recovery engine.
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
using System.Collections.Generic;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;

namespace Aaru.Flux.Recovery;

/// <summary>How much a field's check can be trusted to tell a wrong field from a right one</summary>
public enum CheckStrength
{
    /// <summary>The field has no check: nothing it holds can be verified</summary>
    None,
    /// <summary>An 8-bit checksum or XOR: one wrong field in 256 passes</summary>
    Bits8,
    /// <summary>A 32-bit XOR of words: two errors in the same bit column cancel</summary>
    Xor32,
    /// <summary>CRC-16: one wrong field in 65536 passes</summary>
    Crc16
}

/// <summary>A field of a revolution as the recovery engine sees it: where it is, its bytes and whether they check</summary>
/// <param name="Key">The same field in every revolution: the sector's ID and occurrence, or the format's equivalent</param>
/// <param name="FirstCell">Cell where the field starts, its sync included</param>
/// <param name="DataCell">Cell where the bytes the check covers start</param>
/// <param name="ByteCells">Cells per byte of the encoding</param>
/// <param name="Mark">Address mark or equivalent, which the check may cover too</param>
/// <param name="Bytes">Bytes the check covers, the check itself included</param>
/// <param name="Valid">Whether they check</param>
public readonly record struct RecoverableField(
    string Key,
    long   FirstCell,
    long   DataCell,
    int    ByteCells,
    byte   Mark,
    byte[] Bytes,
    bool   Valid)
{
    /// <summary>Cell where the address field that names it starts, its sync included; -1 if not known</summary>
    public long IdCell { get; init; } = -1;

    /// <summary>
    ///     The bytes of the field's mark as recorded, where the format's mark is more than <see cref="Mark" /> and the
    ///     others vary, as the prologues of copy protected Apple II disks; <c>null</c> if <see cref="Mark" /> tells it
    /// </summary>
    public byte[] MarkBytes { get; init; }
}

/// <summary>
///     A format decoder the recovery engine can work with: it lists the fields of a revolution with their bytes, and
///     checks candidate bytes for one of them. The engine votes, splices and repairs; the decoder says what is right.
/// </summary>
public interface IRecoverableDecoder : IBitstreamDecoder
{
    /// <summary>How much the format's check can be trusted</summary>
    CheckStrength Strength { get; }

    /// <summary>The code of the cells the format is recorded in</summary>
    CellCode Code { get; }

    /// <summary>Data fields of a revolution, in the order they are on the track</summary>
    /// <param name="bits">Cells, most significant bit first, from the index</param>
    /// <param name="length">Number of cells of the revolution</param>
    /// <param name="available">
    ///     Cells in <paramref name="bits" />, if it goes on past the index that ends the revolution: a field written
    ///     across the index is read from them; 0 if it does not, and such a field is read wrapping to the start
    /// </param>
    /// <returns>Fields</returns>
    RecoverableField[] Fields(byte[] bits, uint length, long available = 0);

    /// <summary>
    ///     Data fields of a revolution of a hard-sectored disk, whose sectors are told by the holes: the same fields as
    ///     <see cref="Fields(byte[], uint, long)" />, for the decoders that need the holes to number them
    /// </summary>
    /// <param name="bits">Cells, most significant bit first, from the index</param>
    /// <param name="length">Number of cells of the revolution</param>
    /// <param name="available">Cells in <paramref name="bits" />, as for the other overload</param>
    /// <param name="sectorHoles">
    ///     Cell where each sector hole falls, in order from the index; none if soft-sectored
    /// </param>
    /// <returns>Fields; by default those of the overload without holes</returns>
    RecoverableField[] Fields(byte[] bits, uint length, long available, uint[] sectorHoles) =>
        Fields(bits, length, available);

    /// <summary>Reads a field's bytes again, at the same cells, from other cells of the revolution</summary>
    /// <param name="bits">Cells, most significant bit first, from the index</param>
    /// <param name="length">Number of cells of the revolution</param>
    /// <param name="field">Field, as <see cref="Fields" /> found it</param>
    /// <param name="available">Cells in <paramref name="bits" />, as for <see cref="Fields" /></param>
    /// <returns>Bytes the check covers, the check itself included</returns>
    byte[] ReadField(byte[] bits, uint length, RecoverableField field, long available = 0);

    /// <summary>Whether candidate bytes for a field check</summary>
    /// <param name="field">Field</param>
    /// <param name="bytes">Candidate bytes, the check included</param>
    /// <returns><c>true</c> if they check</returns>
    bool Verify(RecoverableField field, byte[] bytes);

    /// <summary>
    ///     Where a field's data is in its bytes: they may hold more than the data, such as the check that ends it or a
    ///     header read with it
    /// </summary>
    /// <param name="field">The field</param>
    /// <returns>Offset and length of the data; by default all but the last two bytes, a CRC-16</returns>
    (int Offset, int Length) DataRange(RecoverableField field) => (0, Math.Max(0, field.Bytes.Length - 2));

    /// <summary>
    ///     The data of a field as an image keeps it, from the data as recorded: a format may store its sectors inverted
    ///     or scrambled, and its check covers them as recorded
    /// </summary>
    /// <param name="field">The field</param>
    /// <param name="data">The field's data as recorded, the range <see cref="DataRange" /> gives</param>
    /// <returns>The sector's data; by default as recorded</returns>
    byte[] SectorData(RecoverableField field, byte[] data) => data;

    /// <summary>
    ///     Flags a field gives its sector besides those the engine finds, as that its ID has no size code
    /// </summary>
    /// <param name="field">The field</param>
    /// <returns>The flags; by default none</returns>
    FloppySectorFlags SectorFlags(RecoverableField field) => FloppySectorFlags.None;

    /// <summary>The tags a field holds besides its data, such as the label of an Amiga sector</summary>
    /// <param name="field">The field, with its bytes</param>
    /// <returns>Each tag the field holds; by default none</returns>
    IReadOnlyDictionary<SectorTagType, byte[]> Tags(RecoverableField field) =>
        new Dictionary<SectorTagType, byte[]>();
}