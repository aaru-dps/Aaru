// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FloppyDumpDecodeTests.cs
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
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Core;
using Aaru.Core.Image;
using Aaru.Flux;
using Aaru.Flux.Recovery;
using Aaru.Images;
using Aaru.Tests.Unit.Flux;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Dumping;

/// <summary>
///     The tracks of a floppy dump decoded as they are dumped and written into the image dumped into, created with no
///     sectors, and resumed: the sectors written never move
/// </summary>
[TestFixture]
[Category("Unit")]
public class FloppyDumpDecodeTests
{
    [OneTimeSetUp]
    public void InitTest() => PluginBase.Init();

    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-dumpdecode-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    string _directory;

    const int CELLS = 100_000;

    /// <summary>Data of a sector, told by its cylinder, head and ID</summary>
    static byte[] Data(int cylinder, int head, int sector) =>
        Enumerable.Range(0, 512).Select(i => (byte)(i * 7 + sector * 13 + cylinder * 31 + head * 17)).ToArray();

    /// <summary>The cells of an MFM track of 9 sectors of 512 bytes, as a PC formats it</summary>
    static (byte[] bits, uint length) Track(int cylinder, int head)
    {
        IbmDecoderTests.TrackWriter writer = new(true);

        writer.Byte(0x4E, 80);

        for(int s = 1; s <= 9; s++)
        {
            writer.Byte(0x00, 12);
            byte[] id = [(byte)cylinder, (byte)head, (byte)s, 2];
            writer.Mark(0xFE);
            writer.Bytes(id);
            ushort idCrc = writer.Crc(0xFE, id);
            writer.Bytes([(byte)(idCrc >> 8), (byte)idCrc]);
            writer.Byte(0x4E, 22);
            writer.Byte(0x00, 12);

            byte[] data = Data(cylinder, head, s);
            writer.Mark(0xFB);
            writer.Bytes(data);
            ushort crc = writer.Crc(0xFB, data);
            writer.Bytes([(byte)(crc >> 8), (byte)crc]);
            writer.Byte(0x4E, 40);
        }

        return writer.Finish(CELLS);
    }

    /// <summary>Revolutions of a track, with jitter, two of them as from one capture</summary>
    static (List<Revolution> revolutions, List<(uint capture, uint revolution)> origins) Revolutions(int cylinder,
        int head)
    {
        (byte[] bits, uint length) = Track(cylinder, head);
        List<Revolution> revolutions = [];

        for(int r = 0; r < 2; r++)
        {
            Random       random      = new(cylinder * 4 + head * 2 + r);
            List<double> transitions = [];

            for(int i = 0; i < length; i++)
            {
                if((bits[i >> 3] & 0x80 >> (i & 7)) == 0) continue;

                double u1 = 1.0 - random.NextDouble();
                double u2 = random.NextDouble();

                transitions.Add((i + 0.5) * 2000 + Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2) * 60);
            }

            revolutions.Add(new Revolution
            {
                Transitions = transitions.ToArray(),
                Duration    = length * 2000.0
            });
        }

