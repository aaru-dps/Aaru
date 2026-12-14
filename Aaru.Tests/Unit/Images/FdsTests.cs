// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FdsTests.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru unit testing.
//
// --[ Description ] ----------------------------------------------------------
//
//     Tests the Famicom Disk System image reader and writer on images built in memory.
//
// --[ License ] --------------------------------------------------------------
//
//     This library is free software; you can redistribute it and/or modify
//     it under the terms of the GNU Lesser General Public License as
//     published by the Free Software Foundation; either version 2.1 of the
//     License, or (at your option) any later version.
//
//     This library is distributed in the hope that it will be useful, but
//     WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU
//     Lesser General Public License for more details.
//
//     You should have received a copy of the GNU Lesser General Public
//     License along with this library; if not, see <http://www.gnu.org/licenses/>.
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
using Aaru.Filters;
using Aaru.Flux.Decoders;
using Aaru.Images;
using Aaru.Tests.Unit.Flux;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Images;

/// <summary>Famicom Disk System images: read, written, and converted to from FDSStick binary dumps</summary>
[TestFixture]
[Category("Unit")]
public class FdsTests
{
    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-fds-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    string _directory;
    int    _files;

    const int SIDE_SIZE = 65500;

    /// <summary>An image of sides, each its blocks one after the other, with or without the header</summary>
    static byte[] Image(bool header, params List<byte[]>[] sides)
    {
        List<byte> image = [];

        if(header) image.AddRange([0x46, 0x44, 0x53, 0x1A, (byte)sides.Length, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]);

        foreach(List<byte[]> side in sides)
        {
            int start = image.Count;

            foreach(byte[] block in side) image.AddRange(block);

            image.AddRange(new byte[SIDE_SIZE - (image.Count - start)]);
        }

        return image.ToArray();
    }

    string Save(byte[] bytes, string extension = ".fds")
    {
        string path = Path.Combine(_directory, $"image{_files++}{extension}");
        File.WriteAllBytes(path, bytes);

        return path;
    }

    static T Open<T>(string path, bool identifies = true) where T : IMediaImage, new()
    {
        ZZZNoFilter filter = new();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        T image = new();
        image.Identify(filter).Should().Be(identifies);

        if(identifies) image.Open(filter).Should().Be(ErrorNumber.NoError);

        return image;
    }

    static void ShouldHoldBlocks(IFloppyImage image, params List<byte[]>[] sides)
    {
        for(int s = 0; s < sides.Length; s++)
        {
            image.GetFloppyTrackLayout((uint)(s % 2), (ushort)(s / 2), 0, out _, out FloppySectorInfo[] sectors)
                 .Should()
                 .Be(ErrorNumber.NoError);

            sectors.Should().HaveCount(sides[s].Count);

            for(uint b = 0; b < sectors.Length; b++)
            {
                image.ReadFloppySector((uint)(s % 2), (ushort)(s / 2), 0, b, out byte[] data, out _)
                     .Should()
                     .Be(ErrorNumber.NoError);

                data.Should().Equal(sides[s][(int)b]);
            }
        }
    }

    /// <summary>Every track of a floppy image written to a new image of this format</summary>
    string Copy(IFloppyImage input, bool header)
    {
        string path   = Path.Combine(_directory, $"copy{_files++}.fds");
        Fds    output = new();

        output.Create(path, MediaType.QuickDisk, new Dictionary<string, string>
              {
                  ["header"] = header.ToString()
              }, 0, 0, 0, 0)
              .Should()
              .BeTrue(output.ErrorMessage);

        foreach(FloppyTrackInfo track in input.FloppyTracks)
        {
            input.ReadFloppyTrack(track.Head, track.Track, 0, out byte[] data, out FloppySectorInfo[] sectors)
                 .Should()
                 .Be(ErrorNumber.NoError);

            output.WriteFloppyTrack(track, sectors, data).Should().BeTrue(output.ErrorMessage);
        }

        output.Close().Should().BeTrue(output.ErrorMessage);

        return path;
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Sides_are_read_as_tracks_of_blocks(bool header)
    {
        List<byte[]>[] sides = [SyntheticFamicomDisk.Blocks(3), SyntheticFamicomDisk.Blocks(5)];

        Fds image = Open<Fds>(Save(Image(header, sides)));

        image.Info.Heads.Should().Be(2);
        image.Info.MediaType.Should().Be(MediaType.QuickDisk);
        ShouldHoldBlocks(image, sides);
    }

    /// <summary>Written from what it read, an image is the same bytes, with the header or without it as asked</summary>
    [TestCase(true)]
    [TestCase(false)]
    public void Written_image_is_the_same(bool header)
    {
        List<byte[]>[] sides =
            [SyntheticFamicomDisk.Blocks(2), SyntheticFamicomDisk.Blocks(4), SyntheticFamicomDisk.Blocks(1)];

        byte[] original = Image(header, sides);

        File.ReadAllBytes(Copy(Open<Fds>(Save(original)), header)).Should().Equal(original);
    }

    /// <summary>An FDSStick binary dump converted to an image holds the blocks it read, without their CRCs</summary>
    [Test]
    public void FdsStick_binary_dump_converts()
    {
        List<byte[]> blocks = SyntheticFamicomDisk.Blocks(4);
        List<byte>   side   = [..new byte[3400]];

        foreach(byte[] block in blocks)
        {
            ushort crc = FamicomDiskDecoder.Crc(block);
            side.Add(0x80);
            side.AddRange(block);
            side.Add((byte)crc);
            side.Add((byte)(crc >> 8));
            side.AddRange(new byte[122]);
        }

        FdsStickBin input = Open<FdsStickBin>(Save(side.ToArray(), ".bin"));

        File.ReadAllBytes(Copy(input, false)).Should().Equal(Image(false, blocks));
    }

    /// <summary>Files of other sizes or without the disk information block are not Famicom Disk System images</summary>
    [Test]
    public void Other_files_are_not_identified()
    {
        byte[] good = Image(true, SyntheticFamicomDisk.Blocks(1));

        Open<Fds>(Save(good[..^1]), false);

        byte[] noMagic = (byte[])good.Clone();
        noMagic[18] = (byte)'#';
        Open<Fds>(Save(noMagic), false);

        byte[] noHeader = good[16..];
        noHeader[0] = 2;
        Open<Fds>(Save(noHeader), false);
    }
}