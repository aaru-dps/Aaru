// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FluxEngineTests.cs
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
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Core;
using Aaru.Filters;
using Aaru.Flux;
using Aaru.Images;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Images;

/// <summary>FluxEngine flux files built here from <c>fl2.proto</c> and the older SQLite layouts</summary>
[TestFixture]
[Category("Unit")]
public class FluxEngineTests
{
    const ulong TICK = 83333;

    string _folder;

    [SetUp]
    public void SetUp()
    {
        PluginBase.Init();
        _folder = Path.Combine(Path.GetTempPath(), "aaru-fluxengine-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
    }

    [TearDown]
    public void TearDown()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_folder, true);
    }

    static void Varint(List<byte> buffer, ulong value)
    {
        while(value >= 0x80)
        {
            buffer.Add((byte)(value | 0x80));
            value >>= 7;
        }

        buffer.Add((byte)value);
    }

    static void Field(List<byte> buffer, int field, ulong value)
    {
        Varint(buffer, (ulong)(field << 3));
        Varint(buffer, value);
    }

    static void Bytes(List<byte> buffer, int field, byte[] value)
    {
        Varint(buffer, (ulong)(field << 3 | 2));
        Varint(buffer, (ulong)value.Length);
        buffer.AddRange(value);
    }

    /// <summary>Builds an FL2 file: magic, version and a track message for each track</summary>
    string Fl2(ulong version, params (int track, int head, byte[][] reads)[] tracks)
    {
        List<byte> file = [];
        Field(file, 1, 0x466C7578);
        Field(file, 2, version);

        foreach((int track, int head, byte[][] reads) in tracks)
        {
            List<byte> message = [];
            Field(message, 1, (ulong)track);
            Field(message, 2, (ulong)head);

            foreach(byte[] read in reads) Bytes(message, 3, read);

            Bytes(file, 3, message.ToArray());
        }

        string path = Path.Combine(_folder, Guid.NewGuid().ToString("N") + ".flux");
        File.WriteAllBytes(path, file.ToArray());

        return path;
    }

    static FluxEngine Open(string path)
    {
        ZZZNoFilter filter = new();
        filter.Open(path);
        FluxEngine image = new();
        image.Identify(filter).Should().BeTrue();
        image.Open(filter).Should().Be(ErrorNumber.NoError);

        return image;
    }

    static (uint[] data, uint[] index) Capture(FluxEngine image, uint head, ushort track, uint capture)
    {
        image.ReadFluxCapture(head, track, 0, capture, out ulong indexResolution, out ulong dataResolution,
                              out byte[] index, out byte[] data)
             .Should()
             .Be(ErrorNumber.NoError);

        indexResolution.Should().Be(TICK);
        dataResolution.Should().Be(TICK);

        return (FluxCodec.Decode(data), FluxCodec.Decode(index));
    }

    [Test]
    public void Fl2_version_2_reads_transitions_and_index_pulses()
    {
        // 10 ticks and a transition; an index pulse 20 ticks later; 63 + 63 + 4 ticks and a transition marked with
        // an index pulse; then a transition at the same time as the one before
        byte[] read = [0x8A, 0x54, 0x3F, 0x3F, 0xC4, 0x80];

        FluxEngine image = Open(Fl2(2, (3, 1, [read, [0x85]])));

        image.Info.Version.Should().Be("FL2 2");
        image.Info.Cylinders.Should().Be(4);
        image.Info.Heads.Should().Be(2);

        image.CapturesLength(1, 3, 0, out uint captures).Should().Be(ErrorNumber.NoError);
        captures.Should().Be(2);

        (uint[] data, uint[] index) = Capture(image, 1, 3, 0);
        data.Should().Equal(10, 150, 0);
        index.Should().Equal(30, 130);

        Capture(image, 1, 3, 1).data.Should().Equal(5);

        image.GetAllFluxCaptures(out List<FluxCapture> all).Should().Be(ErrorNumber.NoError);
        all.Select(static c => (c.Head, c.Track, c.CaptureIndex))
           .Should()
           .Equal((1u, (ushort)3, 0u), (1u, (ushort)3, 1u));
    }

    [Test]
    public void Fl2_version_1_splits_reads_at_desync()
    {
        FluxEngine image = Open(Fl2(1, (0, 0, [[0x8A, 0x00, 0x00, 0x85, 0xC1, 0x00]])));

        image.Info.Version.Should().Be("FL2 1");
        image.CapturesLength(0, 0, 0, out uint captures).Should().Be(ErrorNumber.NoError);
        captures.Should().Be(2);
        Capture(image, 0, 0, 0).data.Should().Equal(10);
        Capture(image, 0, 0, 1).data.Should().Equal(5, 1);
        Capture(image, 0, 0, 1).index.Should().Equal(6);
    }

    [Test]
    public void Other_files_are_not_identified()
    {
        List<byte> unknownVersion = [];
        Field(unknownVersion, 1, 0x466C7578);
        Field(unknownVersion, 2, 3);
        unknownVersion.AddRange(new byte[16]);

        string other = Path.Combine(_folder, "other.flux");
        File.WriteAllBytes(other, unknownVersion.ToArray());

        string database = Path.Combine(_folder, "other.db");

        using(SqliteConnection connection = new($"Data Source={database}"))
        {
            connection.Open();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE things (track INTEGER, name TEXT);";
            command.ExecuteNonQuery();
        }

        foreach(string path in (string[])[other, database])
        {
            ZZZNoFilter filter = new();
            filter.Open(path);
            new FluxEngine().Identify(filter).Should().BeFalse();
        }
    }

    /// <summary>Builds a SQLite flux file as FluxEngine made them</summary>
    string Sqlite(int version, params (int track, int side, byte[] data, int compression)[] rows)
    {
        string path = Path.Combine(_folder, Guid.NewGuid().ToString("N") + ".flux");

        using SqliteConnection connection = new($"Data Source={path};Pooling=False");
        connection.Open();

        void Execute(string sql, params (string name, object value)[] parameters)
        {
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = sql;

            foreach((string name, object value) in parameters) command.Parameters.AddWithValue(name, value);

            command.ExecuteNonQuery();
        }

        if(version == 0)
        {
            Execute("CREATE TABLE rawdata (track INTEGER, side INTEGER, data BLOB, PRIMARY KEY(track, side));");

            foreach((int track, int side, byte[] data, _) in rows)
                Execute("INSERT INTO rawdata (track, side, data) VALUES (:track, :side, :data)", (":track", track),
                        (":side", side), (":data", data));
        }
        else
        {
            Execute("CREATE TABLE properties (key TEXT PRIMARY KEY, value TEXT);");
            Execute("CREATE TABLE zdata (track INTEGER, side INTEGER, data BLOB, compression INTEGER, " +
                    "PRIMARY KEY(track, side));");
            Execute("INSERT INTO properties (key, value) VALUES ('version', :version)", (":version", version));

            foreach((int track, int side, byte[] data, int compression) in rows)
                Execute("INSERT INTO zdata (track, side, data, compression) VALUES (:track, :side, :data, :c)",
                        (":track", track), (":side", side), (":data", data), (":c", compression));
        }

        return path;
    }

    static byte[] Deflate(byte[] data)
    {
        using MemoryStream output = new();

        using(ZLibStream zlib = new(output, CompressionLevel.Optimal, true)) zlib.Write(data);

        return output.ToArray();
    }

    [Test]
    public void Sqlite_version_3_reads_six_bit_bytecode_spanning_overflow_pages()
    {
        // Long enough to need overflow pages: transitions every 40 ticks, an index pulse at the first and every 5000
        byte[] read = new byte[100_000];

        for(int i = 0; i < read.Length; i++) read[i] = (byte)(0x80 | 40 | (i % 5000 == 0 ? 0x40 : 0));

        FluxEngine image = Open(Sqlite(3, (2, 0, read, 0), (2, 1, Deflate(read), 1)));

        image.Info.Version.Should().Be("SQLite 3");

        foreach(uint head in (uint[])[0, 1])
        {
            (uint[] data, uint[] index) = Capture(image, head, 2, 0);
            data.Should().HaveCount(read.Length).And.OnlyContain(static t => t == 40);
            index.Should().HaveCount(20);
            index[0].Should().Be(40);
            index.Skip(1).Should().OnlyContain(static t => t == 200_000);
        }
    }

    [Test]
    public void Sqlite_version_2_reads_opcodes()
    {
        FluxEngine image = Open(Sqlite(2, (0, 0, [10, 0x80, 0x7F, 3, 0x81, 0x80, 0x80], 0)));

        image.Info.Version.Should().Be("SQLite 2");
        (uint[] data, uint[] index) = Capture(image, 0, 0, 0);
        data.Should().Equal(10, 130, 0);
        index.Should().Equal(140);
    }

    [TestCase(0)]
    [TestCase(1)]
    public void Sqlite_versions_0_and_1_read_intervals(int version)
    {
        // The sampler's bytes: 0x80 for each 128 ticks without a transition
        FluxEngine image = Open(Sqlite(version, (1, 0, [10, 0x80, 0x80, 5, 0x30], 0),
                                      (2, 0, [10, 0xA0, 0x00], 0)));

        image.Info.Version.Should().Be($"SQLite {version}");
        Capture(image, 0, 1, 0).data.Should().Equal(10, 261, 48);

        // A read of the first sampler, one byte per transition
        Capture(image, 0, 2, 0).data.Should().Equal(10, 160, 256);
        Capture(image, 0, 1, 0).index.Should().BeEmpty();
    }

    /// <summary>Writes captures through the plugin and reads them back</summary>
    FluxEngine RoundTrip(MediaType mediaType, ulong resolution, params (uint head, ushort track, uint capture,
                                                                            uint[] data, uint[] index)[] captures)
    {
        string     path   = Path.Combine(_folder, Guid.NewGuid().ToString("N") + ".flux");
        FluxEngine writer = new();
        writer.Create(path, mediaType, [], 0, 0, 0, 0).Should().BeTrue();

        foreach((uint head, ushort track, uint capture, uint[] data, uint[] index) in captures)
        {
            writer.WriteFluxCapture(resolution, resolution, FluxCodec.Encode(index), FluxCodec.Encode(data), head,
                                    track, 0, capture)
                  .Should()
                  .Be(ErrorNumber.NoError);
        }

        writer.Close().Should().BeTrue();

        return Open(path);
    }

    [Test]
    public void Captures_in_fluxengine_ticks_round_trip_exactly()
    {
        uint[] data  = [10, 63, 126, 0, 5000, 1, 62];
        uint[] index = [0, 73, 0, 5200];
        uint[] other = [100, 200];

        FluxEngine image = RoundTrip(MediaType.DOS_35_DS_DD_9, TICK, (0, 0, 0, data, index), (1, 79, 0, data, []),
                                     (1, 79, 1, other, [50]));

        image.Info.Cylinders.Should().Be(80);
        Capture(image, 0, 0, 0).data.Should().Equal(data);

        // Index pulses at the same time are one
        Capture(image, 0, 0, 0).index.Should().Equal(0, 73, 5200);
        Capture(image, 1, 79, 0).data.Should().Equal(data);
        Capture(image, 1, 79, 1).data.Should().Equal(other);
        Capture(image, 1, 79, 1).index.Should().Equal(50);
    }

    [Test]
    public void Captures_at_other_resolutions_are_taken_to_fluxengine_ticks()
    {
        // 25 ns ticks: every transition 4 µs (48 FluxEngine ticks) apart, revolutions of 200 ms
        uint[] data  = Enumerable.Repeat(160u, 60000).ToArray();
        uint[] index = [1000, 8_000_000];

        FluxEngine image = RoundTrip(MediaType.DOS_525_DS_DD_9, 25000, (0, 0, 0, data, index));

        (uint[] read, uint[] pulses) = Capture(image, 0, 0, 0);
        read.Should().HaveCount(data.Length).And.OnlyContain(static t => t == 48);
        pulses.Should().Equal(300, 2_400_000);
    }

    [Test]
    public void Sub_tracks_cannot_be_written()
    {
        FluxEngine writer = new();
        writer.Create(Path.Combine(_folder, "sub.flux"), MediaType.Apple33SS, [], 0, 0, 0, 0).Should().BeTrue();

        writer.WriteFluxCapture(TICK, TICK, [], FluxCodec.Encode([10u]), 0, 1, 2, 0)
              .Should()
              .Be(ErrorNumber.NotSupported);

        writer.Close().Should().BeTrue();
    }
}