        return (revolutions, [(0, 0), (0, 1)]);
    }

    /// <summary>Creates an image as the floppy dumper does, with no sectors, and writes a flux capture to it</summary>
    AaruFormat Create(string path)
    {
        AaruFormat output = new();

        output.Create(path, MediaType.Unknown, [], 0, 0, 0, 512).Should().BeTrue(output.ErrorMessage);

        byte[] index = FluxCodec.Encode([1000]);
        byte[] data  = FluxCodec.Encode([48, 48, 96, 48, 72]);

        output.WriteFluxCapture(41667, 41667, index, data, 0, 0, 0, 0).Should().Be(ErrorNumber.NoError);

        return output;
    }

    /// <summary>A decode given the tracks of the cylinders, every head, as a dump gives them</summary>
    static Decode Dumped(params int[] cylinders)
    {
        Decode decode = new(true, true, new RecoveryOptions());

        foreach(int cylinder in cylinders)
        {
            for(int head = 0; head < 2; head++)
            {
                int c = cylinder, h = head;
                decode.AddRevolutions((uint)h, (ushort)c, 0, () => Revolutions(c, h));
            }
        }

        return decode;
    }

    static AaruFormat Open(string path)
    {
        AaruFormat image = new();
        image.Open(PluginRegister.Singleton.GetFilter(path)).Should().Be(ErrorNumber.NoError);

        return image;
    }

    /// <summary>Skips the test when the libaaruformat loaded can not set the sectors of an image once created</summary>
    static void NeedsSectorSetters(AaruFormat output)
    {
        try
        {
            output.SetSectorSize(512);
        }
        catch(EntryPointNotFoundException)
        {
            Assert.Ignore("The libaaruformat loaded can not set the sectors of an image after creating it");
        }
    }

    static void ExpectSectors(AaruFormat image, params int[] cylinders)
    {
        foreach(int cylinder in cylinders)
        {
            for(int head = 0; head < 2; head++)
            {
                for(int sector = 1; sector <= 9; sector++)
                {
                    ulong address = (ulong)(cylinder * 18 + head * 9 + sector - 1);

                    image.ReadSector(address, false, out byte[] data, out SectorStatus status)
                         .Should()
                         .Be(ErrorNumber.NoError);

                    status.Should().Be(SectorStatus.Dumped);
                    data.Should().Equal(Data(cylinder, head, sector), $"sector {sector} of {cylinder}/{head}");
                }
            }
        }
    }

    [Test]
    public void Tracks_are_written_into_the_image_dumped_into()
    {
        string     path   = Path.Combine(_directory, "dump.aaruf");
        AaruFormat output = Create(path);
        NeedsSectorSetters(output);

        Decode decode = Dumped(0, 1);

        decode.WriteDumped(output, FloppyDriveType.Unknown, out ulong userSectors).Should().Be(ErrorNumber.NoError);
        userSectors.Should().Be(36);
        output.Close().Should().BeTrue(output.ErrorMessage);

        AaruFormat image = Open(path);
        image.Info.Sectors.Should().Be(36);
        image.Info.SectorSize.Should().Be(512);
        ExpectSectors(image, 0, 1);

        image.GetAllBitstreams(out List<BitstreamInfo> bitstreams).Should().Be(ErrorNumber.NoError);
        bitstreams.Should().HaveCount(4);
        image.GetAllFluxCaptures(out List<FluxCapture> captures).Should().Be(ErrorNumber.NoError);
        captures.Should().HaveCount(1);
        image.Close();
    }

    /// <summary>Tracks given in another order than the disk's are decoded as image decode would</summary>
    [Test]
    public void Tracks_given_out_of_order_are_written_too()
    {
        string     path   = Path.Combine(_directory, "dump.aaruf");
        AaruFormat output = Create(path);
        NeedsSectorSetters(output);

        Decode decode = Dumped(1, 0);

        // A track given again replaces what was given of it
        decode.AddRevolutions(1, 1, 0, () => Revolutions(1, 1));

        decode.WriteDumped(output, FloppyDriveType.Unknown, out ulong userSectors).Should().Be(ErrorNumber.NoError);
        userSectors.Should().Be(36);
        output.Close().Should().BeTrue(output.ErrorMessage);

        AaruFormat image = Open(path);
        ExpectSectors(image, 0, 1);
        image.Close();
    }

    /// <summary>A dump stopped with flux only, resumed: its sectors are written the first time</summary>
    [Test]
    public void Interrupted_dump_resumed_gets_its_sectors()
    {
        string     path   = Path.Combine(_directory, "dump.aaruf");
        AaruFormat output = Create(path);
        NeedsSectorSetters(output);
        output.Close().Should().BeTrue(output.ErrorMessage);

        output = new AaruFormat();
        output.Create(path, MediaType.Unknown, [], 0, 0, 0, 512).Should().BeTrue(output.ErrorMessage);
        output.Info.Sectors.Should().Be(0);

        Dumped(0, 1).WriteDumped(output, FloppyDriveType.Unknown, out ulong userSectors)
                    .Should()
                    .Be(ErrorNumber.NoError);

        userSectors.Should().Be(36);
        output.Close().Should().BeTrue(output.ErrorMessage);

        AaruFormat image = Open(path);
        ExpectSectors(image, 0, 1);
        image.Close();
    }

    /// <summary>
    ///     A finished dump resumed: the same layout is written again over the sectors it holds; another layout is not,
    ///     and the image keeps the sectors it held
    /// </summary>
    [Test]
    public void Finished_dump_resumed_keeps_its_sectors()
    {
        string     path   = Path.Combine(_directory, "dump.aaruf");
        AaruFormat output = Create(path);
        NeedsSectorSetters(output);

        Dumped(0, 1).WriteDumped(output, FloppyDriveType.Unknown, out _).Should().Be(ErrorNumber.NoError);
        output.Close().Should().BeTrue(output.ErrorMessage);

        // Every track again, as a resume reads them back from the image, and one read again
        output = new AaruFormat();
        output.Create(path, MediaType.Unknown, [], 0, 0, 0, 512).Should().BeTrue(output.ErrorMessage);
        output.Info.Sectors.Should().Be(36);

        Decode decode = Dumped(0, 1);
        decode.AddRevolutions(0, 1, 0, () => Revolutions(1, 0));
        decode.WriteDumped(output, FloppyDriveType.Unknown, out ulong userSectors).Should().Be(ErrorNumber.NoError);
        userSectors.Should().Be(36);
        output.Close().Should().BeTrue(output.ErrorMessage);

        AaruFormat image = Open(path);
        ExpectSectors(image, 0, 1);
        image.Close();

        // A cylinder more changes the mappings: the sectors written would move, so nothing is written
        output = new AaruFormat();
        output.Create(path, MediaType.Unknown, [], 0, 0, 0, 512).Should().BeTrue(output.ErrorMessage);

        List<string> errors = [];
        decode              =  Dumped(0, 1, 2);
        decode.ErrorMessage += errors.Add;

        decode.WriteDumped(output, FloppyDriveType.Unknown, out userSectors).Should().Be(ErrorNumber.WriteError);
        userSectors.Should().Be(0);
        errors.Should().NotBeEmpty();
        output.Close().Should().BeTrue(output.ErrorMessage);

        image = Open(path);
        image.Info.Sectors.Should().Be(36);
        ExpectSectors(image, 0, 1);
        image.Close();
    }

    /// <summary>Once sectors are written, they never move: fewer sectors, or another sector size, are refused</summary>
    [Test]
    public void Sectors_written_do_not_move()
    {
        string     path   = Path.Combine(_directory, "dump.aaruf");
        AaruFormat output = Create(path);
        NeedsSectorSetters(output);

        output.SetUserSectors(18).Should().BeTrue(output.ErrorMessage);
        output.SetOverflowSectors(2).Should().BeTrue(output.ErrorMessage);
        output.WriteSector(Data(0, 0, 1), 0, false, SectorStatus.Dumped).Should().BeTrue(output.ErrorMessage);

        output.SetUserSectors(18).Should().BeTrue(output.ErrorMessage);
        output.SetSectorSize(512).Should().BeTrue(output.ErrorMessage);
        output.SetUserSectors(9).Should().BeFalse();
        output.SetOverflowSectors(1).Should().BeFalse();
        output.SetSectorSize(256).Should().BeFalse();
        output.SetUserSectors(36).Should().BeTrue(output.ErrorMessage);
        output.SetOverflowSectors(4).Should().BeTrue(output.ErrorMessage);
        output.Close().Should().BeTrue(output.ErrorMessage);

        AaruFormat image = Open(path);
        image.Info.Sectors.Should().Be(36);
        image.ReadSector(0, false, out byte[] data, out _).Should().Be(ErrorNumber.NoError);
        data.Should().Equal(Data(0, 0, 1));
        image.Close();
    }
}