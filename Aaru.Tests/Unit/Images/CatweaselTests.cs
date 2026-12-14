// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : CatweaselTests.cs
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
using System.Text;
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

/// <summary>Catweasel flux files (CWF) built here, read by the plugin</summary>
[TestFixture]
[Category("Unit")]
public class CatweaselTests
{
    string _folder;

    [SetUp]
    public void SetUp()
    {
        PluginBase.Init();
        _folder = Path.Combine(Path.GetTempPath(), "aaru-catweasel-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_folder, true);

    /// <summary>Builds a CWF file: its header, then the tracks given, cylinder and head with their samples</summary>
    string Cwf(byte clockRate, byte cylinders, byte heads, byte step, string comment,
               params (byte cylinder, byte head, byte[] samples)[] tracks)
    {
        List<byte> file = [.. "CWSF"u8.ToArray(), 1, 2, 1, clockRate, 0, cylinders, heads, 1, step];
        file.AddRange(new byte[15]);
        byte[] text = new byte[100];
        Encoding.ASCII.GetBytes(comment).CopyTo(text, 0);
        file.AddRange(text);

        foreach((byte cylinder, byte head, byte[] samples) in tracks)
        {
            file.AddRange([cylinder, head, 0, 0]);
            file.AddRange(BitConverter.GetBytes((uint)(samples.Length + 8)));
            file.AddRange(samples);
        }

        string path = Path.Combine(_folder, Guid.NewGuid().ToString("N") + ".cwf");
        File.WriteAllBytes(path, file.ToArray());

        return path;
    }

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
    public void Cwf_tracks_are_stepped_and_index_pulses_rise()
    {
        // Line high from the start (an index pulse at 0); it falls, then rises at the fourth transition; 0x7F adds
        // 127 to the next sample
        byte[] samples = [0x90, 0x10, 0x7F, 0x05, 0x90, 0x90, 0x10];
        string path    = Cwf(2, 2, 1, 2, "A comment", (0, 0, samples), (1, 0, [0x20]));

        ZZZNoFilter filter = new();
        filter.Open(path);
        Catweasel image = new();
        image.Identify(filter).Should().BeTrue();
        image.Open(filter).Should().Be(ErrorNumber.NoError);

        image.Info.Comments.Should().Be("A comment");
        image.Info.Cylinders.Should().Be(3);

        (uint[] data, uint[] index, ulong resolution) = Capture(image, 0, 0);
        resolution.Should().Be(35308);
        data.Should().Equal(16, 16, 132, 16, 16, 16);
        index.Should().Equal(0, 180);

        Capture(image, 0, 2).data.Should().Equal(32);
        image.CapturesLength(0, 1, 0, out uint none).Should().Be(ErrorNumber.NoError);
        none.Should().Be(0);
    }

    [Test]
    public void Cwf_at_14_mhz_has_its_resolution()
    {
        ZZZNoFilter filter = new();
        filter.Open(Cwf(1, 1, 1, 1, "", (0, 0, [0x30])));
        Catweasel image = new();
        image.Open(filter).Should().Be(ErrorNumber.NoError);

        Capture(image, 0, 0).resolution.Should().Be(70616);
    }

    [TestCase((byte)0)]
    [TestCase((byte)3)]
    public void Cwf_of_unknown_clock_rates_are_not_identified(byte clockRate)
    {
        ZZZNoFilter filter = new();
        filter.Open(Cwf(clockRate, 1, 1, 1, "", (0, 0, [0x30])));
        new Catweasel().Identify(filter).Should().BeFalse();
    }
}