// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : SectorViewTrack.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     The sectors of a floppy track as the sector visualiser lists them.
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
using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;

namespace Aaru.Core.Image.SectorView;

/// <summary>What a sector's data is, as the sector visualiser tells it</summary>
public enum SectorViewStatus
{
    /// <summary>Read as it is, its check passing</summary>
    Good,
    /// <summary>Byte-wise majority of several failed reads, its check passing</summary>
    Voted,
    /// <summary>Majority with some contested bytes taken from the runner-up, its check passing</summary>
    Spliced,
    /// <summary>A read with the most likely cell errors corrected, its check passing</summary>
    Repaired,
    /// <summary>Weak: its flux reads differently every revolution</summary>
    Weak,
    /// <summary>Read, but its check does not pass</summary>
    Bad,
    /// <summary>Its address was seen, but its data field was not found or not dumped</summary>
    NotFound,
    /// <summary>Its data runs over another field: no read can have its end</summary>
    WrittenOver
}

/// <summary>How one revolution read a sector's data field</summary>
public enum SectorViewRead
{
    /// <summary>Not known: only the stored sectors are available</summary>
    Unknown,
    /// <summary>Read as it is, its check passing</summary>
    Ok,
    /// <summary>The field was found, but its check does not pass</summary>
    CrcError,
    /// <summary>The field was not found in that revolution</summary>
    NotSeen
}

/// <summary>How a revolution read a sector</summary>
/// <param name="Index">Revolution, counting those of every capture of the track</param>
/// <param name="Capture">Capture it comes from</param>
/// <param name="CaptureRevolution">Its number in that capture</param>
/// <param name="Read">What the revolution read</param>
/// <param name="Tier">
///     Decoder that read it: A phase-locked loop, B equalized, E sequence detection; 0 if none did
/// </param>
/// <param name="Kept">Whether the sector's data are this revolution's read</param>
public sealed record SectorRevolutionRead(int Index, uint Capture, uint CaptureRevolution, SectorViewRead Read,
                                          char Tier, bool Kept);

/// <summary>A sector of a track, in physical order, with its status and where it came from</summary>
public sealed class SectorViewRow
{
    /// <summary>Position in the track, in physical order</summary>
    public int Slot { get; init; }

    /// <summary>The sector, as the image stores it</summary>
    public FloppySectorInfo Sector { get; init; }

    /// <summary>
    ///     The same field in every revolution: cylinder/head/sector/size#occurrence, as the recovery engine names it
    /// </summary>
    public string Key { get; init; }

    /// <summary>0 for the first sector of this address on the track, n for the nth after it: twins</summary>
    public int Occurrence { get; init; }

    /// <summary>Whether another sector of the track has the same address</summary>
    public bool HasTwin { get; init; }

    /// <summary>What the sector's data is</summary>
    public SectorViewStatus Status { get; set; }

    /// <summary>
    ///     Chance a reconstructed sector is wrong, or a sector read as it is, with other revolutions reading it
    ///     differently; 0 if not applicable or not known
    /// </summary>
    public double Risk { get; set; }

    /// <summary>Whether it is known how the sector was obtained: the flux was decoded and holds the sector</summary>
    public bool ProvenanceKnown { get; set; }

    /// <summary>Revolution the data come from, -1 for several; -2 if not known</summary>
    public int Revolution { get; set; } = -2;

    /// <summary>
    ///     Decoder the data come from: A phase-locked loop, B equalized, E sequence detection; 0 if not known
    /// </summary>
    public char Tier { get; set; }

    /// <summary>How each revolution read the sector, empty if not known</summary>
    public List<SectorRevolutionRead> Reads { get; set; } = [];

    /// <summary>Whether the sector's ID field has a bad CRC</summary>
    public bool IdCrcError => (Sector.Flags & FloppySectorFlags.IdCrcError) != 0;

    /// <summary>Whether the sector's data field has a bad CRC, or its status says the data are in error</summary>
    public bool DataCrcError => (Sector.Flags & FloppySectorFlags.DataCrcError) != 0;
}

/// <summary>A track as the sector visualiser shows it: its header and its sectors in physical order</summary>
public sealed class SectorViewTrack
{
    /// <summary>The track</summary>
    public FloppyTrackInfo Info { get; init; }

    /// <summary>Its sectors, in physical order</summary>
    public List<SectorViewRow> Rows { get; init; } = [];

    /// <summary>
    ///     Whether the flux was decoded, and so every row's provenance is known where its field was found
    /// </summary>
    public bool ProvenanceKnown { get; set; }

    /// <summary>Revolutions the flux of the track has, 0 if there is none or it was not decoded</summary>
    public int Revolutions { get; set; }

    /// <summary>Number of sectors with a status</summary>
    /// <param name="status">Status</param>
    /// <returns>Number of sectors</returns>
    public int Count(SectorViewStatus status)
    {
        return Rows.Count(r => r.Status == status);
    }

    /// <summary>Number of sectors that are twins of another sector of the track</summary>
    public int Twins => Rows.Count(static r => r.Occurrence > 0);
}