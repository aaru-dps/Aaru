// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : SuperCardProTests.cs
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
using Aaru.CommonTypes.Structs;
using Aaru.Core;
using Aaru.Filters;
using Aaru.Flux;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;
using ImageInfo = Aaru.CommonTypes.Structs.ImageInfo;

namespace Aaru.Tests.Unit.Images;

/// <summary>SuperCard Pro images built here from the specification, read and written by the plugin</summary>
[TestFixture]
[Category("Unit")]
public class SuperCardProTests
{
    string _folder;

    [SetUp]
    public void SetUp()
    {
        PluginBase.Init();
        _folder = Path.Combine(Path.GetTempPath(), "aaru-scp-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_folder, true);

    /// <summary>One revolution of a track: index time and the 16-bit cells, as the file stores them</summary>
    sealed record Revolution(uint IndexTime, ushort[] Cells);

    /// <summary>Builds an SCP file following the specification</summary>
    /// <param name="type">Disk type (byte 0x04)</param>
    /// <param name="flags">Flags (byte 0x08)</param>
    /// <param name="heads">Heads (byte 0x0A)</param>
    /// <param name="tracks">
    ///     Track data header entry number, with the track number its header carries and its revolutions
    /// </param>
    /// <param name="tail">Bytes appended after the flux data, given the offset they start at</param>
    string Build(byte type, byte flags, byte heads, IReadOnlyDictionary<int, (byte number, Revolution[] revs)> tracks,
                 Func<int, byte[]> tail = null)
    {
        byte revolutions = (byte)tracks.Values.First().revs.Length;
        List<byte> file = [.. "SCP"u8.ToArray(), 0x22, type, revolutions];
        file.Add((byte)tracks.Keys.Min());
        file.Add((byte)tracks.Keys.Max());
        file.AddRange([flags, 0, heads, 0, 0, 0, 0, 0]);
        file.AddRange(new byte[168 * 4]);

        foreach(KeyValuePair<int, (byte number, Revolution[] revs)> track in tracks.OrderBy(static t => t.Key))
        {
            int tdh = file.Count;
            byte[] offset = BitConverter.GetBytes((uint)tdh);

            for(int i = 0; i < 4; i++) file[0x10 + track.Key * 4 + i] = offset[i];

            file.AddRange([.. "TRK"u8.ToArray(), track.Value.number]);
            uint data = (uint)(4 + 12 * track.Value.revs.Length);

            foreach(Revolution rev in track.Value.revs)
            {
                file.AddRange(BitConverter.GetBytes(rev.IndexTime));
                file.AddRange(BitConverter.GetBytes((uint)rev.Cells.Length));
                file.AddRange(BitConverter.GetBytes(data));
                data += (uint)rev.Cells.Length * 2;
            }

            foreach(ushort cell in track.Value.revs.SelectMany(static r => r.Cells))
            {
                file.Add((byte)(cell >> 8));
                file.Add((byte)cell);
            }
        }

        if(tail != null) file.AddRange(tail(file.Count));

        uint sum = 0;

        for(int i = 0x10; i < file.Count; i++) sum += file[i];

        byte[] checksum = BitConverter.GetBytes(sum);

        for(int i = 0; i < 4; i++) file[0x0C + i] = checksum[i];

        string path = Path.Combine(_folder, Guid.NewGuid().ToString("N") + ".scp");
        File.WriteAllBytes(path, file.ToArray());

        return path;
    }

    static SuperCardPro Open(string path)
    {
        ZZZNoFilter filter = new();
        filter.Open(path);
        SuperCardPro image = new();
        image.Open(filter).Should().Be(ErrorNumber.NoError);

        return image;
    }

    static Dictionary<int, (byte number, Revolution[] revs)> OneTrack(int entry, params ushort[] cells) => new()
    {
        [entry] = ((byte)entry, [new Revolution((uint)cells.Sum(static c => c == 0 ? 65536 : c), cells)])
    };

    [Test]
    public void Disk_types_without_a_media_type_still_open()
    {
        // Tandy TRS-80 DSDD, TI-99/4A, Amstrad CPC: the flux does not depend on the disk type
        foreach(byte type in new byte[] { 0x43, 0x50, 0x70, 0x12, 0x17, 0x21, 0x60 })
        {
            SuperCardPro image = Open(Build(type, 0x01, 0, OneTrack(0, 100, 200, 300)));

            image.ReadFluxCapture(0, 0, 0, 0, out _, out _, out _, out byte[] data).Should().Be(ErrorNumber.NoError);
            FluxCodec.Decode(data).Should().Equal(100, 200, 300);
        }
    }

    [Test]
    public void Heads_byte_makes_the_image_single_sided()
    {
        SuperCardPro image = Open(Build(0x80, 0x01, 1, OneTrack(0, 100)));

        image.Info.Heads.Should().Be(1);
    }

    static Dictionary<int, (byte number, Revolution[] revs)> Tracks(params int[] entries) =>
        entries.ToDictionary(static e => e,
                             static e => ((byte)e, new[] { new Revolution(1000 + (uint)e, [(ushort)(1000 + e)]) }));

    static List<(uint head, ushort track, byte subTrack)> Locations(SuperCardPro image)
    {
        image.GetAllFluxCaptures(out List<FluxCapture> captures).Should().Be(ErrorNumber.NoError);

        return captures.Select(static c => (c.Head, c.Track, c.SubTrack)).ToList();
    }

    [Test]
    public void Tracks_outside_the_image_are_not_found()
    {
        SuperCardPro image = Open(Build(0x80, 0x01, 0, Tracks(0, 1, 2)));

        // Head 2 track 0 would be entry 2 (head 0 track 1), track 128 would wrap to entry 0
        image.ReadFluxCapture(2, 0, 0, 0, out _, out _, out _, out _).Should().Be(ErrorNumber.OutOfRange);
        image.ReadFluxCapture(0, 128, 0, 0, out _, out _, out _, out _).Should().Be(ErrorNumber.OutOfRange);
        image.ReadFluxDataCapture(1, 1, 0, 0, out _).Should().Be(ErrorNumber.OutOfRange);
        image.ReadFluxCapture(0, 0, 1, 0, out _, out _, out _, out _).Should().Be(ErrorNumber.OutOfRange);

        image.CapturesLength(1, 1, 0, out uint length).Should().Be(ErrorNumber.NoError);
        length.Should().Be(0);
        image.CapturesLength(1, 0, 0, out length).Should().Be(ErrorNumber.NoError);
        length.Should().Be(1);
    }

    [Test]
    public void Single_sided_images_skip_every_other_entry()
    {
        SuperCardPro image = Open(Build(0x80, 0x01, 2, Tracks(1, 3, 5)));

        Locations(image).Should().Equal((1u, (ushort)0, (byte)0), (1u, (ushort)1, (byte)0), (1u, (ushort)2, (byte)0));
        image.ReadFluxDataCapture(1, 2, 0, 0, out byte[] data).Should().Be(ErrorNumber.NoError);
        FluxCodec.Decode(data).Should().Equal(1005);
    }

    [Test]
    public void Legacy_single_sided_images_number_tracks_one_after_another()
    {
        SuperCardPro image = Open(Build(0x80, 0x01, 1, Tracks(0, 1, 2, 3)));

        Locations(image).Should().HaveCount(4).And.OnlyContain(static l => l.head == 0 && l.subTrack == 0);
        image.ReadFluxDataCapture(0, 3, 0, 0, out byte[] data).Should().Be(ErrorNumber.NoError);
        FluxCodec.Decode(data).Should().Equal(1003);
    }

    [Test]
    public void Commodore_single_sided_images_hold_half_tracks()
    {
        SuperCardPro image = Open(Build(0x00, 0x01, 1, Tracks(0, 1, 2)));

        // Sub-tracks are quarter steps, as in A2R
        Locations(image).Should().Equal((0u, (ushort)0, (byte)0), (0u, (ushort)0, (byte)2), (0u, (ushort)1, (byte)0));
        image.ReadFluxDataCapture(0, 0, 2, 0, out byte[] data).Should().Be(ErrorNumber.NoError);
        FluxCodec.Decode(data).Should().Equal(1001);
        image.SubTrackLength(0, 0, out byte subTracks).Should().Be(ErrorNumber.NoError);
        subTracks.Should().Be(3);
    }

    /// <summary>A timestamp, then the strings and the extension footer</summary>
    static byte[] Tail(int    start,  string timestamp, string application, string manufacturer, string model,
                       string serial, byte applicationVersion, byte hardwareVersion, byte firmwareVersion,
                       long   created)
    {
        List<byte> tail = [];

        if(timestamp != null) tail.AddRange(System.Text.Encoding.ASCII.GetBytes(timestamp));

        uint String(string value)
        {
            if(value is null) return 0;

            uint   offset = (uint)(start + tail.Count);
            byte[] bytes  = System.Text.Encoding.UTF8.GetBytes(value);
            tail.AddRange(BitConverter.GetBytes((ushort)bytes.Length));
            tail.AddRange(bytes);
            tail.Add(0);

            return offset;
        }

        uint[] offsets = [String(manufacturer), String(model), String(serial), 0, String(application), 0];

        foreach(uint offset in offsets) tail.AddRange(BitConverter.GetBytes(offset));

        tail.AddRange(BitConverter.GetBytes(created));
        tail.AddRange(BitConverter.GetBytes(created));
        tail.AddRange([applicationVersion, hardwareVersion, firmwareVersion, 0x16]);
        tail.AddRange("FPCS"u8.ToArray());

        return tail.ToArray();
    }

    [Test]
    public void Footer_gives_the_drive_and_the_application()
    {
        SuperCardPro image = Open(Build(0x80,
                                        0x21,
                                        0,
                                        OneTrack(0, 100),
                                        start => Tail(start, null, "Greaseweazle 1.21", "TEAC", "FD-55GFR", "1234",
                                                      0, 0x15, 0x12, 1_700_000_000)));

        image.Info.Application.Should().Be("Greaseweazle 1.21");
        image.Info.ApplicationVersion.Should().BeNull("version 0 means the name carries it");
        image.Info.Version.Should().Be("1.6");
        image.Info.CreationTime.Should().Be(DateTimeOffset.FromUnixTimeSeconds(1_700_000_000).UtcDateTime);

        Aaru.CommonTypes.AaruMetadata.DumpHardware drive = image.DumpHardware.Should().ContainSingle().Subject;
        drive.Manufacturer.Should().Be("TEAC");
        drive.Model.Should().Be("FD-55GFR");
        drive.Serial.Should().Be("1234");
        drive.Revision.Should().Be("1.5");
        drive.Firmware.Should().Be("1.2");
        drive.Software.Name.Should().Be("Greaseweazle 1.21");
    }

    [Test]
    public void Timestamp_without_footer_is_the_creation_time()
    {
        SuperCardPro image =
            Open(Build(0x80, 0x01, 0, OneTrack(0, 100), static _ => "1/31/2021 6:24:40 PM"u8.ToArray()));

        image.Info.CreationTime.Should().Be(new DateTime(2021, 1, 31, 18, 24, 40));
        image.Info.Application.Should().Be("SuperCardPro");
        image.Info.ApplicationVersion.Should().Be("2.2");
    }

    /// <summary>Writes captures with the plugin, as image conversion does</summary>
    string Write(MediaType mediaType,
                 params (uint head, ushort track, byte subTrack, ulong resolution, uint[] index, uint[] data)[]
                     captures)
    {
        string       path  = Path.Combine(_folder, Guid.NewGuid().ToString("N") + ".scp");
        SuperCardPro image = new();
        image.Create(path, mediaType, new Dictionary<string, string>(), 0, 0, 0, 0).Should().BeTrue();

        image.SetImageInfo(new ImageInfo
             {
                 Application        = "Aaru",
                 ApplicationVersion = "6.1.0-alpha.1"
             })
             .Should()
             .BeTrue();

        foreach((uint head, ushort track, byte subTrack, ulong resolution, uint[] index, uint[] data) capture in
                captures)
        {
            image.WriteFluxCapture(capture.resolution,
                                   capture.resolution,
                                   FluxCodec.Encode(capture.index),
                                   FluxCodec.Encode(capture.data),
                                   capture.head,
                                   capture.track,
                                   capture.subTrack,
                                   0)
                 .Should()
                 .Be(ErrorNumber.NoError);
        }

        image.Close().Should().BeTrue();

        return path;
    }

    static uint[] Repeat(uint value, int count) => Enumerable.Repeat(value, count).ToArray();

    [Test]
    public void Writing_over_a_larger_file_leaves_none_of_it()
    {
        string path = Path.Combine(_folder, "old.scp");
        File.WriteAllBytes(path, Enumerable.Repeat((byte)0xAA, 1024 * 1024).ToArray());

        SuperCardPro image = new();
        image.Create(path, MediaType.Unknown, new Dictionary<string, string>(), 0, 0, 0, 0).Should().BeTrue();
        image.SetImageInfo(new ImageInfo { ApplicationVersion = "6.1" }).Should().BeTrue();

        image.WriteFluxCapture(25000, 25000, FluxCodec.Encode([0, 1000]), FluxCodec.Encode(Repeat(100, 10)), 0, 0, 0,
                               0)
             .Should()
             .Be(ErrorNumber.NoError);

        image.Close().Should().BeTrue();

        new FileInfo(path).Length.Should().BeLessThan(4096);
        Open(path).VerifyMediaImage().Should().BeTrue();
    }

    [Test]
    public void Captures_at_25ns_round_trip_exactly()
    {
        uint[] flux  = [.. Repeat(80, 100), 70000, 65536, 131072, 131073, 1, .. Repeat(120, 50)];
        uint   total = (uint)flux.Sum(static f => (long)f);

        string path = Write(MediaType.Unknown,
                            (0, 0, 0, 25000, [0, 5000, total - 5000], flux),
                            (1, 0, 0, 25000, [0, 6000, 7000, total - 13000], [.. Repeat(100, 200), 300]));

        SuperCardPro image = Open(path);
        image.VerifyMediaImage().Should().BeTrue();
        image.Header.revolutions.Should().Be(2, "both tracks have two revolutions");
        image.Header.flags.Should().HaveFlag(SuperCardPro.ScpFlags.StartsAtIndex);

        image.ReadFluxCapture(0,
                              0,
                              0,
                              0,
                              out ulong indexResolution,
                              out ulong dataResolution,
                              out byte[] index,
                              out byte[] data)
             .Should()
             .Be(ErrorNumber.NoError);

        indexResolution.Should().Be(25000);
        dataResolution.Should().Be(25000);
        FluxCodec.Decode(index).Should().Equal(0, 5000, total - 5000);

        // 65536 cannot be stored (0x0000 adds 65536 to the next cell, that cannot be 0): a tick goes to the next one
        FluxCodec.Decode(data)
                 .Should()
                 .Equal([.. Repeat(80, 100), 70000, 65535, 131073, 131073, 1, .. Repeat(120, 50)]);

        // The second track had three revolutions, the last one is left out
        image.ReadFluxCapture(1, 0, 0, 0, out _, out _, out index, out data).Should().Be(ErrorNumber.NoError);
        FluxCodec.Decode(index).Should().Equal(0, 6000, 7000);
        FluxCodec.Decode(data).Sum(static t => (long)t).Should().Be(13000);

        // Each revolution has the transitions until its index pulse
        image.ScpTracks[0].Entries.Select(static e => e.trackLength).Should().Equal(62, 98);
    }

    [Test]
    public void Flux_after_the_last_index_stays_in_the_last_revolution()
    {
        string path = Write(MediaType.Unknown, (0, 5, 0, 25000, [0, 1000], Repeat(110, 10)));

        SuperCardPro image = Open(path);

        image.ReadFluxCapture(0, 5, 0, 0, out _, out _, out byte[] index, out byte[] data)
             .Should()
             .Be(ErrorNumber.NoError);

        FluxCodec.Decode(index).Should().Equal(0, 1000);
        FluxCodec.Decode(data).Should().Equal(Repeat(110, 10));
    }

    [Test]
    public void Other_resolutions_are_taken_to_25ns_without_adding_up_errors()
    {
        // KryoFlux-like: 41.619ns ticks, capture started before the first index pulse
        const ulong kryoFlux = 41619;
        uint[]      flux     = Repeat(48, 2000);
        uint[]      pulses   = [1000, 40000, 40000];

        string path = Write(MediaType.Unknown, (0, 0, 0, kryoFlux, pulses, flux));

        SuperCardPro image = Open(path);

        image.ReadFluxCapture(0, 0, 0, 0, out _, out ulong resolution, out byte[] index, out byte[] data)
             .Should()
             .Be(ErrorNumber.NoError);

        resolution.Should().Be(25000);

        uint[] scpIndex = FluxCodec.Decode(index);
        scpIndex.Should().HaveCount(3);
        scpIndex[0].Should().Be(0, "SCP revolutions start at the index pulse");

        for(int i = 1; i < 3; i++)
            ((double)scpIndex[i] * 25000).Should().BeApproximately(40000 * kryoFlux, 25000);

        // Transitions before the first pulse are left out, the rest keep their time from it within a tick: half a
        // tick rounding the transition, half a tick rounding the pulse
        uint[] scpFlux = FluxCodec.Decode(data);
        const int dropped = 1000 / 48;
        scpFlux.Should().HaveCount(flux.Length - dropped);

        ulong original = (dropped + 1) * 48 * kryoFlux - 1000 * kryoFlux;
        ulong written  = 0;

        for(int i = 0; i < scpFlux.Length; i++)
        {
            written += scpFlux[i] * 25000UL;

            ((double)written).Should().BeApproximately(original, 25000);

            original += 48 * kryoFlux;
        }
    }

    [Test]
    public void Single_sided_captures_set_the_heads_byte()
    {
        SuperCardPro image = Open(Write(MediaType.Unknown,
                                        (1, 0, 0, 25000, [0, 1000], Repeat(100, 10)),
                                        (1, 1, 0, 25000, [0, 1000], Repeat(100, 10))));

        image.Header.heads.Should().Be(2);
        image.Header.start.Should().Be(1);
        image.Header.end.Should().Be(3);
        Locations(image).Should().Equal((1u, (ushort)0, (byte)0), (1u, (ushort)1, (byte)0));

        image = Open(Write(MediaType.Unknown, (0, 3, 0, 25000, [0, 1000], Repeat(100, 10))));
        image.Header.heads.Should().Be(1);
        Locations(image).Should().Equal((0u, (ushort)3, (byte)0));
    }

    [Test]
    public void Captures_that_do_not_fit_are_refused()
    {
        string       path  = Path.Combine(_folder, "refused.scp");
        SuperCardPro image = new();
        image.Create(path, MediaType.Unknown, new Dictionary<string, string>(), 0, 0, 0, 0).Should().BeTrue();
        image.SetImageInfo(new ImageInfo { ApplicationVersion = "6.1" }).Should().BeTrue();

        byte[] index = FluxCodec.Encode([0, 1000]);
        byte[] data  = FluxCodec.Encode(Repeat(100, 10));

        image.WriteFluxCapture(25000, 25000, index, data, 0, 84, 0, 0).Should().Be(ErrorNumber.NotSupported);
        image.WriteFluxCapture(25000, 25000, index, data, 2, 0, 0, 0).Should().Be(ErrorNumber.NotSupported);
        image.WriteFluxCapture(25000, 25000, index, data, 0, 0, 1, 0).Should().Be(ErrorNumber.NotSupported);
        image.WriteFluxCapture(25000, 0, index, data, 0, 0, 0, 0).Should().Be(ErrorNumber.InvalidArgument);
        image.WriteFluxCapture(25000, 25000, index, data, 0, 0, 0, 0).Should().Be(ErrorNumber.NoError);
        image.WriteFluxCapture(25000, 25000, index, data, 0, 0, 0, 1).Should().Be(ErrorNumber.NotSupported);
        image.Close().Should().BeTrue();

        Open(path).VerifyMediaImage().Should().BeTrue();
    }

    [Test]
    public void Media_type_gives_the_disk_type()
    {
        (MediaType mediaType, SuperCardPro.ScpDiskType type)[] cases =
        [
            (MediaType.DOS_525_HD, SuperCardPro.ScpDiskType.PC12M),
            (MediaType.DOS_35_HD, SuperCardPro.ScpDiskType.PC144M),
            (MediaType.DOS_35_DS_DD_9, SuperCardPro.ScpDiskType.PC720K),
            (MediaType.CBM_AMIGA_35_DD, SuperCardPro.ScpDiskType.CommodoreAmiga),
            (MediaType.AppleSonyDS, SuperCardPro.ScpDiskType.Apple800K),
            (MediaType.ATARI_35_DS_DD, SuperCardPro.ScpDiskType.AtariSTDS),
            (MediaType.RX50, SuperCardPro.ScpDiskType.Generic720K)
        ];

        foreach((MediaType mediaType, SuperCardPro.ScpDiskType type) in cases)
        {
            SuperCardPro image = Open(Write(mediaType, (0, 0, 0, 25000, [0, 1000], Repeat(100, 10))));

            image.Header.type.Should().Be(type, mediaType.ToString());
        }
    }

    [Test]
    public void Commodore_half_tracks_are_written_to_odd_entries()
    {
        SuperCardPro image = Open(Write(MediaType.CBM_1540,
                                        (0, 0, 0, 25000, [0, 1000], Repeat(100, 10)),
                                        (0, 0, 2, 25000, [0, 1000], Repeat(50, 20)),
                                        (0, 1, 0, 25000, [0, 1000], Repeat(200, 5))));

        image.Header.type.Should().Be(SuperCardPro.ScpDiskType.Commodore64);
        image.Header.heads.Should().Be(1);
        image.ScpTracks.Keys.Should().Equal(0, 1, 2);
        Locations(image).Should().Equal((0u, (ushort)0, (byte)0), (0u, (ushort)0, (byte)2), (0u, (ushort)1, (byte)0));
        image.ReadFluxDataCapture(0, 0, 2, 0, out byte[] data).Should().Be(ErrorNumber.NoError);
        FluxCodec.Decode(data).Should().Equal(Repeat(50, 20));
    }

    [Test]
    public void Written_images_carry_the_footer_and_the_flags()
    {
        string       path  = Path.Combine(_folder, "footer.scp");
        SuperCardPro image = new();
        image.Create(path, MediaType.DOS_525_HD, new Dictionary<string, string>(), 0, 0, 0, 0).Should().BeTrue();

        image.SetImageInfo(new ImageInfo
             {
                 Application        = "Aaru",
                 ApplicationVersion = "6.1.0-alpha.1+abcdef",
                 Creator            = "Tester",
                 Comments           = "Ñandú",
                 DriveManufacturer  = "TEAC",
                 DriveModel         = "FD-55GFR",
                 DriveSerialNumber  = "1234"
             })
             .Should()
             .BeTrue();

        // 360 RPM: 166.67ms revolutions; cylinder 79 of a 5.25" disk needs a 96 TPI drive
        foreach(ushort track in new ushort[] { 0, 79 })
        {
            image.WriteFluxCapture(25000,
                                   25000,
                                   FluxCodec.Encode([0, 6_666_667]),
                                   FluxCodec.Encode(Repeat(66_667, 100)),
                                   0,
                                   track,
                                   0,
                                   0)
                 .Should()
                 .Be(ErrorNumber.NoError);
        }

        image.Close().Should().BeTrue();

        byte[] file = File.ReadAllBytes(path);
        file[3].Should().Be(0, "the version is in the footer");
        System.Text.Encoding.ASCII.GetString(file[^4..]).Should().Be("FPCS");

        SuperCardPro written = Open(path);
        written.VerifyMediaImage().Should().BeTrue();

        written.Header.flags.Should()
               .Be(SuperCardPro.ScpFlags.StartsAtIndex        |
                   SuperCardPro.ScpFlags.Tpi                  |
                   SuperCardPro.ScpFlags.Rpm                  |
                   SuperCardPro.ScpFlags.HasFooter            |
                   SuperCardPro.ScpFlags.CreatedByOtherDevice);

        written.Info.Application.Should().Be("Aaru");
        written.Info.ApplicationVersion.Should().Be("6.1");
        written.Info.Version.Should().Be("1.6");
        written.Info.Creator.Should().Be("Tester");
        written.Info.Comments.Should().Be("Ñandú");
        written.Info.DriveManufacturer.Should().Be("TEAC");
        written.Info.DriveModel.Should().Be("FD-55GFR");
        written.Info.DriveSerialNumber.Should().Be("1234");
        written.Info.CreationTime.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(1));
    }
}