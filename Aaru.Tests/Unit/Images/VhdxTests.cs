// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : VhdxTests.cs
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
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Aaru.CommonTypes.Enums;
using Aaru.Core;
using Aaru.Filters;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Images;

/// <summary>Checks VHDX images built following the MS-VHDX specification</summary>
[TestFixture]
[Category("Unit")]
public class VhdxTests
{
    [OneTimeSetUp]
    public void InitTest() => PluginBase.Init();

    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("aaru-vhdx-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    const int MIB    = 1048576;
    const int SECTOR = 512;
    string    _directory;

#region Builder

    /// <summary>CRC-32C, bit by bit, independent of the implementation under test</summary>
    static uint Crc32C(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFFFFFF;

        foreach(byte b in data)
        {
            crc ^= b;

            for(int i = 0; i < 8; i++) crc = (crc & 1) != 0 ? crc >> 1 ^ 0x82F63B78 : crc >> 1;
        }

        return ~crc;
    }

    static void SetChecksum(Span<byte> structure)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(structure[4..], 0);
        BinaryPrimitives.WriteUInt32LittleEndian(structure[4..], Crc32C(structure));
    }

    static byte[] Random(int length, int seed)
    {
        byte[] data = new byte[length];
        new Random(seed).NextBytes(data);

        return data;
    }

    /// <summary>A log write, of 4 KiB of data or, when data is null, of zeros</summary>
    sealed record LogWrite(long Offset, byte[] Data, long ZeroLength = 0);

    /// <summary>Builds a VHDX file: headers, region tables, a 1 MiB log, metadata, BAT, blocks and bitmaps</summary>
    sealed class VhdxBuilder
    {
        const long LOG_OFFSET      = MIB;
        const long METADATA_OFFSET = 2 * MIB;
        const long BAT_OFFSET      = 3 * MIB;

        public readonly Dictionary<long, (ulong state, byte[] data)> Blocks = [];
        public readonly List<List<LogWrite>> LogEntries = [];
        public uint                         BlockSize     = MIB;
        public bool                         CorruptFirstRegionTable;
        public bool                         CorruptSecondHeader;
        public string                       Creator       = "Aaru tests";
        public Guid                         DataWriteGuid = Guid.NewGuid();
        public ulong                        FirstBatEntryBits;
        public List<(string key, string value)> Locators;
        public int                          LocatorOffset = 0x10100;
        public Guid                         LogEntryGuid  = Guid.Empty;
        public Guid[]                       LogGuids      = [Guid.Empty, Guid.Empty];
        public uint                         LogicalSectorSize  = SECTOR;
        public uint                         PhysicalSectorSize = 4096;
        public ulong[]                      Sequences          = [10, 11];
        public ulong                        Size               = 64 * MIB;
        public ushort                       Version            = 1;

        public long ChunkRatio => (1L << 23) * LogicalSectorSize / BlockSize;
        public long BatOffset  => BAT_OFFSET;

