// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : EzDisKlonePlusTests.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru unit testing.
//
// --[ Description ] ----------------------------------------------------------
//
//     Tests the EZ-DisKlone Plus floppy disk file reader on images built in memory.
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
using System.Text;
using Aaru.Checksums;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.Filters;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Images;

/// <summary>EZ-DisKlone Plus floppy disk files, built as EZ-DisKlone Plus 4.01 lays them out, read back</summary>
[TestFixture]
[Category("Unit")]
public class EzDisKlonePlusTests
{
    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-fdf-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    string _directory;
    int    _images;

    /// <summary>Cylinders, heads and sectors per track of each disk type</summary>
    static readonly (ushort cylinders, byte heads, ushort sectors, MediaType mediaType)[] _types =
    [
        (40, 1, 8, MediaType.DOS_525_SS_DD_8),
        (40, 1, 9, MediaType.DOS_525_SS_DD_9),
        (40, 2, 8, MediaType.DOS_525_DS_DD_8),
        (40, 2, 9, MediaType.DOS_525_DS_DD_9),
        (80, 2, 9, MediaType.DOS_35_DS_DD_9),
        (80, 2, 15, MediaType.DOS_525_HD),
        (80, 2, 18, MediaType.DOS_35_HD)
    ];

    /// <summary>CRC-16 with the IBM polynomial, as EZ-DisKlone Plus computes it</summary>
    static ushort Crc(byte[] data, int length)
    {
        CRC16IbmContext.Data(data, (uint)length, out byte[] crc);

        return (ushort)(crc[0] << 8 | crc[1]);
    }

    /// <summary>Compresses a track with runs of at most 127 bytes, as the format allows</summary>
    static byte[] Compress(byte[] track)
    {
        List<byte> output = [];
        int        pos    = 0;

        while(pos < track.Length)
        {
            int run = 1;

            while(pos + run < track.Length && run < 127 && track[pos + run] == track[pos]) run++;

            if(run >= 3)
            {
                output.Add((byte)(0x80 | run));
                output.Add(track[pos]);
                pos += run;

                continue;
            }

            int start = pos;

            while(pos < track.Length && pos - start < 127)
            {
                if(pos + 2 < track.Length && track[pos] == track[pos + 1] && track[pos] == track[pos + 2]) break;

                pos++;
            }

            output.Add((byte)(pos - start));

            for(int i = start; i < pos; i++) output.Add(track[i]);
        }

        return output.ToArray();
    }

    /// <summary>Contents of a track: runs and varying bytes, different in each track</summary>
    static byte[] TrackData(int track, int length)
    {
        byte[] data = new byte[length];

        for(int i = 0; i < length; i++) data[i] = (i / 64 & 1) == 0 ? (byte)track : (byte)(i * 7 + track);

        return data;
    }

    /// <summary>Builds the header of a file</summary>
    static byte[] Header(byte diskType, string description, byte cylinders)
    {
        byte[] header = new byte[128];
        header[0] = 0x1A;
        header[1] = (byte)'F';
        header[2] = (byte)'D';
        header[3] = (byte)'F';
        header[5] = diskType;
        Encoding.ASCII.GetBytes(description).CopyTo(header, 6);
        header[0x4F] = 1;
        header[0x50] = cylinders;

        ushort crc = Crc(header, 0x7E);
        header[0x7E] = (byte)(crc >> 8);
        header[0x7F] = (byte)(crc & 7);

        return header;
    }

    /// <summary>Builds the header of a track and appends it with its data</summary>
    static void AddTrack(List<byte> file, byte storage, byte[] stored, ushort? crc = null)
    {
        ushort value = crc ?? Crc(stored, stored.Length);

        file.Add(storage);
        file.Add((byte)value);
        file.Add((byte)(value >> 8));
        file.Add((byte)stored.Length);
        file.Add((byte)(stored.Length >> 8));
        file.AddRange(stored);
    }

