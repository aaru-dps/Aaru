// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : CatweaselRawTests.cs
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
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Core;
using Aaru.Filters;
using Aaru.Flux;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Images;

/// <summary>Catweasel raw capture sets built here, read by the plugin</summary>
[TestFixture]
[Category("Unit")]
public class CatweaselRawTests
{
    string _folder;

    [SetUp]
    public void SetUp()
    {
        PluginBase.Init();
        _folder = Path.Combine(Path.GetTempPath(), "aaru-catweasel-raw-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_folder, true);

    static (uint[] data, uint[] index, ulong resolution) Capture(IFluxImage image, uint head, ushort track,
                                                                uint capture = 0)
    {
        image.ReadFluxCapture(head, track, 0, capture, out ulong indexResolution, out ulong dataResolution,
                              out byte[] index, out byte[] data)
             .Should()
             .Be(ErrorNumber.NoError);

        indexResolution.Should().Be(dataResolution);

        return (FluxCodec.Decode(data), FluxCodec.Decode(index), dataResolution);
    }

    [Test]
    public void Raw_captures_are_read_as_a_set_and_their_clock_guessed()
    {
        // A revolution of 0.2 s at 14.161 MHz: index line high at the start and when it ends
        List<byte> revolution = [0xE4];
        revolution.AddRange(Enumerable.Repeat((byte)100, 28321));
        revolution.Add(0x90);
        revolution.Add(0x10);

        File.WriteAllBytes(Path.Combine(_folder, "C_S0T00.000"), revolution.ToArray());
        File.WriteAllBytes(Path.Combine(_folder, "C_S0T00.001"), [0x20, 0x30]);
        File.WriteAllBytes(Path.Combine(_folder, "C_S1T05.000"), [0x40]);
        File.WriteAllBytes(Path.Combine(_folder, "notes.txt"),   "C_S0T01.000"u8.ToArray());

        IFilter filter = PluginRegister.Singleton.GetFilter(Path.Combine(_folder, "C_S1T05.000"));

        CatweaselRaw image = new();
        image.Identify(filter).Should().BeTrue();
        image.Open(filter).Should().Be(ErrorNumber.NoError);

        image.Info.Cylinders.Should().Be(6);
        image.Info.Heads.Should().Be(2);

        image.CapturesLength(0, 0, 0, out uint reads).Should().Be(ErrorNumber.NoError);
        reads.Should().Be(2);

        (uint[] data, uint[] index, ulong resolution) = Capture(image, 0, 0);
        resolution.Should().Be(70616);
        data.Should().HaveCount(28324);
        index.Should().Equal(0, 100 + 28321 * 100 + 16);

        Capture(image, 0, 0, 1).data.Should().Equal(32, 48);
        Capture(image, 1, 5).data.Should().Equal(64);
    }

    [Test]
    public void Other_files_are_not_raw_captures()
    {
        string path = Path.Combine(_folder, "C_S0T00.txt");
        File.WriteAllBytes(path, [0x10]);

        ZZZNoFilter filter = new();
        filter.Open(path);
        new CatweaselRaw().Identify(filter).Should().BeFalse();
    }
}