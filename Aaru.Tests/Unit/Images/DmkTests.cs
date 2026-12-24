// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DmkTests.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru unit testing.
//
// --[ Description ] ----------------------------------------------------------
//
//     Tests the TRS-80 DMK reader on images built in memory.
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
using Aaru.CommonTypes.Structs;
using Aaru.Filters;
using Aaru.Flux;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Images;

/// <summary>TRS-80 DMK images, built as David Keil's emulator and cw2dmk lay them out, read back</summary>
[TestFixture]
[Category("Unit")]
public class DmkTests
{
    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-dmk-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    string _directory;
    int    _images;

    /// <summary>Bytes of a track, its table of pointers included, as DMK's emulator formats 5.25" disks</summary>
    const int TRACK_LENGTH = 0x1900;

    /// <summary>Builds the bytes of a DMK track</summary>
    sealed class TrackBuilder(int fmStride)
    {
        readonly List<ushort> _idams = [];
        readonly List<byte>   _bytes = [];

        /// <summary>Single density bytes</summary>
        public void Fm(byte value, int count = 1)
        {
            for(int i = 0; i < count * fmStride; i++) _bytes.Add(value);
        }

        /// <summary>Double density bytes</summary>
        public void Mfm(byte value, int count = 1)
        {
            for(int i = 0; i < count; i++) _bytes.Add(value);
        }

        /// <summary>A sector: gap, ID field and, unless told not to, its data field</summary>
        public void Sector(bool mfm, byte cylinder, byte head, byte sector, byte sizeCode, byte[] data,
                           byte mark = 0xFB, bool badIdCrc = false, bool badDataCrc = false, bool noData = false)
        {
            Action<byte, int> put = mfm ? Mfm : Fm;

            put(mfm ? (byte)0x4E : (byte)0xFF, 16);
            put(0x00, mfm ? 12 : 6);

            if(mfm) put(0xA1, 3);

            _idams.Add((ushort)((0x80 + _bytes.Count) | (mfm ? 0x8000 : 0)));

            byte[] id = [0xFE, cylinder, head, sector, sizeCode];

            ushort idCrc = mfm ? FloppyCrc.Update(FloppyCrc.Compute(0xA1, 0xA1, 0xA1), id) : FloppyCrc.Compute(id);

            if(badIdCrc) idCrc ^= 0x1234;

            foreach(byte b in id) put(b, 1);

            put((byte)(idCrc >> 8), 1);
            put((byte)idCrc, 1);
            put(mfm ? (byte)0x4E : (byte)0xFF, 11);
            put(0x00, mfm ? 12 : 6);

            if(noData) return;

            if(mfm) put(0xA1, 3);

            put(mark, 1);

            ushort crc = FloppyCrc.Update(mfm ? FloppyCrc.Compute(0xA1, 0xA1, 0xA1, mark) : FloppyCrc.Compute(mark),
                                          data);

            if(badDataCrc) crc ^= 0x4321;

            foreach(byte b in data) put(b, 1);

            put((byte)(crc >> 8), 1);
            put((byte)crc, 1);
        }

        /// <summary>The track, its pointers first, filled with gap bytes to its length</summary>
        public byte[] Finish(int length = TRACK_LENGTH)
        {
            byte[] track = new byte[length];

            for(int i = 0; i < _idams.Count; i++) BitConverter.GetBytes(_idams[i]).CopyTo(track, i * 2);

            _bytes.Take(length - 0x80).ToArray().CopyTo(track, 0x80);

            for(int i = 0x80 + _bytes.Count; i < length; i++) track[i] = 0x4E;

            return track;
        }
    }

    static byte[] Data(int seed, int size)
    {
        byte[] data = new byte[size];
        new Random(seed).NextBytes(data);

        return data;
    }