    /// <summary>Builds a file with every stored track, compressing the odd ones</summary>
    static List<byte> Build(byte diskType, byte cylinders, out List<byte[]> tracks)
    {
        (ushort _, byte heads, ushort sectors, MediaType _) = _types[diskType];
        List<byte> file = [..Header(diskType, "aaru test disk", cylinders)];
        tracks = [];

        for(int track = 0; track < cylinders * heads; track++)
        {
            byte[] data = TrackData(track, sectors * 512);
            tracks.Add(data);

            if((track & 1) == 1)
                AddTrack(file, 1, Compress(data));
            else
                AddTrack(file, 0, data);
        }

        return file;
    }

    string Write(IEnumerable<byte> file)
    {
        string path = Path.Combine(_directory, $"image{_images++}.fdf");
        File.WriteAllBytes(path, [..file]);

        return path;
    }

    static EzDisKlonePlus Open(string path, bool identifies = true, ErrorNumber opens = ErrorNumber.NoError)
    {
        ZZZNoFilter filter = new();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        EzDisKlonePlus image = new();
        image.Identify(filter).Should().Be(identifies);

        if(identifies) image.Open(filter).Should().Be(opens);

        return image;
    }

    /// <summary>Every disk type gives its geometry, the tracks stored and the format filler after them</summary>
    [Test]
    public void Every_disk_type_is_read([Range(0, 6)] int diskType)
    {
        (ushort cylinders, byte heads, ushort sectors, MediaType mediaType) = _types[diskType];

        EzDisKlonePlus image = Open(Write(Build((byte)diskType, 3, out List<byte[]> tracks)));

        image.Info.MediaType.Should().Be(mediaType);
        image.Info.Cylinders.Should().Be(cylinders);
        image.Info.Heads.Should().Be(heads);
        image.Info.SectorsPerTrack.Should().Be(sectors);
        image.Info.SectorSize.Should().Be(512);
        image.Info.Sectors.Should().Be((ulong)(cylinders * heads * sectors));
        image.Info.Comments.Should().Be("aaru test disk");

        for(int track = 0; track < tracks.Count; track++)
        {
            image.ReadSectors((ulong)(track * sectors), false, sectors, out byte[] data, out SectorStatus[] status).
                  Should().
                  Be(ErrorNumber.NoError);

            data.Should().Equal(tracks[track]);
            status.Should().AllBeEquivalentTo(SectorStatus.Dumped);
        }

        image.ReadSector((ulong)(tracks.Count * sectors), false, out byte[] filler, out _).
              Should().
              Be(ErrorNumber.NoError);

        filler.Should().AllBeEquivalentTo((byte)0xF6);

        image.ReadSector(image.Info.Sectors - 1, false, out filler, out _).Should().Be(ErrorNumber.NoError);
        filler.Should().AllBeEquivalentTo((byte)0xF6);

        image.ReadSector(image.Info.Sectors, false, out _, out _).Should().Be(ErrorNumber.OutOfRange);
    }

    /// <summary>A file storing no cylinder is a formatted diskette</summary>
    [Test]
    public void File_without_cylinders_is_a_formatted_diskette()
    {
        EzDisKlonePlus image = Open(Write(Header(3, "", 0)));

        image.Info.Sectors.Should().Be(720);
        image.Info.Comments.Should().BeEmpty();

        image.ReadSectors(0, false, 720, out byte[] data, out _).Should().Be(ErrorNumber.NoError);
        data.Should().AllBeEquivalentTo((byte)0xF6);
    }

    /// <summary>Runs of the same byte and literals, at their longest, decompress to the track</summary>
    [Test]
    public void Longest_runs_and_literals_are_decompressed()
    {
        byte[] track = new byte[4096];

        for(int i = 0; i < 127; i++) track[i] = (byte)i;

        for(int i = 127; i < track.Length; i++) track[i] = 0xE5;

        List<byte> compressed = [127];
        compressed.AddRange(track[..127]);

        for(int left = track.Length - 127; left > 0; left -= 127)
        {
            compressed.Add((byte)(0x80 | Math.Min(127, left)));
            compressed.Add(0xE5);
        }

        List<byte> file = [..Header(0, "", 1)];
        AddTrack(file, 1, compressed.ToArray());

        EzDisKlonePlus image = Open(Write(file));

        image.ReadSectors(0, false, 8, out byte[] data, out _).Should().Be(ErrorNumber.NoError);
        data.Should().Equal(track);
    }

