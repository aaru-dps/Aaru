// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : MfiTests.cs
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
using System.IO.Compression;
using System.Linq;
using System.Text;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Filters;
using Aaru.Flux;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Images;

/// <summary>
///     MAME floppy images: flux written and read back, both signatures, zones, sub-tracks and hard sectors
/// </summary>
[TestFixture]
[Category("Unit")]
public class MfiTests
{
    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-mfi-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    string _directory;

    /// <summary>A turn in MFI's angular units</summary>
    const uint TURN = 200_000_000;

    /// <summary>Intervals of a track's reversals, 2, 3 or 4 µs, as MFM double density at 300 rpm, in ns</summary>
    static uint[] Intervals(int seed, uint total = TURN - 10_000)
    {
        Random     random    = new(seed);
        List<uint> intervals = [];
        uint       time      = 0;

        while(true)
        {
            uint interval = (uint)random.Next(2, 5) * 1000;

            if(time + interval >= total) break;

            intervals.Add(interval);
            time += interval;
        }

        return intervals.ToArray();
    }

    MFI Create(out string path, MediaType mediaType = MediaType.Unknown)
    {
        path = Path.Combine(_directory, "test.mfi");
        MFI image = new();
        image.Create(path, mediaType, new Dictionary<string, string>(), 0, 0, 0, 0)
             .Should()
             .BeTrue(image.ErrorMessage);

        return image;
    }

    static MFI Open(string path)
    {
        ZZZNoFilter filter = new();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        MFI image = new();
        image.Identify(filter).Should().BeTrue();
        image.Open(filter).Should().Be(ErrorNumber.NoError);

        return image;
    }

    /// <summary>
    ///     A file as MAME writes it, from tracks of words given uncompressed; null tracks are unformatted
    /// </summary>
    static byte[] Build(string signature, uint cylinders, uint heads, uint formFactor, uint variant,
                        IReadOnlyList<uint[]> tracks)
    {
        using MemoryStream file = new();
        file.Write(Encoding.ASCII.GetBytes(signature.PadRight(16, '\0')));
        file.Write(BitConverter.GetBytes(cylinders));
        file.Write(BitConverter.GetBytes(heads));
        file.Write(BitConverter.GetBytes(formFactor));
        file.Write(BitConverter.GetBytes(variant));

        long       table  = file.Position;
        List<byte> data   = [];
        byte[]     entries = new byte[tracks.Count * 16];
        long       offset = table + entries.Length;

        for(int t = 0; t < tracks.Count; t++)
        {
            if(tracks[t] is null) continue;

            byte[] raw = tracks[t].SelectMany(BitConverter.GetBytes).ToArray();

            using MemoryStream compressed = new();

            using(ZLibStream zlib = new(compressed, CompressionLevel.Optimal, true)) zlib.Write(raw);

            byte[] packed = compressed.ToArray();
            BitConverter.GetBytes((uint)(offset + data.Count)).CopyTo(entries, t * 16);
            BitConverter.GetBytes((uint)packed.Length).CopyTo(entries, t * 16 + 4);
            BitConverter.GetBytes((uint)raw.Length).CopyTo(entries, t * 16 + 8);
            data.AddRange(packed);
        }

        file.Write(entries);
        file.Write(data.ToArray());

        return file.ToArray();
    }

    static uint[] Ticks(byte[] stream) => FluxCodec.Decode(stream);

    /// <summary>The end of the turn before it is read first, up to the index</summary>
    const uint LEAD_IN = TURN / 16;

    /// <summary>
    ///     The intervals of the turn of a capture, from the index, leaving out the lead-in and the overrun
    /// </summary>
    static uint[] Turn(byte[] stream)
    {
        List<uint> intervals = [];
        ulong      time      = 0;
        ulong      previous  = LEAD_IN;

        foreach(uint ticks in Ticks(stream))
        {
            time += ticks;

            if(time < LEAD_IN) continue;

            if(time >= LEAD_IN + TURN) break;

            intervals.Add((uint)(time - previous));
            previous = time;
        }

        return intervals.ToArray();
    }