    /// <summary>A DMK image from its tracks, cylinder by cylinder, every side of a cylinder before the next</summary>
    string Write(byte options, int cylinders, int trackLength, params byte[][] tracks)
    {
        byte[] header = new byte[16];
        header[1] = (byte)cylinders;
        BitConverter.GetBytes((ushort)trackLength).CopyTo(header, 2);
        header[4] = options;

        // A new file each time: the filters of the ones opened before keep them open
        string path = Path.Combine(_directory, $"test{_images++}.dmk");

        using FileStream fs = File.Create(path);
        fs.Write(header);

        foreach(byte[] track in tracks) fs.Write(track);

        return path;
    }

    static Dmk Open(string path, bool identifies = true)
    {
        ZZZNoFilter filter = new();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        Dmk image = new();
        image.Identify(filter).Should().Be(identifies);

        if(identifies) image.Open(filter).Should().Be(ErrorNumber.NoError);

        return image;
    }

    /// <summary>
    ///     Two sides: the first track mixes single density sectors, each byte stored twice, with double density ones,
    ///     as Model I disks with a single density boot track; the rest are double density
    /// </summary>
    [Test]
    public void Double_sided_mixed_density_image_is_read()
    {
        List<byte[]> tracks = [];

        for(byte c = 0; c < 2; c++)
        {
            for(byte h = 0; h < 2; h++)
            {
                TrackBuilder builder = new(2);

                for(byte s = 0; s < 4; s++)
                {
                    bool mfm = c > 0 || h > 0 || s >= 2;
                    builder.Sector(mfm, c, h, s, 1, Data(c * 100 + h * 10 + s, 256));
                }

                tracks.Add(builder.Finish());
            }
        }

        Dmk image = Open(Write(0x00, 2, TRACK_LENGTH, tracks.ToArray()));

        image.FloppyTracks.Should().HaveCount(4);
        image.FloppyTracks[0].Encoding.Should().Be(FloppyEncoding.Mixed);
        image.FloppyTracks.Skip(1).Should().OnlyContain(static t => t.Encoding == FloppyEncoding.Mfm);
        image.Info.Heads.Should().Be(2);
        image.Info.SectorSize.Should().Be(256);

        foreach(FloppyTrackInfo track in image.FloppyTracks)
        {
            image.GetFloppyTrackLayout(track.Head, track.Track, 0, out _, out FloppySectorInfo[] sectors)
                 .Should()
                 .Be(ErrorNumber.NoError);

            sectors.Select(static s => (int)s.IdSector).Should().Equal(0, 1, 2, 3);

            for(uint s = 0; s < 4; s++)
            {
                image.ReadFloppySector(track.Head, track.Track, 0, s, out byte[] data, out FloppySectorInfo info)
                     .Should()
                     .Be(ErrorNumber.NoError);

                info.Status.Should().Be(SectorStatus.Dumped);
                info.Flags.Should().Be(FloppySectorFlags.None);

                info.Encoding.Should()
                    .Be(track.Track == 0 && track.Head == 0 && s < 2 ? FloppyEncoding.Fm : FloppyEncoding.Mfm);

                data.Should().Equal(Data(track.Track * 100 + (int)track.Head * 10 + (int)s, 256));
            }
        }
    }

    /// <summary>A single density disk with each byte stored once, as the single density option says</summary>
    [Test]
    public void Single_density_bytes_stored_once_are_read()
    {
        TrackBuilder builder = new(1);

        for(byte s = 0; s < 10; s++) builder.Sector(false, 0, 0, s, 1, Data(s, 256));

        Dmk image = Open(Write(0x50, 1, 0x0CC0, builder.Finish(0x0CC0)));

        image.FloppyTracks.Should().ContainSingle().Which.Encoding.Should().Be(FloppyEncoding.Fm);
        image.FloppyTracks[0].DataRateKbps.Should().Be(125);
        image.Info.Sectors.Should().Be(10);

        for(ulong s = 0; s < 10; s++)
        {
            image.ReadSector(s, false, out byte[] data, out SectorStatus status).Should().Be(ErrorNumber.NoError);
            status.Should().Be(SectorStatus.Dumped);
            data.Should().Equal(Data((int)s, 256));
        }
    }

