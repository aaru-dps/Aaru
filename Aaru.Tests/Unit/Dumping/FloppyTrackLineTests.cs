// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FloppyTrackLineTests.cs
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


using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Aaru.Core.Devices.Dumping;
using Aaru.Flux;
using Aaru.Flux.Decoders;
using Aaru.Flux.Recovery;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Dumping;

/// <summary>What a floppy dump says of each track (plan §4.3): one line when it read well, two when not</summary>
[TestFixture]
public class FloppyTrackLineTests
{
    CultureInfo _culture;
    CultureInfo _uiCulture;

    [SetUp]
    public void SetUp()
    {
        _culture                       = CultureInfo.CurrentCulture;
        _uiCulture                     = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentCulture     = CultureInfo.GetCultureInfo("en-US");
        CultureInfo.CurrentUICulture   = CultureInfo.GetCultureInfo("en-US");
        Aaru.Localization.Core.Culture = CultureInfo.GetCultureInfo("en-US");
    }

    [TearDown]
    public void TearDown()
    {
        CultureInfo.CurrentCulture     = _culture;
        CultureInfo.CurrentUICulture   = _uiCulture;
        Aaru.Localization.Core.Culture = null;
    }

    /// <summary>Revolutions with these flux transitions each</summary>
    static List<Revolution> Revolutions(params int[] transitions)
    {
        return transitions.Select(static t => new Revolution
                           {
                               Transitions = new double[t],
                               Duration    = 2e8
                           })
                          .ToList();
    }

    /// <summary>A double density MFM track: 2000 ns cells, 300 rpm</summary>
    static TrackRecoveryResult Track(IEnumerable<string> read, IEnumerable<string> failed = null,
                                     double              cellTime = 2000)
    {
        return new TrackRecoveryResult
        {
            Statistics = new FluxStatistics(EncodingFamily.Mfm, cellTime, 0.9, [], 300.2, 40966, []),
            Signal     = new SignalReport(TrackContent.Recorded, cellTime, 1, 1, 1, 0, 40966),
            Decoder    = new IbmMfmDecoder(),
            CellTime   = cellTime,
            Fields     = read.ToDictionary(static k => k, static _ => (RecoveredField)null),
            Failed     = failed?.ToList() ?? []
        };
    }

    /// <summary>Address keys of sectors 1 to <paramref name="count" /> of track 70, head 1</summary>
    static string[] Sectors(int count)
    {
        return Enumerable.Range(1, count).Select(static s => $"70/1/{s}/2#0").ToArray();
    }

    [Test]
    public void A_track_that_read_well_is_one_line()
    {
        string[] lines = FloppyTrackLine.Lines(70, 1, Track(Sectors(9)), Revolutions(40966, 40970), 1);

        lines.Should().HaveCount(1);
        lines[0].Should().StartWith("[slateblue1]").And.EndWith("[/]");
        lines[0].Should().Contain("[fuchsia]MFM[/] double density");
        lines[0].Should().Contain("[lime]9[/] of [lime]9[/] sectors [green]OK[/]");
        lines[0].Should().Contain("[aqua]300.2[/] rpm").And.Contain("[violet]40,968[/] flux transitions/rev");
    }

    [Test]
    public void Unreadable_sectors_are_named_on_a_second_line()
    {
        string[] read  = Sectors(9).Where(static s => s is not "70/1/3/2#0" and not "70/1/7/2#0").ToArray();
        string[] lines = FloppyTrackLine.Lines(70, 1, Track(read, ["70/1/7/2#0", "70/1/3/2#0"]),
                                               Revolutions(40966), 6);

        lines.Should().HaveCount(2);
        lines[0].Should().Contain("[lime]7[/] of [lime]9[/] sectors [red]OK[/]");
        lines[0].Should().Contain("2 unreadable after 6 reads (sectors 3, 7)");
        lines[1].Should().StartWith("[slateblue1]    ").And.Contain("rpm");
    }

    [Test]
    public void Revolutions_that_differ_give_a_range()
    {
        string[] lines = FloppyTrackLine.Lines(71, 0, Track(Sectors(9)), Revolutions(39870, 40412), 1);

        lines.Should().HaveCount(2);
        lines[1].Should()
                .Contain("[violet]39,870[/]–[violet]40,412[/] flux transitions/rev (unstable between revolutions)");
    }

    [Test]
    public void A_rate_no_controller_has_is_told()
    {
        // 1760 ns cells: 284 kbit/s, more than 3% from 300
        string[] lines = FloppyTrackLine.Lines(70, 1, Track(Sectors(9), cellTime: 1760), Revolutions(40966), 1);

        lines.Should().HaveCount(2);
        lines[0].Should().Contain("non-standard data rate (≈284 kbit/s, expected 300)");
    }

    [Test]
    public void An_unformatted_track_is_one_line()
    {
        TrackRecoveryResult blank = new()
        {
            Statistics = new FluxStatistics(EncodingFamily.None, 0, 0, [], 300.2, 612, []),
            Signal     = new SignalReport(TrackContent.NoRecordedData, 0, 0, 0, 0, 0, 612)
        };

        string[] lines = FloppyTrackLine.Lines(79, 1, blank, Revolutions(500, 700), 1);

        lines.Should().HaveCount(1);
        lines[0].Should().Contain("No data (unformatted)").And.Contain("[violet]600[/] flux transitions/rev");
    }
}