// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : HxCStreamTests.cs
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
using Aaru.Checksums;
using Aaru.CommonTypes;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Compression;
using Aaru.Core;
using Aaru.Filters;
using Aaru.Flux;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;
using Directory = System.IO.Directory;
using File = System.IO.File;
using ImageInfo = Aaru.CommonTypes.Structs.ImageInfo;

namespace Aaru.Tests.Unit.Images;

[TestFixture]
[Category("Unit")]
public class HxCStreamTests
{
    /// <summary>Pauline's sample periods, 25 and 50 MHz, in picoseconds</summary>
    const ulong RESOLUTION_25MHZ = 40_000;
    const ulong RESOLUTION_50MHZ = 20_000;

    /// <summary>I/O samples of a chunk as Pauline cuts its captures</summary>
    const int IO_SAMPLES_PER_CHUNK = 195_312;

    string _folder;

    [SetUp]
    public void SetUp()
    {
        PluginBase.Init();
        _folder = Path.Combine(Path.GetTempPath(), "aaru-hxcstream-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_folder, true);

    static HxCStream Open(string path)
    {
        ZZZNoFilter filter = new();
        filter.Open(path);
        HxCStream image = new();
        image.Identify(filter).Should().BeTrue();
        image.Open(filter).Should().Be(ErrorNumber.NoError);

        return image;
    }

    /// <summary>
    ///     Intervals of every size a flux value has (one to four bytes, and their limits), as many as fill several
    ///     chunks of Pauline's 25 MHz captures
    /// </summary>
    static uint[] Flux(int count)
    {
        Random random  = new(1234);
        uint[] ticks   = new uint[count];
        uint[] special = [1, 0x7F, 0x80, 0x3FFF, 0x4000, 0x1FFFFF, 0x200000];

        for(int i = 0; i < count; i++)
            ticks[i] = i % 49_999 < special.Length ? special[i % 49_999] : (uint)random.Next(40, 300);

        return ticks;
    }

    /// <summary>Writes captures given as (head, track, capture, flux, index) and closes the image</summary>
    static void Write(string path, ulong resolution, IEnumerable<(uint head, ushort track, uint capture, uint[] flux,
                                                                  uint[] index)> captures, ImageInfo info = default,
                      List<DumpHardware> hardware = null)
    {
        HxCStream writer = new();

        writer.Create(path, MediaType.Unknown, [], 0, 0, 0, 512).Should().BeTrue(writer.ErrorMessage);
        writer.SetImageInfo(info);

        foreach((uint head, ushort track, uint capture, uint[] flux, uint[] index) in captures)
        {
            writer.WriteFluxCapture(resolution, resolution, FluxCodec.Encode(index), FluxCodec.Encode(flux), head,
                                    track, 0, capture)
                  .Should()
                  .Be(ErrorNumber.NoError, writer.ErrorMessage);
        }

        if(hardware is not null) writer.SetDumpHardware(hardware);

        writer.Close().Should().BeTrue(writer.ErrorMessage);
    }

    /// <summary>The chunks of a file: their packets by type, as (type, payload bytes after the type and size)</summary>
    static List<List<(uint type, byte[] payload)>> Chunks(byte[] file)
    {
        List<List<(uint type, byte[] payload)>> chunks = [];
        int                                     offset = 0;

        while(offset < file.Length)
        {
            Encoding.ASCII.GetString(file, offset, 4).Should().Be("CHKH");
            int size = (int)BitConverter.ToUInt32(file, offset + 4);

            // As Pauline computes the CRC32: from 0, its result inverted
            byte[] data = file[offset..(offset + size - 4)];
            Crc32Context crc = new(0xEDB88320, 0);
            crc.Update(data);
            byte[] final = crc.Final();
            Array.Reverse(final);
            (BitConverter.ToUInt32(final) ^ 0xFFFFFFFF).Should().Be(BitConverter.ToUInt32(file, offset + size - 4));

            List<(uint type, byte[] payload)> packets = [];
            int                               packet  = offset + 12;

            while(packet < offset + size - 4)
            {
                uint type    = BitConverter.ToUInt32(file, packet);
                int  payload = (int)BitConverter.ToUInt32(file, packet + 4);

                // Every payload is padded to a multiple of 4 bytes, and packets follow each other
                (payload % 4).Should().Be(0);
                packets.Add((type, file[(packet + 8)..(packet + 8 + payload)]));
                packet += 8 + payload;
            }

            packet.Should().Be(offset + size - 4);
            chunks.Add(packets);
            offset += size;
        }

        return chunks;
    }

    [Test]
    public void Flux_and_index_pulses_read_back_the_same()
    {
        uint[] flux  = Flux(200_000);
        ulong  total = flux.Aggregate(0UL, static (s, t) => s + t);

        // Index pulses at the start, at I/O samples, and a hard-sectored run of them; Pauline knows them to 16 samples
        uint[] index = [0, 16 * 1_000_000, 16 * 5, 16 * 700_000, 16 * 3, 16 * 3];
        ulong  last  = index.Aggregate(0UL, static (s, t) => s + t);
        last.Should().BeLessThan(total);

        string path = Path.Combine(_folder, "track");
        Write(path, RESOLUTION_25MHZ, [(0, 0, 0, flux, index)]);

        HxCStream image = Open(Path.Combine(_folder, "track00.0.hxcstream"));

        image.ReadFluxCapture(0, 0, 0, 0, out ulong indexResolution, out ulong dataResolution, out byte[] indexBuffer,
                              out byte[] dataBuffer)
             .Should()
             .Be(ErrorNumber.NoError);

        indexResolution.Should().Be(RESOLUTION_25MHZ);
        dataResolution.Should().Be(RESOLUTION_25MHZ);
        FluxCodec.Decode(dataBuffer).Should().Equal(flux);
        FluxCodec.Decode(indexBuffer).Should().Equal(index);
        image.VerifyMediaImage().Should().BeTrue();
    }

    [Test]
    public void Fifty_megahertz_flux_is_kept_as_it_is()
    {
        uint[] flux = Flux(10_000);

        Write(_folder, RESOLUTION_50MHZ, [(1, 5, 0, flux, [32, 16_000])]);

        HxCStream image = Open(Path.Combine(_folder, "track05.1.hxcstream"));

        image.ReadFluxCapture(1, 5, 0, 0, out _, out ulong resolution, out byte[] index, out byte[] data)
             .Should()
             .Be(ErrorNumber.NoError);

        resolution.Should().Be(RESOLUTION_50MHZ);
        FluxCodec.Decode(data).Should().Equal(flux);
        FluxCodec.Decode(index).Should().Equal(32u, 16_000u);
        image.DumpHardware.Should().BeNull();
    }

    [Test]
    public void Files_are_laid_out_as_Pauline_writes_them()
    {
        uint[] flux = Enumerable.Repeat(100u, 100_000).ToArray();

        Write(_folder, RESOLUTION_25MHZ, [(0, 0, 0, flux, [16 * 1000, 16 * 312_500])]);

        byte[] file = File.ReadAllBytes(Path.Combine(_folder, "track00.0.hxcstream"));
        List<List<(uint type, byte[] payload)>> chunks = Chunks(file);

        // The last transition at sample 10,000,000, in I/O sample 625,000: 625,001 I/O samples, in chunks of 195,312
        chunks.Should().HaveCount(4);

        int ioSamples = 0;
        int pulses    = 0;

        for(int c = 0; c < chunks.Count; c++)
        {
            // Metadata, flux and I/O samples, in Pauline's order
            chunks[c].Select(static p => p.type).Should().Equal(0u, 2u, 1u);

            string text = Encoding.UTF8.GetString(chunks[c][0].payload).TrimEnd('\0');
            text.Should().StartWith("format_version v1.0\n");
            text.Should().Contain($"chunk_number {c}\n");
            text.Should().Contain("sample_rate_hz 25000000\n");
            text.Should().Contain("io_channel 0 floppy_i_index\n");

            byte[] stream   = chunks[c][1].payload;
            byte[] unpacked = new byte[BitConverter.ToUInt32(stream, 4)];
            LZ4.DecodeBuffer(stream[12..(12 + (int)BitConverter.ToUInt32(stream, 0))], unpacked)
               .Should()
               .Be(unpacked.Length);

            pulses += (int)BitConverter.ToUInt32(stream, 8);
            text.Should().Contain($"number_of_data_pulses {BitConverter.ToUInt32(stream, 8)}\n");

            byte[] io         = chunks[c][2].payload;
            int    ioUnpacked = (int)BitConverter.ToUInt32(io, 4);
            ioSamples += ioUnpacked / 2;

            if(c < chunks.Count - 1) ioUnpacked.Should().Be(IO_SAMPLES_PER_CHUNK * 2);
        }

        pulses.Should().Be(flux.Length);
        ioSamples.Should().Be(625_001);
    }

    [Test]
    public void Flux_of_another_clock_is_converted_to_50_megahertz()
    {
        // The KryoFlux sample clock
        const ulong resolution = 41_619;
        uint[]      flux       = Flux(5000).Select(static t => t % 3000 + 1).ToArray();

        Write(_folder, resolution, [(0, 0, 0, flux, [100_000])]);

        HxCStream image = Open(Path.Combine(_folder, "track00.0.hxcstream"));

        image.ReadFluxCapture(0, 0, 0, 0, out ulong indexResolution, out ulong dataResolution, out byte[] indexBuffer,
                              out byte[] dataBuffer)
             .Should()
             .Be(ErrorNumber.NoError);

        dataResolution.Should().Be(RESOLUTION_50MHZ);
        indexResolution.Should().Be(RESOLUTION_50MHZ);

        uint[] readFlux = FluxCodec.Decode(dataBuffer);
        readFlux.Should().HaveCount(flux.Length);

        // Each transition at the nearest sample; the index pulse at its I/O sample, 16 samples
        double sum = 0, readSum = 0;

        for(int i = 0; i < flux.Length; i++)
        {
            sum     += flux[i]     * (double)resolution;
            readSum += readFlux[i] * (double)RESOLUTION_50MHZ;
            Math.Abs(sum - readSum).Should().BeLessThanOrEqualTo(RESOLUTION_50MHZ / 2);
        }

        double index = FluxCodec.Decode(indexBuffer)[0] * (double)RESOLUTION_50MHZ;
        (100_000 * (double)resolution - index).Should().BeInRange(0, 16 * RESOLUTION_50MHZ);
    }

    [Test]
    public void Metadata_and_Pauline_software_read_back()
    {
        ImageInfo info = new()
        {
            Application        = "Aaru",
            ApplicationVersion = "6.1.0",
            MediaTitle         = "Disk \"one\"",
            Comments           = "First line\nSecond line",
            Creator            = "Operator",
            DriveModel         = "3.5-inch Floppy drive",
            DriveSerialNumber  = "MF355F"
        };

        List<DumpHardware> pauline =
        [
            new DumpHardware
            {
                Model = "Pauline",
                Software = new Software
                {
                    Name    = "Pauline",
                    Version = "v1.3.2.1"
                }
            }
        ];

        uint[] flux = Enumerable.Repeat(100u, 1000).ToArray();
        Write(Path.Combine(_folder, "dump.hxcstream"), RESOLUTION_25MHZ, [(0, 0, 0, flux, [0])], info, pauline);

        HxCStream image = Open(Path.Combine(_folder, "dump00.0.hxcstream"));

        image.Info.MediaTitle.Should().Be("Disk 'one'");
        image.Info.Comments.Should().Be("First line\nSecond line");
        image.Info.Creator.Should().Be("Operator");
        image.Info.DriveModel.Should().Be("3.5-inch Floppy drive");
        image.Info.DriveSerialNumber.Should().Be("MF355F");
        image.Info.Application.Should().Be("Pauline");
        image.Info.ApplicationVersion.Should().Be("v1.3.2.1");
        image.DumpHardware.Should().ContainSingle();
        image.DumpHardware[0].Model.Should().Be("Pauline");
        image.DumpHardware[0].Software.Version.Should().Be("v1.3.2.1");
        image.DumpHardware[0].SampleClock.Should().Be(25_000_000);

        // Other software names itself, and no Pauline read the flux
        Directory.CreateDirectory(Path.Combine(_folder, "other"));
        Write(Path.Combine(_folder, "other"), RESOLUTION_25MHZ, [(0, 0, 0, flux, [0])], info);

        image = Open(Path.Combine(_folder, "other", "track00.0.hxcstream"));
        image.Info.Application.Should().Be("Aaru");
        image.Info.ApplicationVersion.Should().Be("6.1.0");
        image.DumpHardware.Should().BeNull();
    }

    [Test]
    public void Captures_of_a_track_read_again_are_kept()
    {
        Write(_folder, RESOLUTION_25MHZ,
              Enumerable.Range(0, 3)
                        .Select(static c => (0u, (ushort)2, (uint)c, Enumerable.Repeat(48u + (uint)c, 100).ToArray(),
                                             new[] { 16u * (uint)(c + 1) })));

        File.Exists(Path.Combine(_folder, "track02.0.hxcstream")).Should().BeTrue();
        File.Exists(Path.Combine(_folder, "track02.0.1.hxcstream")).Should().BeTrue();
        File.Exists(Path.Combine(_folder, "track02.0.2.hxcstream")).Should().BeTrue();

        // Any file of the set opens it
        HxCStream image = Open(Path.Combine(_folder, "track02.0.1.hxcstream"));

        image.CapturesLength(0, 2, 0, out uint length).Should().Be(ErrorNumber.NoError);
        length.Should().Be(3);

        image.GetAllFluxCaptures(out List<FluxCapture> captures).Should().Be(ErrorNumber.NoError);
        captures.Select(static c => c.CaptureIndex).Should().Equal(0u, 1u, 2u);

        for(uint capture = 0; capture < 3; capture++)
        {
            image.ReadFluxCapture(0, 2, 0, capture, out _, out _, out byte[] index, out byte[] data)
                 .Should()
                 .Be(ErrorNumber.NoError);

            FluxCodec.Decode(data).Should().HaveCount(100).And.OnlyContain(t => t == 48 + capture);
            FluxCodec.Decode(index).Should().Equal(16 * (capture + 1));
        }
    }

    [Test]
    public void Every_other_track_is_written_double_stepped()
    {
        uint[] flux = Enumerable.Repeat(100u, 1000).ToArray();

        Write(_folder, RESOLUTION_25MHZ,
              new ushort[] { 0, 2, 4 }.Select(t => (0u, t, 0u, flux, new[] { 0u })));

        // Named by the tracks of the disk, as Pauline names a set dumped stepping twice
        File.Exists(Path.Combine(_folder, "track01.0.hxcstream")).Should().BeTrue();
        File.Exists(Path.Combine(_folder, "track02.0.hxcstream")).Should().BeTrue();
        File.Exists(Path.Combine(_folder, "track04.0.hxcstream")).Should().BeFalse();

        Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(_folder, "track01.0.hxcstream")))
                .Should()
                .Contain("double_step 1\n");

        HxCStream image = Open(Path.Combine(_folder, "track00.0.hxcstream"));

        image.GetAllFluxCaptures(out List<FluxCapture> captures).Should().Be(ErrorNumber.NoError);
        captures.Select(static c => c.Track).Should().Equal((ushort)0, (ushort)2, (ushort)4);
    }

