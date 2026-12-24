// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : RfiTests.cs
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
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Core;
using Aaru.Filters;
using Aaru.Flux;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Images;

/// <summary>bbc-fdc Raw Flux Images built here from the format description, read by the plugin</summary>
[TestFixture]
[Category("Unit")]
public class RfiTests
{
    const string FILE_HEADER = "{date:\"02/03/2018\",time:\"17:00:00\",tracks:80,sides:2,rate:12500000,writeable:0}";

    /// <summary>Samples of a revolution at 300 rpm sampled at 12.5 MHz</summary>
    const uint REVOLUTION = 2500000;

    /// <summary>Samples between the transitions of the synthetic tracks</summary>
    const uint CELL = 50;

    string _folder;

    [SetUp]
    public void SetUp()
    {
        PluginBase.Init();
        _folder = Path.Combine(Path.GetTempPath(), "aaru-rfi-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_folder, true);

    /// <summary>A track block: its metadata, without braces, and its encoded samples</summary>
    sealed record Track(string Metadata, byte[] Data);

    /// <summary>Metadata of a track block as bbc-fdc writes it</summary>
    static string TrackMetadata(int track, int side, string encoding, int length, string rpm = "300.00") =>
        $"track:{track},side:{side},rpm:{rpm},enc:\"{encoding}\",len:{length}";

    /// <summary>A track block as bbc-fdc writes it</summary>
    static Track Block(int track, int side, string encoding, byte[] data, string rpm = "300.00") =>
        new(TrackMetadata(track, side, encoding, data.Length, rpm), data);

    /// <summary>Writes an image</summary>
    string Build(string header, params Track[] tracks)
    {
        List<byte> file = [.. Encoding.ASCII.GetBytes("RFI" + header)];

        foreach(Track track in tracks)
        {
            file.AddRange(Encoding.ASCII.GetBytes("{" + track.Metadata + "}"));
            file.AddRange(track.Data);
        }

        string path = Path.Combine(_folder, Guid.NewGuid().ToString("N") + ".rfi");
        File.WriteAllBytes(path, file.ToArray());

        return path;
    }

    /// <summary>Adds a run of samples at one level, splitting runs longer than a byte holds</summary>
    static void AddRun(List<byte> runs, uint length)
    {
        while(length > 0xFF)
        {
            // 255 samples at this level, none at the other
            runs.Add(0xFF);
            runs.Add(0x00);
            length -= 0xFF;
        }

        runs.Add((byte)length);
    }

    /// <summary>Run-length encoded samples of evenly spaced transitions, each a two sample high pulse</summary>
    static byte[] EvenTransitions(ulong samples, uint cell)
    {
        List<byte> runs = [];

        for(ulong t = 0; t + cell <= samples; t += cell)
        {
            AddRun(runs, cell - 2);
            AddRun(runs, 2);
        }

        return runs.ToArray();
    }

    static ZZZNoFilter Filter(string path)
    {
        ZZZNoFilter filter = new();
        filter.Open(path);

        return filter;
    }

    static Rfi Open(string path)
    {
        ZZZNoFilter filter = Filter(path);
        Rfi         image  = new();

        image.Identify(filter).Should().BeTrue();
        image.Open(filter).Should().Be(ErrorNumber.NoError);

        return image;
    }

    static uint[] IndexTicks(Rfi image, uint head, ushort track, uint capture = 0)
    {
        image.ReadFluxIndexCapture(head, track, 0, capture, out byte[] buffer).Should().Be(ErrorNumber.NoError);

        return FluxCodec.Decode(buffer);
    }

    static uint[] DataTicks(Rfi image, uint head, ushort track, uint capture = 0)
    {
        image.ReadFluxDataCapture(head, track, 0, capture, out byte[] buffer).Should().Be(ErrorNumber.NoError);

        return FluxCodec.Decode(buffer);
    }

    [Test]
    public void IdentifiesOnlyValidHeaders()
    {
        Track track = Block(0, 0, "rle", [3, 2]);

        new Rfi().Identify(Filter(Build(FILE_HEADER, track))).Should().BeTrue();

        // Keys and values quoted as in strict JSON
        new Rfi().Identify(Filter(Build("{\"tracks\":40,\"rate\":12500000}", track))).Should().BeTrue();

        // The file metadata alone: an image, with no tracks
        string path = Build(FILE_HEADER);
        new Rfi().Identify(Filter(path)).Should().BeTrue();
        new Rfi().Open(Filter(path)).Should().Be(ErrorNumber.NoData);

        // Another magic
        path = Build(FILE_HEADER, track);
        byte[] bytes = File.ReadAllBytes(path);
        bytes[2] = (byte)'X';
        File.WriteAllBytes(path, bytes);
        new Rfi().Identify(Filter(path)).Should().BeFalse();

        // No tracks, or none said
        new Rfi().Identify(Filter(Build("{tracks:0,sides:1,rate:12500000}", track))).Should().BeFalse();
        new Rfi().Identify(Filter(Build("{sides:1,rate:12500000}", track))).Should().BeFalse();
        new Rfi().Identify(Filter(Build("{tracks:abc,sides:1}", track))).Should().BeFalse();

        // Not followed by a track's metadata
        path = Path.Combine(_folder, "text.rfi");
        File.WriteAllBytes(path, Encoding.ASCII.GetBytes("RFI" + FILE_HEADER + "hello"));
        new Rfi().Identify(Filter(path)).Should().BeFalse();

        // Unterminated, or not text
        path = Path.Combine(_folder, "open.rfi");
        File.WriteAllBytes(path, Encoding.ASCII.GetBytes("RFI{tracks:80,sides:2"));
        new Rfi().Identify(Filter(path)).Should().BeFalse();

        path = Path.Combine(_folder, "binary.rfi");
        File.WriteAllBytes(path, [.. "RFI{tracks:80"u8, 0x00, .. "}"u8]);
        new Rfi().Identify(Filter(path)).Should().BeFalse();

        // The magic alone
        path = Path.Combine(_folder, "short.rfi");
        File.WriteAllBytes(path, "RFI"u8.ToArray());
        new Rfi().Identify(Filter(path)).Should().BeFalse();
    }

    [Test]
    public void DecodesRunLengthEncodedSamples()
    {
        // 3 low, 2 high: a transition at 3; 5 low, 4 high: one at 10; 255 + 0 + 2 low, 1 high: one at 271
        Rfi image = Open(Build(FILE_HEADER, Block(0, 0, "rle", [3, 2, 5, 4, 0xFF, 0x00, 0x02, 1])));

        DataTicks(image, 0, 0).Should().Equal(3, 7, 261);

        // Starting high: no transition at the start
        image = Open(Build(FILE_HEADER, Block(0, 0, "rle", [0, 4, 6, 1, 0, 2])));

        DataTicks(image, 0, 0).Should().Equal(10);
    }

    [Test]
    public void DecodesRawSamples()
    {
        // 0011 0001 1000 0000: transitions at 2 and 7
        Rfi image = Open(Build(FILE_HEADER, Block(0, 0, "raw", [0x31, 0x80])));

        DataTicks(image, 0, 0).Should().Equal(2, 5);

        // Starting high: 1001 0000, a transition at 3 only
        image = Open(Build(FILE_HEADER, Block(0, 0, "raw", [0x90])));

        DataTicks(image, 0, 0).Should().Equal(3);
    }

    [TestCase("{tracks:80,sides:1,rate:12500000}", "", 80000ul)]
    [TestCase("{tracks:80,sides:1,rate:25000000}", "", 40000ul)]
    [TestCase("{tracks:80,sides:1,rate:15625000}", "", 64000ul)]
    [TestCase("{tracks:80,sides:1}", "", 80000ul)]
    [TestCase("{tracks:80,sides:1,rate:12500000}", ",rate:3906250", 256000ul)]
    public void TakesTheResolutionFromTheRate(string header, string trackRate, ulong resolution)
    {
        Rfi image = Open(Build(header, new Track(TrackMetadata(0, 0, "rle", 2) + trackRate, [3, 2])));

        image.ReadFluxResolution(0, 0, 0, 0, out ulong indexResolution, out ulong dataResolution)
             .Should()
             .Be(ErrorNumber.NoError);

        indexResolution.Should().Be(resolution);
        dataResolution.Should().Be(resolution);

        image.GetAllFluxCaptures(out List<FluxCapture> captures).Should().Be(ErrorNumber.NoError);
        captures.Should().ContainSingle().Which.DataResolution.Should().Be(resolution);
    }

    [TestCase("300.00")]
    [TestCase("299.50")]
    [TestCase("300.40")]
    [TestCase(null)]
    public void PlacesIndexPulsesARevolutionApart(string rpm)
    {
        // bbc-fdc samples three revolutions in whole bytes from an index pulse
        const ulong samples = REVOLUTION / 8 * 8 * 3;

        byte[] data = EvenTransitions(samples, CELL);

        Track track = rpm is null
                          ? new Track($"track:0,side:0,enc:\"rle\",len:{data.Length}", data)
                          : Block(0, 0, "rle", data, rpm);

        Rfi image = Open(Build(FILE_HEADER, track));

        uint[] index = IndexTicks(image, 0, 0);

        double period = 12500000 * 60.0 / double.Parse(rpm ?? "300", CultureInfo.InvariantCulture);

        index.Should().HaveCount(4);
        index[0].Should().Be(0);
        index[1].Should().BeCloseTo((uint)Math.Round(period), 1);
        index.Skip(1).Sum(static t => (long)t).Should().BeLessThanOrEqualTo((long)samples);

        image.ReadFluxCapture(0, 0, 0, 0, out ulong indexResolution, out ulong dataResolution,
                              out byte[] indexBuffer, out byte[] dataBuffer)
             .Should()
             .Be(ErrorNumber.NoError);

        List<Revolution> revolutions = FluxTrack.Revolutions(dataResolution, FluxCodec.Decode(dataBuffer),
                                                             indexResolution, FluxCodec.Decode(indexBuffer));

        revolutions.Should().HaveCount(3);
    }

    [Test]
    public void ReadsMetadataAndListsCaptures()
    {
        string path = Build(FILE_HEADER,
                            Block(0, 0, "rle", [3, 2]),
                            Block(0, 1, "rle", [4, 2]),
                            new Track("track:1,side:0,rpm:300.00,enc:\"unknown\",len:0", []),
                            Block(1, 1, "raw", [0x0F]),
                            Block(1, 1, "rle", [5, 2]),
                            Block(2, 0, "rle", [6, 2]));

        // The last track is cut short
        byte[] bytes = File.ReadAllBytes(path);
        File.WriteAllBytes(path, bytes[..^1]);

        Rfi image = Open(path);

        image.Info.Cylinders.Should().Be(2);
        image.Info.Heads.Should().Be(2);
        image.Info.Application.Should().Be("bbc-fdc");
        image.Info.CreationTime.Should().Be(new DateTime(2018, 3, 2, 17, 0, 0, DateTimeKind.Local));
        image.Writable.Should().BeFalse();
        image.DeclaredTracks.Should().Be(80);
        image.DeclaredSides.Should().Be(2);

        image.GetAllFluxCaptures(out List<FluxCapture> captures).Should().Be(ErrorNumber.NoError);
        captures.Select(static c => ((int)c.Track, (int)c.Head, (int)c.CaptureIndex))
                .Should()
                .Equal((0, 0, 0), (0, 1, 0), (1, 1, 0), (1, 1, 1));

        image.CapturesLength(1, 1, 0, out uint length).Should().Be(ErrorNumber.NoError);
        length.Should().Be(2);
        image.CapturesLength(0, 1, 0, out length).Should().Be(ErrorNumber.NoError);
        length.Should().Be(0);
        image.SubTrackLength(1, 1, out byte subTracks).Should().Be(ErrorNumber.NoError);
        subTracks.Should().Be(1);
        image.SubTrackLength(0, 2, out _).Should().Be(ErrorNumber.OutOfRange);
        image.ReadFluxDataCapture(0, 0, 1, 0, out _).Should().Be(ErrorNumber.OutOfRange);
        image.ReadFluxDataCapture(0, 2, 0, 0, out _).Should().Be(ErrorNumber.OutOfRange);

        DataTicks(image, 1, 0).Should().Equal(4);
        DataTicks(image, 1, 1).Should().Equal(4);
        DataTicks(image, 1, 1, 1).Should().Equal(5);
    }
}