    /// <summary>Bad CRCs, a deleted data mark and an ID with no data field are kept as they were read</summary>
    [Test]
    public void Errors_and_marks_are_kept()
    {
        TrackBuilder builder = new(2);
        builder.Sector(true, 0, 0, 1, 1, Data(1, 256));
        builder.Sector(true, 0, 0, 2, 1, Data(2, 256), badDataCrc: true);
        builder.Sector(true, 0, 0, 3, 1, Data(3, 256), badIdCrc: true);
        builder.Sector(true, 0, 0, 4, 1, Data(4, 256), 0xF8);
        builder.Sector(true, 0, 0, 5, 1, null, noData: true);

        Dmk image = Open(Write(0x10, 1, TRACK_LENGTH, builder.Finish()));

        image.GetFloppyTrackLayout(0, 0, 0, out _, out FloppySectorInfo[] sectors).Should().Be(ErrorNumber.NoError);

        sectors.Should().HaveCount(5);
        sectors[0].Flags.Should().Be(FloppySectorFlags.None);
        sectors[1].Flags.Should().Be(FloppySectorFlags.DataCrcError);
        sectors[1].Status.Should().Be(SectorStatus.Errored);
        sectors[2].Flags.Should().Be(FloppySectorFlags.IdCrcError);
        sectors[3].Flags.Should().Be(FloppySectorFlags.DeletedMark);
        sectors[4].Flags.Should().Be(FloppySectorFlags.NoDataField);
        sectors[4].Status.Should().Be(SectorStatus.NotDumped);

        image.ReadFloppySectorTag(0, 0, 0, 3, SectorTagType.FloppyDataMark, out byte[] mark)
             .Should()
             .Be(ErrorNumber.NoError);

        mark.Should().Equal(0xA1, 0xA1, 0xA1, 0xF8);

        image.ReadFloppySectorTag(0, 0, 0, 0, SectorTagType.FloppyAddressMark, out byte[] id)
             .Should()
             .Be(ErrorNumber.NoError);

        id.Take(5).Should().Equal(0xFE, 0, 0, 1, 1);
    }

    /// <summary>A data field that runs past the end of the track is read on from the track's start</summary>
    [Test]
    public void Data_field_wrapping_the_index_is_read()
    {
        TrackBuilder builder = new(2);
        builder.Sector(true, 0, 0, 1, 1, Data(1, 256));
        byte[] whole = builder.Finish(0x1000);

        // Rotate the track's bytes so the data field starts 100 bytes before its end
        int    body    = whole.Length - 0x80;
        ushort pointer = BitConverter.ToUInt16(whole, 0);
        int    idam    = pointer & 0x3FFF;
        int    shift   = body - (idam - 0x80) - 60;
        byte[] rotated = new byte[whole.Length];

        for(int i = 0; i < body; i++) rotated[0x80 + (i + shift) % body] = whole[0x80 + i];

        BitConverter.GetBytes((ushort)(0x8000 | 0x80 + (idam - 0x80 + shift) % body)).CopyTo(rotated, 0);

        Dmk image = Open(Write(0x10, 1, 0x1000, rotated));

        image.ReadFloppySector(0, 0, 0, 0, out byte[] data, out FloppySectorInfo info).Should().Be(ErrorNumber.NoError);
        info.Status.Should().Be(SectorStatus.Dumped);
        info.Flags.Should().HaveFlag(FloppySectorFlags.DataWrapsIndex);
        data.Should().Equal(Data(1, 256));
    }

