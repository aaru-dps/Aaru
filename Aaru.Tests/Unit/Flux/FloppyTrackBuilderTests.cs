// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FluxBasicsTests.cs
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
/// <summary>Flux codec, revolutions, analysis and the baseline PLL, on synthetic flux</summary>

using Aaru.Flux.Recovery;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Flux;

[TestFixture]
[Category("Unit")]
public class FloppyTrackBuilderTests
{
    [TestCase(500.6, (ushort)500)]
    [TestCase(249.2, (ushort)250)]
    [TestCase(124.0, (ushort)125)]
    [TestCase(301.5, (ushort)300)]
    [TestCase(985.0, (ushort)1000)]
    [TestCase(400.4, (ushort)400)]
    public void DataRateIsTheController(double measured, ushort expected)
    {
        FloppyTrackBuilder.NominalDataRate(measured).Should().Be(expected);
    }

    [TestCase(300.1, (ushort)300)]
    [TestCase(297.8, (ushort)300)]
    [TestCase(359.0, (ushort)360)]
    [TestCase(150.2, (ushort)150)]
    [TestCase(394.4, (ushort)394)]
    public void SpeedIsTheStandard(double measured, ushort expected)
    {
        FloppyTrackBuilder.NominalRpm(measured).Should().Be(expected);
    }

    [TestCase(501.2, true,  (ushort)500)]
    [TestCase(285.0, false, (ushort)300)]
    [TestCase(270.0, false, (ushort)250)]
    [TestCase(1004.0, true, (ushort)1000)]
    public void StandardDataRateIsTold(double measured, bool standard, ushort nearest)
    {
        FloppyTrackBuilder.IsStandardDataRate(measured, out ushort found).Should().Be(standard);
        found.Should().Be(nearest);
    }
}