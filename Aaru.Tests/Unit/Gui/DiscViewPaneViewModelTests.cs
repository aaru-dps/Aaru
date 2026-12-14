// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DiscViewPaneViewModelTests.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru unit testing.
//
// --[ Description ] ----------------------------------------------------------
//
//     Tests of the view model of the disc view pane.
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
using Aaru.CommonTypes.Structs;
using Aaru.Core.Graphics;
using Aaru.Gui.ViewModels.Panels;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Gui;

/// <summary>The disc view pane's view model: what it makes of the views it is given</summary>
[TestFixture]
[Category("Unit")]
public class DiscViewPaneViewModelTests
{
    static DiscView SectorsView()
    {
        List<DiscViewSource> sources = [];

        for(uint head = 0; head < 2; head++)
        {
            sources.Add(new DiscViewSource
            {
                Info = new FloppyTrackInfo
                {
                    Head         = head,
                    Track        = 0,
                    Encoding     = FloppyEncoding.Mfm,
                    SectorCount  = 1,
                    DataRateKbps = 250,
                    Rpm          = 300
                },
                Sectors =
                [
                    new FloppySectorInfo
                    {
                        IdSector      = 1,
                        IdSizeCode    = 2,
                        Length        = 512,
                        BitOffset     = 1000,
                        DataBitOffset = 1700,
                        Status        = SectorStatus.Dumped
                    }
                ],
                Cells = 100000
            });
        }

        return DiscViewBuilder.Build(sources);
    }

    [Test]
    public void ASectorsViewHasACaptionPerSideAndTheAreasInItsLegend()
    {
        DiscViewPaneViewModel model = new(null);

        model.HasView.Should().BeFalse();

        model.SetView(SectorsView());

        model.HasView.Should().BeTrue();
        model.Captions.Should().HaveCount(2);
        model.Captions[0].Should().Contain("0");
        model.Legend.Should().HaveCount(9);
        model.HasDensity.Should().BeFalse();
        model.ShowFluxDensity.Should().BeFalse();
        model.ExportPngCommand.CanExecute(null).Should().BeTrue();
    }

    [Test]
    public void AViewOfFluxHasItsDensityScaleAndTurnsTheLayerOn()
    {
        DiscViewPaneViewModel model = new(null);

        DiscView flux = new()
        {
            Kind  = DiscViewKind.Flux,
            Rings = 1,
            Sides =
            [
                new DiscViewSide
                {
                    Head   = 0,
                    Tracks = [new DiscViewTrack { Background = DiscViewArea.Gap, Spans = [], Density = [0.5f] }]
                }
            ]
        };

        model.SetView(flux);

        model.HasDensity.Should().BeTrue();
        model.ShowFluxDensity.Should().BeTrue();
        model.Legend.Should().HaveCount(3);
        model.Legend[0].Wide.Should().BeTrue();
    }

    [Test]
    public void ASectorsViewWithFluxOfTheSameImageOffersTheLayerOff()
    {
        DiscViewPaneViewModel model = new(null);

        model.SetView(SectorsView(), SectorsView());

        model.HasDensity.Should().BeTrue();
        model.ShowFluxDensity.Should().BeFalse();
    }

    [Test]
    public void NoViewClearsEverythingAndDisablesExport()
    {
        DiscViewPaneViewModel model = new(null);

        model.SetView(SectorsView());
        model.SetView(null);

        model.HasView.Should().BeFalse();
        model.Captions.Should().BeEmpty();
        model.Legend.Should().BeEmpty();
        model.ExportSvgCommand.CanExecute(null).Should().BeFalse();
    }
}