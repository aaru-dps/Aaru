// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : KryoFluxWriteTests.cs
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
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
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
public class KryoFluxWriteTests
{
    /// <summary>Period of the KryoFlux sample clock, rounded as the reader gives it</summary>
    const ulong KRYOFLUX_RESOLUTION = 41619;

    string _folder;

    [SetUp]
    public void SetUp()
    {
        PluginBase.Init();
        _folder = Path.Combine(Path.GetTempPath(), "aaru-kryoflux-write-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_folder, true);

    static KryoFlux Open(string path)
    {
        ZZZNoFilter filter = new();
        filter.Open(path);
        KryoFlux image = new();
        image.Open(filter).Should().Be(ErrorNumber.NoError);

        return image;
    }

    /// <summary>
    ///     Transitions of every kind of flux block: one byte, two bytes (also below 0x0E), three bytes, and past the
    ///     16-bit overflow; as many as fill several transfers
    /// </summary>
    static uint[] Flux(int count)
    {
        Random   random = new(1234);
        uint[]   ticks  = new uint[count];
        uint[] special  = [0x0E, 0xFF, 0x05, 0x100, 0x7FF, 0x800, 0xFFFF, 0x10000, 0x10005, 0x2A0F3];

        for(int i = 0; i < count; i++)
            ticks[i] = i % 997 < special.Length ? special[i % 997] : (uint)random.Next(40, 200);

        return ticks;
    }

    /// <summary>
    ///     Writes a capture, reads it back, and gives what was read: the same flux and index pulses, at the same
    ///     resolution, are expected
    /// </summary>
    (ulong resolution, uint[] flux, uint[] index, KryoFlux image) RoundTrip(uint[] flux, uint[] index,
                                                                             ulong resolution = KRYOFLUX_RESOLUTION)
    {
        string   path   = Path.Combine(_folder, "disk.raw");
        KryoFlux writer = new();

        writer.Create(path, MediaType.Unknown, [], 0, 0, 0, 512).Should().BeTrue();

        writer.WriteFluxCapture(resolution, resolution, FluxCodec.Encode(index), FluxCodec.Encode(flux), 0, 0, 0, 0)
              .Should()
              .Be(ErrorNumber.NoError);

        writer.Close().Should().BeTrue(writer.ErrorMessage);

        KryoFlux image = Open(Path.Combine(_folder, "disk00.0.raw"));

        image.ReadFluxCapture(0, 0, 0, 0, out ulong indexResolution, out ulong dataResolution, out byte[] indexBuffer,
                              out byte[] dataBuffer)
             .Should()
             .Be(ErrorNumber.NoError);

        indexResolution.Should().Be(dataResolution);

        return (dataResolution, FluxCodec.Decode(dataBuffer), FluxCodec.Decode(indexBuffer), image);
    }

    [Test]
    public void Flux_and_index_pulses_read_back_the_same()
    {
        uint[] flux = Flux(100_000);

        // Pulses inside a transition, at its end, inside the long ones past the overflow, and after the last one
        ulong total = flux.Aggregate(0UL, static (s, t) => s + t);
        ulong at    = 0;
        List<ulong> times = [];

        for(int i = 0; i < flux.Length; i++)
        {
            if(i % 20_000 == 1) times.Add(at + flux[i] / 2);

            if(i == 30_000) times.Add(at + flux[i]);

            if(flux[i] >= 0x10000 && times.Count < 8) times.Add(at + 0x10002);

            at += flux[i];
        }

        times.Add(total + 7);
        times.Sort();

        uint[] index = times.Select((t, i) => (uint)(t - (i == 0 ? 0 : times[i - 1]))).ToArray();

        (ulong resolution, uint[] readFlux, uint[] readIndex, KryoFlux image) = RoundTrip(flux, index);

        resolution.Should().Be(KRYOFLUX_RESOLUTION);
        readFlux.Should().Equal(flux);
        readIndex.Should().Equal(index);

        // The stream positions and the index clock add up
        image.DamagedCaptures.Should().BeEmpty();
    }

    [Test]
    public void Files_are_laid_out_as_DTC_writes_them()
    {
        uint[] flux = Flux(100_000);
        RoundTrip(flux, [5000, 4_000_000]);

        byte[] file = File.ReadAllBytes(Path.Combine(_folder, "disk00.0.raw"));

        // The host's information, then the device's
        Encoding.ASCII.GetString(file, 4, 10).Should().Be("host_date=");
        int second = 4 + BitConverter.ToUInt16(file, 2);
        file[second].Should().Be(0x0D);
        file[second + 1].Should().Be(0x04);

        string device = Encoding.ASCII.GetString(file, second + 4, BitConverter.ToUInt16(file, second + 2));
        device.Should().Contain("sck=24027428.5714285, ick=3003428.5714285625");

        // The stream information at the start, then after each transfer, which ends with a NOP of three bytes
        int        offset   = second + 4 + BitConverter.ToUInt16(file, second + 2);
        uint       position = 0;
        List<uint> infos    = [];
        List<uint> nops     = [];

        while(offset < file.Length)
        {
            byte code = file[offset];

            if(code == 0x0D)
            {
                if(file[offset + 1] == 0x0D) break;

                if(file[offset + 1] == 0x01) infos.Add(BitConverter.ToUInt32(file, offset + 4));

                offset += 4 + BitConverter.ToUInt16(file, offset + 2);

                continue;
            }

            int length = code switch
                         {
                             <= 0x07 or 0x09 => 2,
                             0x0A or 0x0C    => 3,
                             _               => 1
                         };

            if(code is 0x08 or 0x09 or 0x0A) nops.Add(position + (uint)length);

            offset   += length;
            position += (uint)length;
        }

        infos.Should().NotBeEmpty();
        infos.Should().Equal(Enumerable.Range(0, infos.Count).Select(static i => (uint)(i * 32756)));
        nops.Should().Equal(infos.Skip(1));

        // DTC ends a file with the end of file block and three more of its bytes
        file[^7..].Should().OnlyContain(static b => b == 0x0D);
    }

    [Test]
    public void Flux_of_another_clock_is_converted_to_the_sample_clock()
    {
        // 25 ns, as SuperCard Pro
        const ulong resolution = 25_000;
        uint[]      flux       = Flux(5000).Select(static t => t % 3000 + 1).ToArray();

        (ulong readResolution, uint[] readFlux, uint[] readIndex, _) = RoundTrip(flux, [100_000], resolution);

        readResolution.Should().Be(KRYOFLUX_RESOLUTION);
        readFlux.Should().HaveCount(flux.Length);

        // Each transition and the index pulse at the nearest sample
        double sum = 0, readSum = 0;

        for(int i = 0; i < flux.Length; i++)
        {
            sum     += flux[i]     * (double)resolution;
            readSum += readFlux[i] * (double)KRYOFLUX_RESOLUTION;
            Math.Abs(sum - readSum).Should().BeLessThan(KRYOFLUX_RESOLUTION * 0.6 + sum * 1e-5);
        }

        Math.Abs(readIndex[0] * (double)KRYOFLUX_RESOLUTION - 100_000 * (double)resolution).Should()
            .BeLessThan(KRYOFLUX_RESOLUTION);
    }

    [Test]
    public void KryoFlux_firmware_is_written_as_DTC_wrote_it()
    {
        string   path   = Path.Combine(_folder, "set");
        KryoFlux writer = new();

        writer.Create(path, MediaType.Unknown, [], 0, 0, 0, 512).Should().BeTrue();

        writer.WriteFluxCapture(KRYOFLUX_RESOLUTION, KRYOFLUX_RESOLUTION, FluxCodec.Encode([1000]),
                                FluxCodec.Encode(Enumerable.Repeat(48u, 100)), 1, 3, 0, 0)
              .Should()
              .Be(ErrorNumber.NoError);

        writer.SetDumpHardware([
                  new DumpHardware
                  {
                      Manufacturer = "KryoFlux Products & Services Ltd.",
                      Model        = "KryoFlux",
                      Revision     = "1.1",
                      Firmware     = "KryoFlux DiskSystem 3.00s Mar 27 2018 18:25:55"
                  }
              ])
              .Should()
              .BeTrue();

        writer.Close().Should().BeTrue();

        // A path that is not a folder is the prefix of the files
        string   file  = Path.Combine(_folder, "set03.1.raw");
        KryoFlux image = Open(file);

        image.DumpHardware.Should().ContainSingle();
        image.DumpHardware[0].Firmware.Should().Be("KryoFlux DiskSystem 3.00s Mar 27 2018 18:25:55");
        image.DumpHardware[0].Revision.Should().Be("1.1");
        image.Info.Application.Should().Be("KryoFlux DiskSystem");

        Encoding.ASCII.GetString(File.ReadAllBytes(file))
                .Should()
                .Contain("name=KryoFlux DiskSystem, version=3.00s, date=Mar 27 2018, time=18:25:55, hwid=1, hwrv=1, " +
                         "sck=24027428.5714285, ick=3003428.5714285625\0");
    }

    [Test]
    public void Folder_gets_DTC_prefix_and_other_software_names_itself()
    {
        KryoFlux writer = new();

        writer.Create(_folder, MediaType.Unknown, [], 0, 0, 0, 512).Should().BeTrue();
        writer.SetImageInfo(new ImageInfo
        {
            Application        = "Aaru",
            ApplicationVersion = "6.1.0"
        });

        writer.WriteFluxCapture(KRYOFLUX_RESOLUTION, KRYOFLUX_RESOLUTION, FluxCodec.Encode([1000]),
                                FluxCodec.Encode(Enumerable.Repeat(48u, 100)), 0, 0, 0, 0)
              .Should()
              .Be(ErrorNumber.NoError);

        writer.Close().Should().BeTrue();

        string file = Path.Combine(_folder, "track00.0.raw");
        Encoding.ASCII.GetString(File.ReadAllBytes(file)).Should().Contain("name=Aaru, version=6.1.0, sck=");
        Open(file).Info.Application.Should().Be("Aaru");
    }

    [Test]
    public void Captures_of_a_track_read_again_are_kept()
    {
        string   path   = Path.Combine(_folder, "track.raw");
        KryoFlux writer = new();

        writer.Create(path, MediaType.Unknown, [], 0, 0, 0, 512).Should().BeTrue();

        for(uint capture = 0; capture < 3; capture++)
        {
            writer.WriteFluxCapture(KRYOFLUX_RESOLUTION, KRYOFLUX_RESOLUTION, FluxCodec.Encode([1000 + capture]),
                                    FluxCodec.Encode(Enumerable.Repeat(48u + capture, 100)), 0, 2, 0, capture)
                  .Should()
                  .Be(ErrorNumber.NoError);
        }

        writer.Close().Should().BeTrue();

        File.Exists(Path.Combine(_folder, "track02.0.raw")).Should().BeTrue();
        File.Exists(Path.Combine(_folder, "track02.0.1.raw")).Should().BeTrue();
        File.Exists(Path.Combine(_folder, "track02.0.2.raw")).Should().BeTrue();

        KryoFlux image = Open(Path.Combine(_folder, "track02.0.raw"));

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
            FluxCodec.Decode(index).Should().Equal(1000 + capture);
        }
    }

    [Test]
    public void Tracks_a_stream_cannot_name_are_refused()
    {
        KryoFlux writer = new();
        writer.Create(_folder, MediaType.Unknown, [], 0, 0, 0, 512).Should().BeTrue();

        byte[] data = FluxCodec.Encode([48]);

        writer.WriteFluxCapture(KRYOFLUX_RESOLUTION, KRYOFLUX_RESOLUTION, [], data, 2, 0, 0, 0)
              .Should()
              .Be(ErrorNumber.NotSupported);

        writer.WriteFluxCapture(KRYOFLUX_RESOLUTION, KRYOFLUX_RESOLUTION, [], data, 0, 100, 0, 0)
              .Should()
              .Be(ErrorNumber.NotSupported);

        writer.WriteFluxCapture(KRYOFLUX_RESOLUTION, KRYOFLUX_RESOLUTION, [], data, 0, 0, 2, 0)
              .Should()
              .Be(ErrorNumber.NotSupported);
    }
}