        public void Write(string path)
        {
            long dataBlocks   = (long)((Size + BlockSize - 1) / BlockSize);
            long bitmapBlocks = (dataBlocks + ChunkRatio - 1) / ChunkRatio;

            long batEntries = Locators != null
                                  ? bitmapBlocks * (ChunkRatio + 1)
                                  : dataBlocks + (dataBlocks - 1) / ChunkRatio;

            long    batLength = (batEntries * 8 + MIB - 1) / MIB * MIB;
            ulong[] bat       = new ulong[batEntries];
            long    next      = BAT_OFFSET + batLength;

            using FileStream fs = new(path, FileMode.CreateNew);

            byte[] id = new byte[65536];
            Encoding.ASCII.GetBytes("vhdxfile").CopyTo(id, 0);
            Encoding.Unicode.GetBytes(Creator).CopyTo(id, 8);
            fs.Write(id);

            Dictionary<long, byte[]> bitmaps = [];

            foreach(KeyValuePair<long, (ulong state, byte[] data)> block in Blocks.OrderBy(static b => b.Key))
            {
                long index = block.Key + block.Key / ChunkRatio;

                if(block.Value.data is null)
                {
                    bat[index] = block.Value.state;

                    continue;
                }

                bat[index] = block.Value.state | (ulong)(next / MIB) << 20;
                fs.Position = next;
                fs.Write(block.Value.data);
                next += BlockSize;

                if(block.Value.state != 7) continue;

                // Partially present blocks have their even sectors in this file
                long sectorsPerBlock = BlockSize / LogicalSectorSize;

                for(long s = 0; s < sectorsPerBlock; s += 2)
                {
                    long sector = block.Key * sectorsPerBlock + s;
                    long chunk  = sector >> 23;

                    if(!bitmaps.TryGetValue(chunk, out byte[] bitmap)) bitmaps[chunk] = bitmap = new byte[MIB];

                    long inChunk = sector & (1L << 23) - 1;
                    bitmap[inChunk / 8] |= (byte)(1 << (int)(inChunk % 8));
                }
            }

            foreach(KeyValuePair<long, byte[]> bitmap in bitmaps)
            {
                bat[bitmap.Key * (ChunkRatio + 1) + ChunkRatio] = 6 | (ulong)(next / MIB) << 20;
                fs.Position                                     = next;
                fs.Write(bitmap.Value);
                next += MIB;
            }

            bat[0] |= FirstBatEntryBits;
            fs.SetLength(next);

            byte[] batBytes = new byte[batLength];

            for(int i = 0; i < bat.Length; i++)
                BinaryPrimitives.WriteUInt64LittleEndian(batBytes.AsSpan(i * 8), bat[i]);

            fs.Position = BAT_OFFSET;
            fs.Write(batBytes);

            WriteHeaders(fs);
            WriteRegionTables(fs, batLength);
            WriteMetadata(fs);
            WriteLog(fs, next);
        }

