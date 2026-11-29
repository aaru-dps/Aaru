// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : PortableSettingsTests.cs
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

using System;
using System.IO;
using Aaru.Settings;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Settings;

[TestFixture]
[Category("Unit")]
public class PortableSettingsTests
{
    [SetUp]
    public void SetUp()
    {
        _dir = Path.Combine(Path.GetTempPath(), "aaru-portable-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    [TearDown]
    public void TearDown()
    {
        if(Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    string _dir;

    const string VALID_JSON = """
                              {
                                "EnableDecryption": false,
                                "GdprCompliance": 1,
                                "ShareReports": true
                              }
                              """;

    [Test]
    public void NoFileIsNotPortable()
    {
        bool found = Aaru.Settings.Settings.TryLoadPortableSettings(_dir, out string path, out DicSettings settings);

        found.Should().BeFalse();
        path.Should().BeNull();
        settings.Should().BeNull();
    }

    [Test]
    public void EmptyFileIsPortableWithDefaults()
    {
        string file = Path.Combine(_dir, "aaru.json");
        File.WriteAllText(file, "");

        bool found = Aaru.Settings.Settings.TryLoadPortableSettings(_dir, out string path, out DicSettings settings);

        found.Should().BeTrue();
        path.Should().Be(file);
        settings.Should().BeNull();
    }

    [Test]
    public void WhitespaceFileIsPortableWithDefaults()
    {
        File.WriteAllText(Path.Combine(_dir, "aaru.json"), "  \n\t ");

        bool found = Aaru.Settings.Settings.TryLoadPortableSettings(_dir, out _, out DicSettings settings);

        found.Should().BeTrue();
        settings.Should().BeNull();
    }

    [Test]
    public void ValidJsonInAlternativeNameIsParsed()
    {
        string file = Path.Combine(_dir, "aaru.settings.json");
        File.WriteAllText(file, VALID_JSON);

        bool found = Aaru.Settings.Settings.TryLoadPortableSettings(_dir, out string path, out DicSettings settings);

        found.Should().BeTrue();
        path.Should().Be(file);
        settings.Should().NotBeNull();
        settings.EnableDecryption.Should().BeFalse();
        settings.GdprCompliance.Should().Be(1);
        settings.ShareReports.Should().BeTrue();
    }

    [Test]
    public void InvalidJsonIsNotPortable()
    {
        File.WriteAllText(Path.Combine(_dir, "aaru.json"), "this is not json {");

        bool found = Aaru.Settings.Settings.TryLoadPortableSettings(_dir, out string path, out DicSettings settings);

        found.Should().BeFalse();
        path.Should().BeNull();
        settings.Should().BeNull();
    }

    [Test]
    public void PrimaryNameWinsWhenBothExist()
    {
        string primary = Path.Combine(_dir, "aaru.json");
        File.WriteAllText(primary,                                  "");
        File.WriteAllText(Path.Combine(_dir, "aaru.settings.json"), VALID_JSON);

        bool found = Aaru.Settings.Settings.TryLoadPortableSettings(_dir, out string path, out DicSettings settings);

        found.Should().BeTrue();
        path.Should().Be(primary);
        settings.Should().BeNull();
    }

    [Test]
    public void InvalidPrimaryFallsBackToValidAlternative()
    {
        File.WriteAllText(Path.Combine(_dir, "aaru.json"), "garbage");
        string alternative = Path.Combine(_dir, "aaru.settings.json");
        File.WriteAllText(alternative, VALID_JSON);

        bool found = Aaru.Settings.Settings.TryLoadPortableSettings(_dir, out string path, out DicSettings settings);

        found.Should().BeTrue();
        path.Should().Be(alternative);
        settings.Should().NotBeNull();
    }
}