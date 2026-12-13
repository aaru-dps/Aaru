// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : KryoFluxTests.cs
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
using Aaru.CommonTypes.Enums;
using Aaru.Core;
using Aaru.Filters;
using Aaru.Flux;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Images;

/// <summary>KryoFlux streams written here, with what the device says about them</summary>
[TestFixture]
[Category("Unit")]
public class KryoFluxTests
{
    string _folder;

    [SetUp]
    public void SetUp()
    {
        PluginBase.Init();
        _folder = Path.Combine(Path.GetTempPath(), "aaru-kryoflux-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_folder, true);

    static void Oob(List<byte> stream, byte type, byte[] payload)
    {
        stream.AddRange([0x0D, type, (byte)payload.Length, (byte)(payload.Length >> 8)]);
        stream.AddRange(payload);
    }

    static byte[] Words(params uint[] values) => values.SelectMany(BitConverter.GetBytes).ToArray();

    /// <summary>
    ///     A track of 100 transitions of 48 sample clocks, index pulses 5 clocks into the transitions after the 10th
    ///     and the 60th, and the given end
    /// </summary>
    string Track(uint endPosition, uint endResult, uint secondIndexCounter = 1300)
    {
        List<byte> stream = [];

        Oob(stream, 0x04,
            Encoding.ASCII.GetBytes("name=KryoFlux DiskSystem, version=3.00s, date=Mar 27 2018, time=18:25:55, " +
                                    "hwid=1, hwrv=1, sck=24027428.5714285, ick=3003428.5714285625\0"));

        for(uint i = 0; i < 100; i++)
        {
            if(i == 10) Oob(stream, 0x02, Words(10, 5, 1000));

            if(i == 60) Oob(stream, 0x02, Words(60, 5, secondIndexCounter));

            stream.Add(48);
        }

        Oob(stream, 0x03, Words(endPosition, endResult));
        stream.AddRange([0x0D, 0x0D, 0x0D, 0x0D]);

        string path = Path.Combine(_folder, "track00.0.raw");
        File.WriteAllBytes(path, stream.ToArray());

        return path;
    }

    static KryoFlux Open(string path)
    {
        ZZZNoFilter filter = new();
        filter.Open(path);
        KryoFlux image = new();
        image.Open(filter).Should().Be(ErrorNumber.NoError);

        return image;
    }

    [Test]
    public void Index_pulses_fall_where_the_sample_counter_puts_them()
    {
        KryoFlux image = Open(Track(100, 0));

        image.ReadFluxCapture(0, 0, 0, 0, out _, out _, out byte[] index, out byte[] data)
             .Should()
             .Be(ErrorNumber.NoError);

        FluxCodec.Decode(data).Should().HaveCount(100).And.OnlyContain(static t => t == 48);

        // From the start: 10 transitions and 5 clocks; then 50 transitions
        FluxCodec.Decode(index).Should().Equal(10 * 48 + 5, 50 * 48);

        image.DamagedCaptures.Should().BeEmpty();
        image.DumpHardware.Should().ContainSingle().Which.Firmware.Should().StartWith("KryoFlux DiskSystem 3.00s");
    }

    [Test]
    public void Stream_that_does_not_add_up_and_lost_flux_are_damage()
    {
        KryoFlux image = Open(Track(99, 1));

        (uint head, ushort track, IReadOnlyList<string> problems) damaged =
            image.DamagedCaptures.Should().ContainSingle().Subject;

        damaged.problems.Should().HaveCount(2);
    }

    [Test]
    public void Index_clock_that_disagrees_is_damage()
    {
        KryoFlux image = Open(Track(100, 0, 1400));

        image.DamagedCaptures.Should().ContainSingle();
    }
}