    [Test]
    public void DoubleSidedDiskRoundTrips()
    {
        MFI image = Create(out string path, MediaType.DOS_35_DS_DD_9);

        for(ushort t = 0; t < 80; t++)
            for(uint h = 0; h < 2; h++)
                image.WriteFluxCapture(1000, 1000, FluxCodec.Encode([0, TURN]),
                                       FluxCodec.Encode(Intervals(t * 2 + (int)h)), h, t, 0, 0)
                     .Should()
                     .Be(ErrorNumber.NoError, image.ErrorMessage);

        image.Close().Should().BeTrue(image.ErrorMessage);

        // A 3.5" double density disk: "35  ", "DSDD"
        byte[] file = File.ReadAllBytes(path);
        Encoding.ASCII.GetString(file, 0, 16).Should().Be("MAMEFLOPPYIMAGE\0");
        Encoding.ASCII.GetString(file, 24, 8).Should().Be("35  DSDD");

        image = Open(path);
        image.Info.Cylinders.Should().Be(80);
        image.Info.Heads.Should().Be(2);
        image.GetAllFluxCaptures(out List<FluxCapture> captures).Should().Be(ErrorNumber.NoError);
        captures.Should().HaveCount(160);

        for(ushort t = 0; t < 80; t++)
            for(uint h = 0; h < 2; h++)
            {
                image.ReadFluxCapture(h, t, 0, 0, out ulong indexResolution, out ulong dataResolution,
                                      out byte[] index, out byte[] data)
                     .Should()
                     .Be(ErrorNumber.NoError);

                indexResolution.Should().Be(1000);
                dataResolution.Should().Be(1000);
                Ticks(index).Should().Equal(LEAD_IN, TURN);
                Turn(data).Should().Equal(Intervals(t * 2 + (int)h));
            }

        image.CapturesLength(0, 0, 0, out uint length).Should().Be(ErrorNumber.NoError);
        length.Should().Be(1);
        image.ReadFluxCapture(0, 0, 0, 1, out _, out _, out _, out _).Should().NotBe(ErrorNumber.NoError);
    }

    /// <summary>The first whole turn is placed in MFI's angles, whatever the capture's resolution and speed</summary>
    [Test]
    public void TurnIsScaledToAngles()
    {
        MFI image = Create(out string path);

        // 25 ns ticks, a turn of 166.66 ms (360 rpm) starting 1 ms into the capture, a second turn after it
        const uint start = 40_000;
        const uint turn  = 6_666_666;

        uint[]     intervals = [start + 100, 80, 80, 120, 80];
        List<uint> ticks     = [..intervals];
        uint       sum       = (uint)intervals.Sum(static i => i);

        while(sum < start + turn * 2)
        {
            ticks.Add(160);
            sum += 160;
        }

        image.WriteFluxCapture(25_000, 25_000, FluxCodec.Encode([start, turn, turn]), FluxCodec.Encode(ticks), 0, 0,
                               0, 0)
             .Should()
             .Be(ErrorNumber.NoError, image.ErrorMessage);

        image.Close().Should().BeTrue(image.ErrorMessage);

        Open(path).ReadFluxDataCapture(0, 0, 0, 0, out byte[] data).Should().Be(ErrorNumber.NoError);

        // Positions are the transitions' times from the index, as a fraction of the turn
        uint[] read = Turn(data);
        read[0].Should().Be((uint)Math.Round(100.0 * TURN / turn));
        read[1].Should().Be((uint)Math.Round(180.0 * TURN / turn) - read[0]);

        double last = read.Sum(static r => (double)r);
        last.Should().BeLessThan(TURN);
    }

    /// <summary>An 8" disk turns at 360 rpm: a tick lasts 1/200,000,000 of 1/6 s</summary>
    [Test]
    public void EightInchDisksTurnAt360Rpm()
    {
        string path = Path.Combine(_directory, "8.mfi");
        File.WriteAllBytes(path, Build("MAMEFLOPPYIMAGE", 1, 1, 0x20202038, 0x44445353, [[1000, 2000, 2000]]));

        MFI image = Open(path);
        image.ReadFluxResolution(0, 0, 0, 0, out ulong index, out ulong data).Should().Be(ErrorNumber.NoError);
        data.Should().Be(833);
        index.Should().Be(833);
    }

