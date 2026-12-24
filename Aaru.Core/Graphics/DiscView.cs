// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DiscView.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Model of the view of a floppy disk as rings of tracks, one disc per side.
//
// --[ License ] --------------------------------------------------------------
//
//     This program is free software: you can redistribute it and/or modify
//     it under the terms of the GNU General public License as
//     published by the Free Software Foundation, either version 3 of the
//     License, or (at your option) any later version.
//
//     This program is distributed in the hope that it will be useful,
//     but WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//     GNU General public License for more details.
//
//     You should have received a copy of the GNU General public License
//     along with this program.  If not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System.Collections.Generic;
using Aaru.CommonTypes.Enums;

namespace Aaru.Core.Graphics;

/// <summary>What a part of a track of a disc view is</summary>
public enum DiscViewArea : byte
{
    /// <summary>Between fields of a formatted track: gaps, or recorded data no decoder read</summary>
    Gap = 0,
    /// <summary>The address (ID) field of a sector</summary>
    IdField = 1,
    /// <summary>The data of a sector, read right</summary>
    Good = 2,
    /// <summary>The data of a sector, right after the recovery engine voted, spliced or repaired it</summary>
    Recovered = 3,
    /// <summary>The data of a sector that reads differently on every revolution</summary>
    Weak = 4,
    /// <summary>The data of a sector not read right: its check fails, or its address field's does</summary>
    Bad = 5,
    /// <summary>A sector whose data was not found, or that the disk's format has and the track lacks</summary>
    NotFound = 6,
    /// <summary>A track with no recorded data</summary>
    Unformatted = 7,
    /// <summary>A track not dumped</summary>
    NotDumped = 8
}

/// <summary>What a disc view shows</summary>
public enum DiscViewKind : byte
{
    /// <summary>
    ///     The fields of each track where they are on the medium, its sectors coloured by status: an image of
    ///     bitstreams
    /// </summary>
    Sectors = 0,
    /// <summary>
    ///     The density of the flux along each track, nothing decoded: an image of flux captures with no bitstreams
    /// </summary>
    Flux = 1
}

/// <summary>
///     A part of a track, as the fractions of a revolution from the index where it starts and ends, clockwise. A part
///     that runs through the index is given as two.
/// </summary>
public struct DiscViewSpan
{
    /// <summary>Fraction of the revolution, from 0 to 1, where it starts</summary>
    public double Start;
    /// <summary>Fraction of the revolution, from 0 to 1, where it ends; more than <see cref="Start" /></summary>
    public double End;
    /// <summary>What it is</summary>
    public DiscViewArea Area;
    /// <summary>
    ///     The sector the part belongs to, as its position in the track's physical order counted from 1; -1 for a
    ///     sector the disk's format has that the track lacks; 0 if it belongs to none
    /// </summary>
    public int Sector;
    /// <summary>Sector number of the ID field of the sector the part belongs to, 0 if it belongs to none</summary>
    public ushort SectorId;
    /// <summary>Bytes of the data of the sector the part belongs to, 0 if it belongs to none</summary>
    public uint Length;
}

/// <summary>
///     A track of a disc view, a ring: what its background is, and the parts of it drawn over that, in the order they
///     are drawn
/// </summary>
public struct DiscViewTrack
{
    /// <summary>The ring: the physical track, or half of it when the disk is recorded on every other one</summary>
    public ushort Track;
    /// <summary>
    ///     The whole ring: <see cref="DiscViewArea.Gap" /> for a formatted track,
    ///     <see cref="DiscViewArea.Unformatted" /> or <see cref="DiscViewArea.NotDumped" />
    /// </summary>
    public DiscViewArea Background;
    /// <summary>Encoding of the track</summary>
    public FloppyEncoding Encoding;
    /// <summary>
    ///     Whether the sectors are where they are on the medium; if not, they are spread evenly around the ring in
    ///     their physical order
    /// </summary>
    public bool PositionsKnown;
    /// <summary>Parts of the track drawn over the background</summary>
    public List<DiscViewSpan> Spans;
    /// <summary>Sectors found, and those the disk's format has that the track lacks</summary>
    public int Sectors;
    /// <summary>Sectors read right</summary>
    public int Good;
    /// <summary>Sectors right after the recovery engine reconstructed them</summary>
    public int Recovered;
    /// <summary>Weak sectors</summary>
    public int Weak;
    /// <summary>Sectors not read right</summary>
    public int Bad;
    /// <summary>Sectors whose data was not found, and those the track lacks</summary>
    public int NotFound;
    /// <summary>Bytes of the sectors read right, reconstructed or not</summary>
    public ulong Bytes;
    /// <summary>
    ///     In a view of flux, the density of the flux along a recorded track, in bins of the same angle from the index,
    ///     from 0, the lowest of the view, to 1, the highest; <c>null</c> otherwise
    /// </summary>
    public float[] Density;
}

/// <summary>A side of a disc view: a disc of rings, track 0 the innermost, and what its caption says</summary>
public struct DiscViewSide
{
    /// <summary>Physical head</summary>
    public uint Head;
    /// <summary>A ring for every physical track from 0 to the last one of the view, by track</summary>
    public DiscViewTrack[] Tracks;
    /// <summary>Tracks dumped, formatted or not</summary>
    public int DumpedTracks;
    /// <summary>Tracks dumped with no recorded data</summary>
    public int UnformattedTracks;
    /// <summary>Sectors found, and those the disk's format has that the tracks lack</summary>
    public int Sectors;
    /// <summary>Sectors read right, reconstructed or not</summary>
    public int Read;
    /// <summary>Sectors not read right, weak, or not found</summary>
    public int BadSectors;
    /// <summary>Bytes of the sectors read right</summary>
    public ulong Bytes;
    /// <summary>Encodings of the tracks with sectors, the commonest first</summary>
    public FloppyEncoding[] Encodings;
    /// <summary>In a view of flux, the average speed of the recorded tracks, in revolutions per minute</summary>
    public double Rpm;
    /// <summary>In a view of flux, the average flux transitions per revolution of the recorded tracks</summary>
    public int TransitionsPerRevolution;
}

/// <summary>
///     A floppy disk seen as a track viewer does: one disc per side, each track a ring from the inside out, each sector
///     a wedge at the time it passes under the head after the index. Built by <see cref="DiscViewBuilder" />, kept
///     apart from how it is drawn.
/// </summary>
public sealed class DiscView
{
    /// <summary>What the view shows</summary>
    public DiscViewKind Kind { get; init; }

    /// <summary>The sides, by head</summary>
    public required DiscViewSide[] Sides { get; init; }

    /// <summary>Rings of every side: the last track plus one, or the 80 of a disk read on every other track</summary>
    public required int Rings { get; init; }

    /// <summary>
    ///     Physical tracks a ring stands for: 2 for a disk recorded on every other track, as a 40-track disk read by
    ///     an 80-track drive, else 1
    /// </summary>
    public int RingStep { get; init; } = 1;
}