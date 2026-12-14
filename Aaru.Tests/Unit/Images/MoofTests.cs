// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : MoofTests.cs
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
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Filters;
using Aaru.Flux;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Images;

/// <summary>MOOF: Macintosh bitstreams and flux tracks written and read back, and what it cannot store</summary>
[TestFixture]
[Category("Unit")]
public class MoofTests
{
    /// <summary>2 µs cells of GCR disks</summary>
    const ulong CELL_GCR = 2_000_000;
    /// <summary>1 µs cells of high density MFM disks</summary>
    const ulong CELL_MFM = 1_000_000;

    string _directory;

    [SetUp]
    public void SetUp()
    {
        _directory = Directory.CreateTempSubdirectory("aaru-moof-").FullName;
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_directory, true);
    }

    static BitstreamInfo Info(uint head, ushort track, uint bitLength, FloppyEncoding encoding = FloppyEncoding.SonyGcr,
                              ulong cellTime = CELL_GCR, byte subTrack = 0)
    {
        return new BitstreamInfo
        {
            Head            = head,
            Track           = track,
            SubTrack        = subTrack,
            Construction    = BitstreamConstruction.SingleRevolution,
            Encoding        = encoding,
            BitLength       = bitLength,
            NominalCellTime = cellTime
        };
    }

    static byte[] Cells(uint bitLength, int seed)
    {
        byte[] bits = new byte[(bitLength + 7) / 8];
        new Random(seed).NextBytes(bits);

        if(bitLength % 8 != 0) bits[^1] &= (byte)(0xFF << (int)(8 - bitLength % 8));

        return bits;
    }

    Moof Create(MediaType mediaType, out string path)
    {
        path = Path.Combine(_directory, "test.moof");
        Moof image = new();

        image.Create(path, mediaType, new Dictionary<string, string>(), 0, 0, 0, 0)
             .Should()
             .BeTrue(image.ErrorMessage);

        return image;
    }

    static Moof Open(string path)
    {
        ZZZNoFilter filter = new();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        Moof image = new();
        image.Identify(filter).Should().BeTrue();
        new Woz().Identify(filter).Should().BeFalse();
        image.Open(filter).Should().Be(ErrorNumber.NoError);

        return image;
    }

    [Test]
    public void SingleSidedGcrDiskRoundTrips()
    {
        Moof image = Create(MediaType.AppleSonySS, out string path);

        for(ushort t = 0; t < 80; t++)
        {
            uint length = 75_000u - (uint)(t / 16) * 6000;

            image.WriteBitstream(Info(0, t, length), Cells(length, t), [0], null, null, null, null)
                 .Should()
                 .Be(ErrorNumber.NoError, image.ErrorMessage);
        }

        image.Close().Should().BeTrue(image.ErrorMessage);

        image = Open(path);
        image.VerifyMediaImage().Should().BeTrue();
        image.Info.MediaType.Should().Be(MediaType.AppleSonySS);
        image.Info.Cylinders.Should().Be(80);
        image.Info.Heads.Should().Be(1);
        image.GetAllBitstreams(out List<BitstreamInfo> list).Should().Be(ErrorNumber.NoError);
        list.Should().HaveCount(80);

        for(ushort t = 0; t < 80; t++)
        {
            uint length = 75_000u - (uint)(t / 16) * 6000;

            image.ReadBitstream(0, t, 0, out BitstreamInfo info, out byte[] bits, out uint[] index)
                 .Should()
                 .Be(ErrorNumber.NoError);

            info.BitLength.Should().Be(length);
            info.Encoding.Should().Be(FloppyEncoding.SonyGcr);
            info.NominalCellTime.Should().Be(CELL_GCR);
            bits.Should().Equal(Cells(length, t));
            index.Should().Equal(0u);
        }

        image.ReadBitstream(1, 0, 0, out _, out _, out _).Should().Be(ErrorNumber.SectorNotFound);
    }

    [Test]
    public void HighDensityMfmDiskRoundTrips()
    {
        Moof image = Create(MediaType.Unknown, out string path);

        for(ushort t = 0; t < 80; t++)
        {
            for(uint h = 0; h < 2; h++)
            {
                image.WriteBitstream(Info(h, t, 200_000, FloppyEncoding.Mfm, CELL_MFM), Cells(200_000, t * 2 + (int)h),
                                     [0], null, null, null, null)
                     .Should()
                     .Be(ErrorNumber.NoError, image.ErrorMessage);
            }
        }

        image.Close().Should().BeTrue(image.ErrorMessage);

        image = Open(path);
        image.Info.MediaType.Should().Be(MediaType.DOS_35_HD);
        image.Info.Heads.Should().Be(2);
        image.GetAllBitstreams(out List<BitstreamInfo> list).Should().Be(ErrorNumber.NoError);
        list.Should().HaveCount(160);
        list.Should().OnlyContain(static b => b.Encoding == FloppyEncoding.Mfm && b.NominalCellTime == CELL_MFM);
    }

    [Test]
    public void FluxTracksRoundTrip()
    {
        Moof image = Create(MediaType.AppleSonySS, out string path);

        image.WriteBitstream(Info(0, 0, 75_000), Cells(75_000, 1), [0], null, null, null, null)
             .Should()
             .Be(ErrorNumber.NoError, image.ErrorMessage);

        List<uint> intervals = [];
        Random     random    = new(7);

        for(int i = 0; i < 30_000; i++) intervals.Add((uint)(16 * random.Next(1, 4)));

        uint   total = 0;
        byte[] data  = FluxCodec.Encode(intervals);

        foreach(uint interval in intervals) total += interval;

        image.WriteFluxCapture(125_000, 125_000, FluxCodec.Encode([0, total]), data, 0, 2, 0, 0)
             .Should()
             .Be(ErrorNumber.NoError, image.ErrorMessage);

        image.Close().Should().BeTrue(image.ErrorMessage);

        image = Open(path);
        image.GetAllFluxCaptures(out List<FluxCapture> captures).Should().Be(ErrorNumber.NoError);
        captures.Should().ContainSingle().Which.Track.Should().Be(2);
        image.ReadFluxDataCapture(0, 2, 0, 0, out byte[] read).Should().Be(ErrorNumber.NoError);
        read.Should().Equal(data);
    }

    [Test]
    public void WhatItCannotStoreIsRefused()
    {
        Moof image = Create(MediaType.AppleSonyDS, out _);

        image.WriteBitstream(Info(0, 0, 75_000, subTrack: 2), Cells(75_000, 1), [0], null, null, null, null)
             .Should()
             .Be(ErrorNumber.NotSupported);

        image.WriteBitstream(Info(0, 80, 75_000), Cells(75_000, 1), [0], null, null, null, null)
             .Should()
             .Be(ErrorNumber.NotSupported);

        image.WriteBitstream(Info(2, 0, 75_000), Cells(75_000, 1), [0], null, null, null, null)
             .Should()
             .Be(ErrorNumber.NotSupported);

        image.WriteBitstream(Info(0, 0, 75_000, FloppyEncoding.AppleGcr62), Cells(75_000, 1), [0], null, null, null,
                             null)
             .Should()
             .Be(ErrorNumber.NotSupported);
    }
}