    /// <summary>Neutral and damaged zones have no reversals; the flux around them is kept</summary>
    [Test]
    public void ZonesAreReadAsNoFlux()
    {
        string path = Path.Combine(_directory, "zones.mfi");

        // Reversals at 1000 and 3000, a neutral zone from 4000 to 9000, reversals at 10000 and 12000, a damaged zone
        uint[] words =
        [
            1000, 2000, 1u << 28 | 1000, 3u << 28 | 5000, 1000, 2000, 2u << 28 | 1000, 3u << 28 | 1000
        ];

        File.WriteAllBytes(path, Build("MAMEFLOPPYIMAGE", 1, 1, 0, 0, [words]));

        Open(path).ReadFluxDataCapture(0, 0, 0, 0, out byte[] data).Should().Be(ErrorNumber.NoError);
        Turn(data).Should().Equal(1000u, 2000u, 7000u, 2000u);
    }

    /// <summary>
    ///     The old format stores cells with their level: a reversal where it changes, and at the start if the track
    ///     ends at the other level
    /// </summary>
    [Test]
    public void OldSignatureLevelsAreReversals()
    {
        string path = Path.Combine(_directory, "old.mfi");

        // A for 2000, B for 2000, B for 2000, neutral for 4000, A for 2000, B for 2000 until the end
        uint[] words =
        [
            2000, 1u << 28 | 2000, 1u << 28 | 2000, 2u << 28 | 4000, 2000, 1u << 28 | (TURN - 14000)
        ];

        File.WriteAllBytes(path, Build("MESSFLOPPYIMAGE", 1, 1, 0, 0, [words]));

        MFI image = Open(path);
        image.Info.Application.Should().Be("MESS");
        image.ReadFluxDataCapture(0, 0, 0, 0, out byte[] data).Should().Be(ErrorNumber.NoError);

        // At 0 (ends at B, starts at A), 2000 (A to B), 12000 (A to B after the zone)
        Turn(data).Should().Equal(0u, 2000u, 10000u);
    }

    [Test]
    public void UnformattedTracksHaveNoCapture()
    {
        string path = Path.Combine(_directory, "unformatted.mfi");
        File.WriteAllBytes(path, Build("MAMEFLOPPYIMAGE", 2, 1, 0, 0, [[1000, 2000], null]));

        MFI image = Open(path);
        image.GetAllFluxCaptures(out List<FluxCapture> captures).Should().Be(ErrorNumber.NoError);
        captures.Should().ContainSingle().Which.Track.Should().Be(0);
        image.CapturesLength(0, 1, 0, out uint length).Should().Be(ErrorNumber.NoError);
        length.Should().Be(0);
    }

    /// <summary>Half tracks are written at half resolution, read back at sub-track 2</summary>
    [Test]
    public void HalfTracksRoundTrip()
    {
        MFI image = Create(out string path);

        for(ushort t = 0; t < 35; t++)
            for(byte s = 0; s <= 2; s += 2)
                image.WriteFluxCapture(1000, 1000, FluxCodec.Encode([0, TURN]),
                                       FluxCodec.Encode(Intervals(t * 4 + s)), 0, t, s, 0)
                     .Should()
                     .Be(ErrorNumber.NoError, image.ErrorMessage);

        image.Close().Should().BeTrue(image.ErrorMessage);

        BitConverter.ToUInt32(File.ReadAllBytes(path), 16).Should().Be(35u | 1u << 30);

        image = Open(path);
        image.GetAllFluxCaptures(out List<FluxCapture> captures).Should().Be(ErrorNumber.NoError);
        captures.Should().HaveCount(70);
        image.SubTrackLength(0, 10, out byte length).Should().Be(ErrorNumber.NoError);
        length.Should().Be(2);
        image.ReadFluxDataCapture(0, 10, 2, 0, out byte[] data).Should().Be(ErrorNumber.NoError);
        Turn(data).Should().Equal(Intervals(42));
    }

