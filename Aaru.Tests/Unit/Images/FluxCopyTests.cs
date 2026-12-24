// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FluxCopyTests.cs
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

/// <summary>FluxCopy stream sets built here as FluxEngine reads them, read by the plugin</summary>
[TestFixture]
[Category("Unit")]
public class FluxCopyTests
{
    string _folder;

    [SetUp]
    public void SetUp()
    {
        PluginBase.Init();
        _folder = Path.Combine(Path.GetTempPath(), "aaru-fluxcopy-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_folder, true);

    string Stream(string name, params byte[] stream)
    {
        List<byte> file = [.. "FluxCopy 0.90\r\n"u8.ToArray(), 0];
        file.AddRange(stream);
        string path = Path.Combine(_folder, name);
        File.WriteAllBytes(path, file.ToArray());

        return path;
    }

    static FluxCopy Open(string path)
    {
        IFilter  filter = PluginRegister.Singleton.GetFilter(path);
        FluxCopy image  = new();
        image.Identify(filter).Should().BeTrue();
        image.Open(filter).Should().Be(ErrorNumber.NoError);

        return image;
    }

    [Test]
    public void Streams_are_read_as_a_set()
    {
        // Holes at the time of the transition before them; the stop byte ends the stream
        Stream("@TR00S1@.FLX", 0x08, 100, 0x08, 100, 200, 0x08, 0x0D, 50);
        string last = Stream("@TR03S2@.FLX", 32, 255);

        FluxCopy image = Open(last);

        image.Info.Cylinders.Should().Be(4);
        image.Info.Heads.Should().Be(2);
        image.Info.Comments.Should().Be("FluxCopy 0.90");

        image.ReadFluxCapture(0, 0, 0, 0, out ulong indexResolution, out ulong dataResolution, out byte[] index,
                              out byte[] data)
             .Should()
             .Be(ErrorNumber.NoError);

        indexResolution.Should().Be(40000);
        dataResolution.Should().Be(40000);
        FluxCodec.Decode(data).Should().Equal(100, 100, 200);
        FluxCodec.Decode(index).Should().Equal(0, 100, 300);

        image.ReadFluxDataCapture(1, 3, 0, 0, out data).Should().Be(ErrorNumber.NoError);
        FluxCodec.Decode(data).Should().Equal(32, 255);
    }

    [Test]
    public void Unknown_opcodes_are_not_read()
    {
        IFilter filter = PluginRegister.Singleton.GetFilter(Stream("@TR00S1@.FLX", 100, 0x05, 100));

        new FluxCopy().Open(filter).Should().Be(ErrorNumber.NotSupported);
    }

    [Test]
    public void Files_without_a_text_header_are_not_identified()
    {
        string path = Path.Combine(_folder, "@TR00S1@.FLX");
        File.WriteAllBytes(path, [0x01, 0x02, 0x00, 100]);

        ZZZNoFilter filter = new();
        filter.Open(path);
        new FluxCopy().Identify(filter).Should().BeFalse();
    }
}