        void WriteHeaders(FileStream fs)
        {
            for(int i = 0; i < 2; i++)
            {
                byte[] header = new byte[4096];
                Encoding.ASCII.GetBytes("head").CopyTo(header, 0);
                BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(8), Sequences[i]);
                Guid.NewGuid().TryWriteBytes(header.AsSpan(16));
                DataWriteGuid.TryWriteBytes(header.AsSpan(32));
                LogGuids[i].TryWriteBytes(header.AsSpan(48));
                BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(64), 0);
                BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(66), Version);
                BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(68), MIB);
                BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(72), LOG_OFFSET);
                SetChecksum(header);

                if(i == 1 && CorruptSecondHeader) header[100] ^= 0xFF;

                fs.Position = (i + 1) * 65536;
                fs.Write(header);
            }
        }

        void WriteRegionTables(FileStream fs, long batLength)
        {
            for(int i = 0; i < 2; i++)
            {
                byte[] table = new byte[65536];
                Encoding.ASCII.GetBytes("regi").CopyTo(table, 0);
                BinaryPrimitives.WriteUInt32LittleEndian(table.AsSpan(8), 2);
                new Guid("2DC27766-F623-4200-9D64-115E9BFD4A08").TryWriteBytes(table.AsSpan(16));
                BinaryPrimitives.WriteUInt64LittleEndian(table.AsSpan(32), BAT_OFFSET);
                BinaryPrimitives.WriteUInt32LittleEndian(table.AsSpan(40), (uint)batLength);
                BinaryPrimitives.WriteUInt32LittleEndian(table.AsSpan(44), 1);
                new Guid("8B7CA206-4790-4B9A-B8FE-575F050F886E").TryWriteBytes(table.AsSpan(48));
                BinaryPrimitives.WriteUInt64LittleEndian(table.AsSpan(64), METADATA_OFFSET);
                BinaryPrimitives.WriteUInt32LittleEndian(table.AsSpan(72), MIB);
                BinaryPrimitives.WriteUInt32LittleEndian(table.AsSpan(76), 1);
                SetChecksum(table);

                // Points the BAT to the metadata, after the checksum was computed
                if(i == 0 && CorruptFirstRegionTable)
                    BinaryPrimitives.WriteUInt64LittleEndian(table.AsSpan(32), METADATA_OFFSET);

                fs.Position = (i + 3) * 65536;
                fs.Write(table);
            }
        }

        void WriteMetadata(FileStream fs)
        {
            byte[] metadata = new byte[MIB];
            Encoding.ASCII.GetBytes("metadata").CopyTo(metadata, 0);
            List<(Guid id, int offset, byte[] value, uint flags)> items = [];
            int                                                   offset = 0x10000;

            void Add(string guid, byte[] value, uint flags)
            {
                items.Add((new Guid(guid), offset, value, flags));
                offset += 64;
            }

            byte[] parameters = new byte[8];
            BinaryPrimitives.WriteUInt32LittleEndian(parameters, BlockSize);
            BinaryPrimitives.WriteUInt32LittleEndian(parameters.AsSpan(4), Locators != null ? 2u : 0u);
            Add("CAA16737-FA36-4D43-B3B6-33F0AA44E76B", parameters,                                   4);
            Add("2FA54224-CD1B-4876-B211-5DBED83BF4B8", BitConverter.GetBytes(Size),                  6);
            Add("8141BF1D-A96F-4709-BA47-F233A8FAAB5F", BitConverter.GetBytes(LogicalSectorSize),     6);
            Add("CDA348C7-445D-4471-9CC9-E9885251C556", BitConverter.GetBytes(PhysicalSectorSize),    6);
            Add("BECA12AB-B2E6-4523-93EF-C309E000C746", Guid.NewGuid().ToByteArray(),                 6);

            if(Locators != null)
            {
                // Keys and values are at offsets from the start of this item
                List<byte> locator = [];
                List<byte> strings = [];
                locator.AddRange(new Guid("B04AEFB7-D19E-4A81-B789-25B8E9445913").ToByteArray());
                locator.AddRange(BitConverter.GetBytes((ushort)0));
                locator.AddRange(BitConverter.GetBytes((ushort)Locators.Count));
                int stringsStart = 20 + 12 * Locators.Count;

                foreach((string key, string value) in Locators)
                {
                    byte[] keyBytes   = Encoding.Unicode.GetBytes(key);
                    byte[] valueBytes = Encoding.Unicode.GetBytes(value);
                    locator.AddRange(BitConverter.GetBytes(stringsStart + strings.Count));
                    strings.AddRange(keyBytes);
                    locator.AddRange(BitConverter.GetBytes(stringsStart + strings.Count));
                    strings.AddRange(valueBytes);
                    locator.AddRange(BitConverter.GetBytes((ushort)keyBytes.Length));
                    locator.AddRange(BitConverter.GetBytes((ushort)valueBytes.Length));
                }

                items.Add((new Guid("A8D35F2D-B30B-454D-ABF7-D3D84834AB0C"), LocatorOffset, [..locator, ..strings],
                           4));
            }

            BinaryPrimitives.WriteUInt16LittleEndian(metadata.AsSpan(10), (ushort)items.Count);

            for(int i = 0; i < items.Count; i++)
            {
                int entry = 32 + 32 * i;
                items[i].id.TryWriteBytes(metadata.AsSpan(entry));
                BinaryPrimitives.WriteUInt32LittleEndian(metadata.AsSpan(entry + 16), (uint)items[i].offset);
                BinaryPrimitives.WriteUInt32LittleEndian(metadata.AsSpan(entry + 20), (uint)items[i].value.Length);
                BinaryPrimitives.WriteUInt32LittleEndian(metadata.AsSpan(entry + 24), items[i].flags);
                items[i].value.CopyTo(metadata, items[i].offset);
            }

            fs.Position = METADATA_OFFSET;
            fs.Write(metadata);
        }

        void WriteLog(FileStream fs, long fileLength)
        {
            long  position = LOG_OFFSET;
            ulong sequence = 100;

            foreach(List<LogWrite> writes in LogEntries)
            {
                LogWrite[] data              = writes.Where(static w => w.Data != null).ToArray();
                int        descriptorSectors = (writes.Count + 2 + 127) / 128;
                byte[]     entry             = new byte[(descriptorSectors + data.Length) * 4096];

                Encoding.ASCII.GetBytes("loge").CopyTo(entry, 0);
                BinaryPrimitives.WriteUInt32LittleEndian(entry.AsSpan(8),  (uint)entry.Length);
                BinaryPrimitives.WriteUInt32LittleEndian(entry.AsSpan(12), 0);
                BinaryPrimitives.WriteUInt64LittleEndian(entry.AsSpan(16), sequence);
                BinaryPrimitives.WriteUInt32LittleEndian(entry.AsSpan(24), (uint)writes.Count);
                LogEntryGuid.TryWriteBytes(entry.AsSpan(32));
                BinaryPrimitives.WriteUInt64LittleEndian(entry.AsSpan(48), (ulong)fileLength);
                BinaryPrimitives.WriteUInt64LittleEndian(entry.AsSpan(56), (ulong)fileLength);

                int dataIndex = 0;

                for(int i = 0; i < writes.Count; i++)
                {
                    Span<byte> descriptor = entry.AsSpan(64 + i * 32, 32);
                    BinaryPrimitives.WriteUInt64LittleEndian(descriptor[16..], (ulong)writes[i].Offset);
                    BinaryPrimitives.WriteUInt64LittleEndian(descriptor[24..], sequence);

                    if(writes[i].Data is null)
                    {
                        Encoding.ASCII.GetBytes("zero").CopyTo(descriptor);
                        BinaryPrimitives.WriteUInt64LittleEndian(descriptor[8..], (ulong)writes[i].ZeroLength);

                        continue;
                    }

                    // The first 8 and last 4 bytes of the sector are in the descriptor
                    Encoding.ASCII.GetBytes("desc").CopyTo(descriptor);
                    writes[i].Data.AsSpan(4092, 4).CopyTo(descriptor[4..]);
                    writes[i].Data.AsSpan(0, 8).CopyTo(descriptor[8..]);

                    Span<byte> sector = entry.AsSpan((descriptorSectors + dataIndex++) * 4096, 4096);
                    Encoding.ASCII.GetBytes("data").CopyTo(sector);
                    BinaryPrimitives.WriteUInt32LittleEndian(sector[4..], (uint)(sequence >> 32));
                    writes[i].Data.AsSpan(8, 4084).CopyTo(sector[8..]);
                    BinaryPrimitives.WriteUInt32LittleEndian(sector[4092..], (uint)sequence);
                }

                SetChecksum(entry);
                fs.Position = position;
                fs.Write(entry);
                position += entry.Length;
                sequence++;
            }
        }
    }

    static Vhdx OpenImage(string path, ErrorNumber expected = ErrorNumber.NoError)
    {
        ZZZNoFilter filter = new();
        filter.Open(path).Should().Be(ErrorNumber.NoError);

        Vhdx image = new();
        image.Open(filter).Should().Be(expected);

        return image;
    }

    static byte[] ReadAll(Vhdx image)
    {
        image.ReadSectors(0, false, (uint)image.Info.Sectors, out byte[] buffer, out _)
             .Should()
             .Be(ErrorNumber.NoError);

        return buffer;
    }

