// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : NeighbourReadsTests.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Tests the check of single sector reads against neighbouring tracks.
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
using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Flux.Decoders;
using Aaru.Flux.Recovery;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Flux;

/// <summary>Single reads of sectors with an 8-bit check, against the reads of the neighbouring quarter tracks</summary>
[TestFixture]
[Category("Unit")]
public class NeighbourReadsTests
{
    const int SIZE = 256;

    /// <summary>A track of one sector, sector 5 of cylinder 17, read once or confirmed by another revolution</summary>
    static DecodedFluxTrack Track(ushort track, byte subTrack, byte fill, bool single)
    {
        byte[] data = Enumerable.Repeat(fill, SIZE).ToArray();

        FloppyTrack floppy = new(new FloppyTrackInfo(),
                                 [
                                     new FloppySectorInfo
                                     {
                                         IdCylinder    = 17,
                                         IdSector      = 5,
                                         Length        = SIZE,
                                         DataBitOffset = 1000,
                                         Status        = SectorStatus.Dumped
                                     }
                                 ], data, new Dictionary<uint, byte[]>(),
                                 new Dictionary<uint, IReadOnlyDictionary<SectorTagType, byte[]>>());

        RecoverableField field = new("17/0/5/1#0", 1000, 1000, 10, 0x07, data, true);

        TrackRecoveryResult result = new()
        {
            Decoder = new CommodoreGcrDecoder(),
            Fields = new Dictionary<string, RecoveredField>
            {
                ["17/0/5/1#0"] = new(field, data, RecoveryMethod.Direct, single ? 1.0 / 256 : 0, 0, 'A')
            }
        };

        return new DecodedFluxTrack(0, track, subTrack, floppy, result);
    }

    /// <summary>A single read that every read of the neighbouring quarter tracks contradicts is errored</summary>
    [Test]
    public void Contradicted_single_read_is_errored()
    {
        FloppyTrack[] checkedTracks =
            NeighbourReads.Check([Track(16, 1, 0xAA, false), Track(16, 2, 0x55, true), Track(16, 3, 0xAA, true)]);

        checkedTracks[1].Sectors[0].Status.Should().Be(SectorStatus.Errored);
        checkedTracks[0].Sectors[0].Status.Should().Be(SectorStatus.Dumped);
        checkedTracks[2].Sectors[0].Status.Should().Be(SectorStatus.Dumped);
    }

    /// <summary>A single read that another neighbouring read agrees with is kept</summary>
    [Test]
    public void Single_read_agreed_with_is_kept()
    {
        FloppyTrack[] checkedTracks =
            NeighbourReads.Check([Track(16, 1, 0x55, true), Track(16, 2, 0x55, true), Track(16, 3, 0xAA, false)]);

        checkedTracks.Select(static t => t.Sectors[0].Status).Should().AllBeEquivalentTo(SectorStatus.Dumped);
    }

    /// <summary>A read confirmed by another revolution is never marked, whatever its neighbours read</summary>
    [Test]
    public void Confirmed_read_is_kept()
    {
        FloppyTrack[] checkedTracks = NeighbourReads.Check([Track(16, 1, 0x55, false), Track(16, 2, 0xAA, false)]);

        checkedTracks.Select(static t => t.Sectors[0].Status).Should().AllBeEquivalentTo(SectorStatus.Dumped);
    }

    /// <summary>Reads of tracks too far for the head to read the same sector are not compared</summary>
    [Test]
    public void Far_tracks_are_not_compared()
    {
        FloppyTrack[] checkedTracks = NeighbourReads.Check([Track(16, 0, 0x55, true), Track(20, 0, 0xAA, false)]);

        checkedTracks[0].Sectors[0].Status.Should().Be(SectorStatus.Dumped);
    }
}