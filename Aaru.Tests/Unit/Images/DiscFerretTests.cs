// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DiscFerretTests.cs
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
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Core;
using Aaru.Filters;
using Aaru.Flux;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Images;

/// <summary>DiscFerret images built here from the format description, read by the plugin</summary>
[TestFixture]
[Category("Unit")]
public class DiscFerretTests
{
    /// <summary>Ticks of a revolution at 300 rpm sampled at 25 MHz</summary>
    const uint REVOLUTION_25 = 5000000;

    /// <summary>Ticks between the transitions of the synthetic tracks</summary>
    const uint CELL = 100;

    string _folder;

    [SetUp]
    public void SetUp()
    {
        PluginBase.Init();
        _folder = Path.Combine(Path.GetTempPath(), "aaru-dfi-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_folder, true);

    /// <summary>A block: its address and its samples</summary>
    sealed record Block(ushort Cylinder, ushort Head, ushort Sector, byte[] Samples);

    /// <summary>Writes a DiscFerret image</summary>
    string Build(string magic, params Block[] blocks)
    {
        List<byte> file = [.. System.Text.Encoding.ASCII.GetBytes(magic)];

        foreach(Block block in blocks)
        {
            file.AddRange([(byte)(block.Cylinder >> 8), (byte)block.Cylinder]);
            file.AddRange([(byte)(block.Head     >> 8), (byte)block.Head]);
            file.AddRange([(byte)(block.Sector   >> 8), (byte)block.Sector]);
            uint length = (uint)block.Samples.Length;
            file.AddRange([(byte)(length >> 24), (byte)(length >> 16), (byte)(length >> 8), (byte)length]);
            file.AddRange(block.Samples);
        }

        string path = Path.Combine(_folder, Guid.NewGuid().ToString("N") + ".dfi");
        File.WriteAllBytes(path, file.ToArray());

        return path;
    }

    /// <summary>Samples of a transition a number of ticks after the previous one, in a DFE2 image</summary>
    static void AddTransition(List<byte> samples, uint ticks)
    {
        while(ticks >= 0x7F)
        {
            samples.Add(0x7F);
            ticks -= 0x7F;
        }

        samples.Add((byte)ticks);
    }

    /// <summary>
    ///     Samples of a DFE2 capture of evenly spaced transitions, with index pulses stored at the given revolutions
    /// </summary>
    /// <param name="revolutions">Revolutions the capture lasts</param>
    /// <param name="period">Ticks of a revolution, a multiple of <see cref="CELL" /></param>
    /// <param name="storedPulses">Revolutions, from the start, whose ending index pulse is stored</param>
    static byte[] Capture(int revolutions, uint period, params int[] storedPulses)
    {
        List<byte> samples = [];

        for(int r = 0; r < revolutions; r++)
        {
            for(uint t = 0; t < period / CELL; t++) AddTransition(samples, CELL);

            // The pulse comes right at the transition ending the revolution: 0 ticks after it
            if(storedPulses.Contains(r + 1)) samples.Add(0x80);
        }

        return samples.ToArray();
    }

    DiscFerret Open(string path, ulong clock = 0)
    {
        ZZZNoFilter filter = new();
        filter.Open(path);

        DiscFerret image = new()
        {
            ForcedSampleClock = clock
        };

        image.Identify(filter).Should().BeTrue();
        image.Open(filter).Should().Be(ErrorNumber.NoError);

        return image;
    }

    static uint[] IndexTicks(DiscFerret image, uint head, ushort track, uint capture = 0)
    {
        image.ReadFluxIndexCapture(head, track, 0, capture, out byte[] buffer).Should().Be(ErrorNumber.NoError);

        return FluxCodec.Decode(buffer);
    }

    static uint[] DataTicks(DiscFerret image, uint head, ushort track, uint capture = 0)
    {
        image.ReadFluxDataCapture(head, track, 0, capture, out byte[] buffer).Should().Be(ErrorNumber.NoError);

        return FluxCodec.Decode(buffer);
    }

    [Test]
    public void IdentifiesOnlyValidHeaders()
    {
        ZZZNoFilter filter = new();

        filter.Open(Build("DFE2", new Block(0, 0, 1, [10, 20])));
        new DiscFerret().Identify(filter).Should().BeTrue();

        filter = new ZZZNoFilter();
        filter.Open(Build("DFER", new Block(0, 0, 0, [10, 20])));
        new DiscFerret().Identify(filter).Should().BeTrue();

        filter = new ZZZNoFilter();
        filter.Open(Build("DFE3", new Block(0, 0, 1, [10, 20])));
        new DiscFerret().Identify(filter).Should().BeFalse();

        // A head no drive has
        filter = new ZZZNoFilter();
        filter.Open(Build("DFE2", new Block(0, 200, 1, [10, 20])));
        new DiscFerret().Identify(filter).Should().BeFalse();

        // A first block longer than the file
        string path = Build("DFE2", new Block(0, 0, 1, [10, 20]));
        byte[] bytes = File.ReadAllBytes(path);
        bytes[13] = 0x30;
        File.WriteAllBytes(path, bytes);
        filter = new ZZZNoFilter();
        filter.Open(path);
        new DiscFerret().Identify(filter).Should().BeFalse();

        // The magic alone
        path = Path.Combine(_folder, "short.dfi");
        File.WriteAllBytes(path, "DFE2"u8.ToArray());
        filter = new ZZZNoFilter();
        filter.Open(path);
        new DiscFerret().Identify(filter).Should().BeFalse();
    }

    [Test]
    public void DecodesNewStyleSamples()
    {
        // 127 carried, 16: a transition at 143; index pulse 5 later; 32 more: a transition 37 after the first;
        // 0xFF only carries 127 even with the index bit set
        string     path  = Build("DFE2", new Block(0, 0, 1, [0x7F, 0x10, 0x85, 0x20, 0xFF, 0x01, 0x7F]));
        DiscFerret image = Open(path, 25000000);

        DataTicks(image, 0, 0).Should().Equal(143, 37, 128);
        image.ReadFluxResolution(0, 0, 0, 0, out ulong indexResolution, out ulong dataResolution)
             .Should()
             .Be(ErrorNumber.NoError);
        indexResolution.Should().Be(40000);
        dataResolution.Should().Be(40000);
        image.SampleClock.Should().Be(25000000);
    }

    [Test]
    public void DecodesOldStyleSamples()
    {
        // A zero carries 127; the high bit means nothing
        string     path  = Build("DFER", new Block(0, 0, 0, [0x00, 0x05, 0x85, 0x7F, 0x00]));
        DiscFerret image = Open(path, 50000000);

        DataTicks(image, 0, 0).Should().Equal(132, 5, 127);
        image.ReadFluxDataResolution(0, 0, 0, 0, out ulong resolution).Should().Be(ErrorNumber.NoError);
        resolution.Should().Be(20000);
        image.Info.Version.Should().Be("1");
    }

    [TestCase(1u, 25000000ul)]
    [TestCase(2u, 50000000ul)]
    [TestCase(4u, 100000000ul)]
    public void InfersClockFromCaptureLength(uint scale, ulong clock)
    {
        // One revolution per capture and no stored pulse: the capture is the revolution
        string path = Build("DFE2",
                            new Block(0, 0, 1, Capture(1, REVOLUTION_25 * scale)),
                            new Block(1, 0, 1, Capture(1, REVOLUTION_25 * scale)));

        DiscFerret image = Open(path);

        image.SampleClock.Should().Be(clock);
        IndexTicks(image, 0, 0).Should().Equal(0, REVOLUTION_25 * scale);
    }

    [Test]
    public void InfersClockFromIndexPulses()
    {
        // 360 rpm at 50 MHz: 8333300 ticks, two revolutions, the pulse between them stored (as in --multi 2
        // captures); a second capture stores its last pulse too
        const uint period = 8333300;

        string path = Build("DFE2",
                            new Block(0, 0, 1, Capture(2, period, 1)),
                            new Block(0, 1, 1, Capture(2, period, 1, 2)));

        DiscFerret image = Open(path);

        image.SampleClock.Should().Be(50000000);
        image.Info.Cylinders.Should().Be(1);
        image.Info.Heads.Should().Be(2);
        IndexTicks(image, 0, 0).Should().Equal(0, period, period);
        IndexTicks(image, 1, 0).Should().Equal(0, period, period);

        image.ReadFluxCapture(0, 0, 0, 0, out ulong indexResolution, out ulong dataResolution,
                              out byte[] indexBuffer, out byte[] dataBuffer)
             .Should()
             .Be(ErrorNumber.NoError);

        List<Revolution> revolutions = FluxTrack.Revolutions(dataResolution, FluxCodec.Decode(dataBuffer),
                                                             indexResolution, FluxCodec.Decode(indexBuffer));

        revolutions.Should().HaveCount(2);
        revolutions[0].Duration.Should().BeApproximately(period * 20.0, 1);
    }

    [Test]
    public void ForcedClockWins()
    {
        string     path  = Build("DFE2", new Block(0, 0, 1, Capture(1, REVOLUTION_25)));
        DiscFerret image = Open(path, 100000000);

        image.SampleClock.Should().Be(100000000);
        image.ReadFluxIndexResolution(0, 0, 0, 0, out ulong resolution).Should().Be(ErrorNumber.NoError);
        resolution.Should().Be(10000);
    }

    [Test]
    public void ListsEveryBlockAsCapture()
    {
        string path = Build("DFE2",
                            new Block(0, 0, 1, Capture(1, REVOLUTION_25)),
                            new Block(0, 0, 1, Capture(1, REVOLUTION_25)),
                            new Block(1, 0, 1, Capture(1, REVOLUTION_25)));

        DiscFerret image = Open(path);

        image.GetAllFluxCaptures(out List<FluxCapture> captures).Should().Be(ErrorNumber.NoError);
        captures.Select(static c => ((int)c.Track, (int)c.Head, (int)c.CaptureIndex))
                .Should()
                .Equal((0, 0, 0), (0, 0, 1), (1, 0, 0));

        image.CapturesLength(0, 0, 0, out uint length).Should().Be(ErrorNumber.NoError);
        length.Should().Be(2);
        image.SubTrackLength(0, 1, out byte subTracks).Should().Be(ErrorNumber.NoError);
        subTracks.Should().Be(1);
        image.ReadFluxDataCapture(0, 0, 1, 0, out _).Should().Be(ErrorNumber.OutOfRange);
        image.ReadFluxDataCapture(0, 2, 0, 0, out _).Should().Be(ErrorNumber.OutOfRange);
        DataTicks(image, 0, 0, 1).Should()
                                 .HaveCount((int)(REVOLUTION_25 / CELL))
                                 .And.OnlyContain(static t => t == CELL);
    }

    [Test]
    public void KeepsCapturesWithoutWholeRevolutionsAsTheyAre()
    {
        // The first two give the period; the third neither starts nor stops at a pulse it can be told from
        string path = Build("DFE2",
                            new Block(0, 0, 1, Capture(1, REVOLUTION_25, 1)),
                            new Block(1, 0, 1, Capture(1, REVOLUTION_25, 1)),
                            new Block(2, 0, 1, Capture(1, REVOLUTION_25 / 2)));

        DiscFerret image = Open(path);

        IndexTicks(image, 0, 0).Should().Equal(0, REVOLUTION_25);
        IndexTicks(image, 0, 2).Should().BeEmpty();
    }
}