#endregion

    /// <summary>A dynamic image with a fully present first block, and a log that changes it</summary>
    VhdxBuilder LoggedImage(out byte[] original, out byte[] replayed)
    {
        Guid        logGuid = Guid.NewGuid();
        VhdxBuilder builder = new() { LogGuids = [Guid.Empty, logGuid], LogEntryGuid = logGuid };
        byte[]      block   = Random(MIB, 1);
        builder.Blocks[0] = (6, block);

        original = new byte[64 * MIB];
        block.CopyTo(original, 0);

        // The first block is at the start of the payload, right after the 1 MiB BAT. Two entries in sequence: 4 KiB of
        // data, 8 KiB of zeros, and then more data.
        const long first  = 4 * MIB;
        byte[]     data1  = Random(4096, 2);
        byte[]     data2  = Random(4096, 3);
        builder.LogEntries.Add([new LogWrite(first, data1), new LogWrite(first + 65536, null, 8192)]);
        builder.LogEntries.Add([new LogWrite(first + 131072, data2)]);

        replayed = (byte[])original.Clone();
        data1.CopyTo(replayed, 0);
        Array.Clear(replayed, 65536, 8192);
        data2.CopyTo(replayed, 131072);

        return builder;
    }

    [Test]
    public void LogIsReplayedInMemoryWithoutModifyingTheFile()
    {
        string path = Path.Combine(_directory, "logged.vhdx");
        LoggedImage(out _, out byte[] replayed).Write(path);
        byte[] hash = SHA256.HashData(File.ReadAllBytes(path));

        ReadAll(OpenImage(path)).Should().Equal(replayed);

        SHA256.HashData(File.ReadAllBytes(path)).Should().Equal(hash);
    }

    [Test]
    public void LogEntriesOfAnotherLogAreNotReplayed()
    {
        string      path    = Path.Combine(_directory, "stale.vhdx");
        VhdxBuilder builder = LoggedImage(out byte[] original, out _);
        builder.LogEntryGuid = Guid.NewGuid();
        builder.Write(path);

        ReadAll(OpenImage(path)).Should().Equal(original);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void CurrentHeaderIsTheValidOneWithHighestSequence(bool corruptSecond)
    {
        // Only the second header, with the highest sequence number, has the log
        string      path    = Path.Combine(_directory, "headers.vhdx");
        VhdxBuilder builder = LoggedImage(out byte[] original, out byte[] replayed);
        builder.CorruptSecondHeader = corruptSecond;
        builder.Write(path);

        ReadAll(OpenImage(path)).Should().Equal(corruptSecond ? original : replayed);
    }

    [Test]
    public void FirstRegionTableWithWrongChecksumIsSkipped()
    {
        string      path    = Path.Combine(_directory, "region.vhdx");
        VhdxBuilder builder = new() { CorruptFirstRegionTable = true };
        byte[]      block   = Random(MIB, 4);
        builder.Blocks[5] = (6, block);
        builder.Write(path);

        byte[] expected = new byte[64 * MIB];
        block.CopyTo(expected, 5 * MIB);

        ReadAll(OpenImage(path)).Should().Equal(expected);
    }

    /// <summary>Writes a parent with random data and returns its data write GUID</summary>
    Guid WriteParent(string name, ulong size, int seed, out byte[] data)
    {
        VhdxBuilder parent = new() { Size = size };
        data = new byte[Math.Min(size, 64 * MIB)];

        for(long block = 0; block < data.Length / MIB; block++)
        {
            byte[] content = Random(MIB, seed + (int)block);
            parent.Blocks[block] = (6, content);
            content.CopyTo(data, block * MIB);
        }

        parent.Write(Path.Combine(_directory, name));

        return parent.DataWriteGuid;
    }

    [Test]
    public void DifferencingImageReadsChildAndParent()
    {
        Guid linkage = WriteParent("parent.vhdx", 64 * MIB, 100, out byte[] parentData);

        // A decoy where the absolute path points, the relative path must be tried first and the linkage must match
        WriteParent("decoy.vhdx", 64 * MIB, 500, out _);

        byte[] full    = Random(MIB, 5);
        byte[] partial = Random(MIB, 6);
        byte[] last    = Random(MIB, 7);

        VhdxBuilder child = new()
        {
            Locators =
            [
                ("parent_linkage", linkage.ToString("B")),
                ("absolute_win32_path", string.Join('\\', "C:", "Elsewhere", "decoy.vhdx")),
                ("relative_path", @".\parent.vhdx")
            ]
        };

        child.Blocks[0]  = (6, full);
        child.Blocks[1]  = (7, partial);
        child.Blocks[3]  = (2, null);
        child.Blocks[63] = (7, last);
        child.Write(Path.Combine(_directory, "child.vhdx"));

        byte[] expected = (byte[])parentData.Clone();
        full.CopyTo(expected, 0);
        Array.Clear(expected, 3 * MIB, MIB);

        for(int sector = 0; sector < MIB / SECTOR; sector += 2)
        {
            Array.Copy(partial, sector * SECTOR, expected, MIB      + sector * SECTOR, SECTOR);
            Array.Copy(last,    sector * SECTOR, expected, 63 * MIB + sector * SECTOR, SECTOR);
        }

        ReadAll(OpenImage(Path.Combine(_directory, "child.vhdx"))).Should().Equal(expected);
    }

    [Test]
    public void DifferencingImageWithAnotherParentLinkageIsRefused()
    {
        WriteParent("parent.vhdx", 64 * MIB, 100, out _);

        VhdxBuilder child = new()
        {
            Locators = [("parent_linkage", Guid.NewGuid().ToString("B")), ("relative_path", @".\parent.vhdx")]
        };

        child.Write(Path.Combine(_directory, "child.vhdx"));

        OpenImage(Path.Combine(_directory, "child.vhdx"), ErrorNumber.InOutError);
    }

    [Test]
    public void SectorBitmapOfTheLastChunkIsRead()
    {
        // Two chunks of 4 GiB, the last block is in the second one
        const ulong size    = 4100UL * MIB;
        Guid        linkage = WriteParent("parent.vhdx", size, 100, out _);
        byte[]      last    = Random(MIB, 8);

        VhdxBuilder child = new()
        {
            Size     = size,
            Locators = [("parent_linkage", linkage.ToString("B")), ("relative_path", "parent.vhdx")]
        };

        child.Blocks[4099] = (7, last);
        child.Write(Path.Combine(_directory, "child.vhdx"));

        Vhdx image = OpenImage(Path.Combine(_directory, "child.vhdx"));

        image.ReadSectors(4099UL * MIB / SECTOR, false, 8, out byte[] buffer, out _).Should().Be(ErrorNumber.NoError);

        // Even sectors from the child, odd ones from the parent, empty there
        for(int sector = 0; sector < 8; sector++)
        {
            buffer.AsSpan(sector * SECTOR, SECTOR)
                  .ToArray()
                  .Should()
                  .Equal(sector % 2 == 0 ? last.AsSpan(sector * SECTOR, SECTOR).ToArray() : new byte[SECTOR]);
        }
    }

    [TestCase(524288u,   512u,  4096u, 64UL * MIB,       (ushort)1, "block size under 1 MiB")]
    [TestCase(3145728u,  512u,  4096u, 64UL * MIB,       (ushort)1, "block size not a power of two")]
    [TestCase(1048576u,  1024u, 4096u, 64UL * MIB,       (ushort)1, "logical sector size")]
    [TestCase(1048576u,  512u,  2048u, 64UL * MIB,       (ushort)1, "physical sector size")]
    [TestCase(1048576u,  512u,  4096u, 64UL * MIB + 100, (ushort)1, "virtual size not a multiple of sector")]
    [TestCase(1048576u,  512u,  4096u, 64UL * MIB,       (ushort)2, "version")]
    public void InvalidValuesAreRefused(uint   blockSize, uint logical, uint physical, ulong size, ushort version,
                                        string reason)
    {
        string path = Path.Combine(_directory, "invalid.vhdx");

        new VhdxBuilder
        {
            BlockSize          = blockSize,
            LogicalSectorSize  = logical,
            PhysicalSectorSize = physical,
            Size               = size,
            Version            = version
        }.Write(path);

        ZZZNoFilter filter = new();
        filter.Open(path).Should().Be(ErrorNumber.NoError);
        new Vhdx().Open(filter).Should().NotBe(ErrorNumber.NoError, reason);
    }

    [TestCase(1UL << 18, 6UL, "reserved bit 18")]
    [TestCase(1UL << 3,  6UL, "reserved bit 3")]
    [TestCase(0UL,       4UL, "reserved state 4")]
    [TestCase(0UL,       5UL, "reserved state 5")]
    public void ReservedBatBitsAndStatesAreRefused(ulong bits, ulong state, string reason)
    {
        string      path    = Path.Combine(_directory, "reserved.vhdx");
        VhdxBuilder builder = new() { FirstBatEntryBits = bits };
        builder.Blocks[0] = (state, Random(MIB, 9));
        builder.Write(path);

        OpenImage(path).ReadSector(0, false, out _, out _).Should().Be(ErrorNumber.InvalidArgument, reason);
    }

    [Test]
    public void CreatorHasNoPadding()
    {
        string path = Path.Combine(_directory, "creator.vhdx");
        new VhdxBuilder { Creator = "Hyper-V test" }.Write(path);

        OpenImage(path).Info.Application.Should().Be("Hyper-V test");
    }
}