    /// <summary>A track that decompresses to more than a track keeps the bytes that make the track</summary>
    [Test]
    public void Longer_compressed_track_keeps_the_track()
    {
        byte[]     track      = TrackData(0, 4096);
        List<byte> compressed = [..Compress(track), 0x81, 0x00];
        List<byte> file       = [..Header(0, "", 1)];
        AddTrack(file, 1, compressed.ToArray());

        EzDisKlonePlus image = Open(Write(file));

        image.ReadSectors(0, false, 8, out byte[] data, out _).Should().Be(ErrorNumber.NoError);
        data.Should().Equal(track);
    }

    /// <summary>A track that decompresses to less than a track is refused, as EZ-DisKlone Plus does</summary>
    [Test]
    public void Short_compressed_track_is_refused()
    {
        List<byte> file = [..Header(0, "", 1)];
        AddTrack(file, 1, Compress(TrackData(0, 4000)));

        Open(Write(file), true, ErrorNumber.InvalidArgument);
    }

    /// <summary>A stored track that is not a whole track is refused</summary>
    [Test]
    public void Short_stored_track_is_refused()
    {
        List<byte> file = [..Header(0, "", 1)];
        AddTrack(file, 0, TrackData(0, 4000));

        Open(Write(file), true, ErrorNumber.InvalidArgument);
    }

    /// <summary>A track whose CRC does not match is refused</summary>
    [Test]
    public void Track_with_wrong_crc_is_refused()
    {
        byte[]     track = TrackData(0, 4096);
        List<byte> file  = [..Header(0, "", 1)];
        AddTrack(file, 0, track, (ushort)(Crc(track, track.Length) ^ 0x0100));

        Open(Write(file), true, ErrorNumber.InvalidArgument);
    }

    /// <summary>A track stored in a way EZ-DisKlone Plus does not know is refused</summary>
    [Test]
    public void Track_with_unknown_storage_is_refused()
    {
        List<byte> file = [..Header(0, "", 1)];
        AddTrack(file, 2, TrackData(0, 4096));

        Open(Write(file), true, ErrorNumber.InvalidArgument);
    }

    /// <summary>A file that ends before the tracks its header promises is refused</summary>
    [Test]
    public void Truncated_file_is_refused()
    {
        List<byte> file = Build(3, 2, out _);
        file.RemoveRange(file.Count - 100, 100);

        Open(Write(file), true, ErrorNumber.InvalidArgument);

        Open(Write(Header(3, "", 2)), true, ErrorNumber.InvalidArgument);
    }

    /// <summary>Headers EZ-DisKlone Plus would not load are not identified</summary>
    [Test]
    public void Wrong_headers_are_not_identified()
    {
        byte[] header = Header(6, "aaru", 0);
        Open(Write(header));

        // Checksum
        byte[] wrong = (byte[])header.Clone();
        wrong[0x7E] ^= 1;
        Open(Write(wrong), false);

        wrong = (byte[])header.Clone();
        wrong[0x7F] ^= 4;
        Open(Write(wrong), false);

        wrong = (byte[])header.Clone();
        wrong[10] ^= 0x20;
        Open(Write(wrong), false);

        // Magic, disk type, version and cylinders, with a good checksum
        Open(Write(Rechecksum(header, 0, 0x1B)), false);
        Open(Write(Rechecksum(header, 4, 1)), false);
        Open(Write(Rechecksum(header, 5, 7)), false);
        Open(Write(Rechecksum(header, 0x4F, 2)), false);
        Open(Write(Rechecksum(header, 0x50, 81)), false);
        Open(Write(Rechecksum(Header(3, "", 0), 0x50, 41)), false);

        // Shorter than a header
        Open(Write(header[..127]), false);
    }

    /// <summary>Changes a byte of a header and gives it a good checksum</summary>
    static byte[] Rechecksum(byte[] header, int offset, byte value)
    {
        byte[] changed = (byte[])header.Clone();
        changed[offset] = value;
        ushort crc = Crc(changed, 0x7E);
        changed[0x7E] = (byte)(crc >> 8);
        changed[0x7F] = (byte)(crc & 7);

        return changed;
    }
}