    [Test]
    public void Files_that_are_not_streams_are_not_identified()
    {
        Write(_folder, RESOLUTION_25MHZ, [(0, 0, 0, Enumerable.Repeat(100u, 1000).ToArray(), [0])]);

        byte[] file = File.ReadAllBytes(Path.Combine(_folder, "track00.0.hxcstream"));

        // Named otherwise
        string renamed = Path.Combine(_folder, "track.hxcstream");
        File.WriteAllBytes(renamed, file);

        // A byte of its first chunk changed
        string damaged = Path.Combine(_folder, "track01.0.hxcstream");
        file[40] ^= 0xFF;
        File.WriteAllBytes(damaged, file);

        foreach(string path in new[] { renamed, damaged })
        {
            ZZZNoFilter filter = new();
            filter.Open(path);
            new HxCStream().Identify(filter).Should().BeFalse(path);
        }
    }

    [Test]
    public void Tracks_a_set_cannot_name_are_refused()
    {
        HxCStream writer = new();
        writer.Create(_folder, MediaType.Unknown, [], 0, 0, 0, 512).Should().BeTrue();

        byte[] data = FluxCodec.Encode([48]);

        writer.WriteFluxCapture(RESOLUTION_25MHZ, RESOLUTION_25MHZ, [], data, 2, 0, 0, 0)
              .Should()
              .Be(ErrorNumber.NotSupported);

        writer.WriteFluxCapture(RESOLUTION_25MHZ, RESOLUTION_25MHZ, [], data, 0, 0, 1, 0)
              .Should()
              .Be(ErrorNumber.NotSupported);

        writer.WriteFluxCapture(0, 0, [], data, 0, 0, 0, 0).Should().Be(ErrorNumber.InvalidArgument);
    }
}