    /// <summary>A file of another size, reserved header bytes set or a pointer to no ID mark: not a DMK image</summary>
    [Test]
    public void Other_files_are_not_identified()
    {
        TrackBuilder builder = new(2);
        builder.Sector(true, 0, 0, 1, 1, Data(1, 256));
        byte[] track = builder.Finish();

        string path = Write(0x10, 1, TRACK_LENGTH, track);
        Open(path).FloppyTracks.Should().ContainSingle();

        // One byte more
        path = Write(0x10, 1, TRACK_LENGTH, track);
        File.AppendAllBytes(path, [0]);
        Open(path, false);

        // A real drive's description instead of an image
        path = Write(0x10, 1, TRACK_LENGTH, track);
        byte[] bytes = File.ReadAllBytes(path);
        bytes[12] = 0x78;
        bytes[13] = 0x56;
        bytes[14] = 0x34;
        bytes[15] = 0x12;
        File.WriteAllBytes(path, bytes);
        Open(path, false);

        // A pointer to a byte that is not an ID address mark
        path  = Write(0x10, 1, TRACK_LENGTH, track);
        bytes = File.ReadAllBytes(path);
        bytes[16]++;
        File.WriteAllBytes(path, bytes);
        Open(path, false);
    }

    /// <summary>Every track of an image written to a new one, with the tags that keep its bad CRCs and marks</summary>
    static string Copy(Dmk input, string path)
    {
        Dmk output = new();

        output.Create(path, MediaType.Unknown, new Dictionary<string, string>(), 0, 0, 0, 0)
              .Should()
              .BeTrue(output.ErrorMessage);

        foreach(FloppyTrackInfo track in input.FloppyTracks)
        {
            input.ReadFloppyTrack(track.Head, track.Track, 0, out byte[] data, out FloppySectorInfo[] sectors)
                 .Should()
                 .Be(ErrorNumber.NoError);

            output.WriteFloppyTrack(track, sectors, data).Should().BeTrue(output.ErrorMessage);

            for(uint slot = 0; slot < sectors.Length; slot++)
            {
                foreach(SectorTagType tag in output.SupportedSectorTags)
                {
                    if(input.ReadFloppySectorTag(track.Head, track.Track, 0, slot, tag, out byte[] value) !=
                       ErrorNumber.NoError)
                        continue;

                    output.WriteFloppySectorTag(track.Head, track.Track, 0, slot, tag, value)
                          .Should()
                          .BeTrue(output.ErrorMessage);
                }
            }
        }

        output.Close().Should().BeTrue(output.ErrorMessage);

        return path;
    }

    /// <summary>An image written from another reads back with the same sectors, flags and data</summary>
    [Test]
    public void Written_image_reads_back()
    {
        List<byte[]> tracks = [];

        for(byte c = 0; c < 3; c++)
        {
            for(byte h = 0; h < 2; h++)
            {
                TrackBuilder builder = new(2);

                for(byte s = 0; s < 5; s++)
                {
                    bool mfm = c > 0 || s >= 2;

                    byte mark = s == 4 && c == 1 ? (byte)0xF8 : (byte)0xFB;

                    builder.Sector(mfm, c, h, s, 1, Data(c * 100 + h * 10 + s, 256), mark, c == 2 && s == 1,
                                   c == 2 && s == 3);
                }

                tracks.Add(builder.Finish());
            }
        }

        Dmk input  = Open(Write(0x00, 3, TRACK_LENGTH, tracks.ToArray()));
        Dmk output = Open(Copy(input, Path.Combine(_directory, "copy.dmk")));

        output.FloppyTracks.Should().HaveCount(input.FloppyTracks.Count);

        foreach(FloppyTrackInfo track in input.FloppyTracks)
        {
            input.ReadFloppyTrack(track.Head, track.Track, 0, out byte[] expected, out FloppySectorInfo[] before);
            output.ReadFloppyTrack(track.Head, track.Track, 0, out byte[] actual, out FloppySectorInfo[] after);

            output.FloppyTracks.Should().Contain(t => t.Head == track.Head && t.Track == track.Track &&
                                                      t.Encoding == track.Encoding);

            after.Select(static s => (s.IdCylinder, s.IdHead, s.IdSector, s.IdSizeCode, s.Flags, s.Encoding, s.Status))
                 .Should()
                 .Equal(before.Select(static s => (s.IdCylinder, s.IdHead, s.IdSector, s.IdSizeCode, s.Flags,
                                                   s.Encoding, s.Status)));

            actual.Should().Equal(expected);
        }
    }
}