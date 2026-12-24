// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FloppyDriveSpeedTests.cs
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


using System.Globalization;
using Aaru.Core.Devices.Dumping;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Dumping;

/// <summary>A drive away from the standard speed is told once, before dumping (plan §4.3)</summary>
[TestFixture]
public class FloppyDriveSpeedTests
{
    CultureInfo _culture;

    [SetUp]
    public void SetUp()
    {
        _culture                       = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture     = CultureInfo.GetCultureInfo("en-US");
        Aaru.Localization.Core.Culture = CultureInfo.GetCultureInfo("en-US");
    }

    [TearDown]
    public void TearDown()
    {
        CultureInfo.CurrentCulture     = _culture;
        Aaru.Localization.Core.Culture = null;
    }

    [TestCase(300.1)]
    [TestCase(296.0)]
    [TestCase(359.0)]
    [TestCase(0.0)]
    public void A_standard_or_unknown_speed_is_not_told(double rpm)
    {
        Dump.DriveSpeedWarning(rpm).Should().BeNull();
    }

    [Test]
    public void A_slow_drive_is_told_by_how_much()
    {
        Dump.DriveSpeedWarning(278).Should().Contain("[teal]278.0[/] rpm, [teal]7.3[/]% slower than the [teal]300[/]");
    }

    [Test]
    public void A_fast_drive_is_told_by_how_much()
    {
        Dump.DriveSpeedWarning(372).Should().Contain("[teal]3.3[/]% faster than the [teal]360[/]");
    }
}