    /// <summary>
    ///     A hard-sectored track starts at the first sector hole, with the index half a sector before the end; written
    ///     back it keeps that, with a variant telling the holes
    /// </summary>
    [Test]
    public void HardSectoredTracksRoundTrip()
    {
        string path = Path.Combine(_directory, "hard.mfi");

        // "525 ", "DS10": ten sectors
        File.WriteAllBytes(path, Build("MAMEFLOPPYIMAGE", 1, 2, 0x20353235, 0x30315344,
                                       [[4000, 4000, 8000], [2000, 2000]]));

        MFI image = Open(path);
        image.ReadFluxCapture(0, 0, 0, 0, out ulong indexResolution, out ulong dataResolution, out byte[] index,
                              out byte[] data)
             .Should()
             .Be(ErrorNumber.NoError);

        uint[] holes = Ticks(index);
        holes.Should().Equal(LEAD_IN, 20_000_000u, 20_000_000u, 20_000_000u, 20_000_000u, 20_000_000u, 20_000_000u,
                             20_000_000u, 20_000_000u, 20_000_000u, 10_000_000u, 10_000_000u);

        // Written again from that flux, the turn is the same
        string copy   = Path.Combine(_directory, "copy.mfi");
        MFI    output = new();
        output.Create(copy, MediaType.Unknown, new Dictionary<string, string>(), 0, 0, 0, 0).Should().BeTrue();

        output.WriteFluxCapture(indexResolution, dataResolution, index, data, 0, 0, 0, 0)
              .Should()
              .Be(ErrorNumber.NoError, output.ErrorMessage);

        image.ReadFluxCapture(1, 0, 0, 0, out indexResolution, out dataResolution, out index, out data);
        output.WriteFluxCapture(indexResolution, dataResolution, index, data, 1, 0, 0, 0)
              .Should()
              .Be(ErrorNumber.NoError);
        output.Close().Should().BeTrue(output.ErrorMessage);

        Encoding.ASCII.GetString(File.ReadAllBytes(copy), 28, 4).Should().Be("DS10");

        image = Open(copy);
        image.ReadFluxCapture(0, 0, 0, 0, out _, out _, out byte[] index2, out byte[] data2)
             .Should()
             .Be(ErrorNumber.NoError);

        Ticks(index2).Should().Equal(holes);
        Turn(data2).Should().Equal(4000u, 4000u, 8000u);
    }

    [Test]
    public void SecondCaptureOfATrackIsRefused()
    {
        MFI image = Create(out _);

        image.WriteFluxCapture(1000, 1000, FluxCodec.Encode([0, TURN]), FluxCodec.Encode(Intervals(1)), 0, 0, 0, 0)
             .Should()
             .Be(ErrorNumber.NoError);

        image.WriteFluxCapture(1000, 1000, FluxCodec.Encode([0, TURN]), FluxCodec.Encode(Intervals(2)), 0, 0, 0, 1)
             .Should()
             .Be(ErrorNumber.NotSupported);

        image.WriteFluxCapture(1000, 1000, FluxCodec.Encode([0, TURN]), FluxCodec.Encode(Intervals(2)), 2, 0, 0, 0)
             .Should()
             .Be(ErrorNumber.NotSupported);

        image.WriteFluxCapture(1000, 1000, FluxCodec.Encode([0]), FluxCodec.Encode(Intervals(2)), 0, 1, 0, 0)
             .Should()
             .Be(ErrorNumber.NotSupported, "a capture without a whole turn cannot be placed");
    }

    [Test]
    public void IdentifyIsStrict()
    {
        string path = Path.Combine(_directory, "bad.mfi");
        MFI    image = new();

        File.WriteAllBytes(path, Build("MAMEFLOPPYIMAGX", 1, 1, 0, 0, [[1000]]));
        image.Identify(Filter(path)).Should().BeFalse();

        File.WriteAllBytes(path, Build("MAMEFLOPPYIMAGE", 85, 1, 0, 0, [[1000]]));
        image.Identify(Filter(path)).Should().BeFalse("MAME loads at most 84 cylinders");

        File.WriteAllBytes(path, Build("MAMEFLOPPYIMAGE", 1 | 3u << 30, 1, 0, 0, [[1000]]));
        image.Identify(Filter(path)).Should().BeFalse("resolution 3 does not exist");

        File.WriteAllBytes(path, Build("MAMEFLOPPYIMAGE", 1, 3, 0, 0, [[1000]]));
        image.Identify(Filter(path)).Should().BeFalse("MAME loads at most two heads");

        File.WriteAllBytes(path, Build("MESSFLOPPYIMAGE", 1, 1, 0, 0, [[1000]]));
        image.Identify(Filter(path)).Should().BeTrue();
    }

    static ZZZNoFilter Filter(string path)
    {
        ZZZNoFilter filter = new();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        return filter;
    }
}