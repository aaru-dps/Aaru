// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Sqlite.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Reads the tables of the SQLite databases older FluxEngine flux files are.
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
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Aaru.Helpers;

namespace Aaru.Images;

public sealed partial class FluxEngine
{
    /// <summary>
    ///     Reads the rows of the tables of a SQLite 3 database, as the SQLite file format documentation describes it
    ///     (sqlite.org/fileformat2.html): table b-trees only, read-only, no journal
    /// </summary>
    sealed class SqliteReader
    {
        const int HEADER_SIZE = 100;
        /// <summary>Page types of b-tree pages</summary>
        const byte INTERIOR_TABLE = 0x05;
        const byte LEAF_TABLE = 0x0D;
        /// <summary>Most pages a b-tree is walked through, against loops in a damaged file</summary>
        const int MAX_PAGES = 1 << 24;

        readonly Encoding _encoding;
        readonly uint     _pageSize;
        readonly uint     _pages;
        readonly Stream   _stream;
        readonly uint     _usable;

        SqliteReader(Stream stream, uint pageSize, uint usable, uint pages, Encoding encoding)
        {
            _stream   = stream;
            _pageSize = pageSize;
            _usable   = usable;
            _pages    = pages;
            _encoding = encoding;
        }

        /// <summary>Opens a database</summary>
        /// <returns>The reader, <c>null</c> if the stream is not a SQLite 3 database this reader can read</returns>
        public static SqliteReader Open(Stream stream)
        {
            if(stream.Length < HEADER_SIZE) return null;

            byte[] header = new byte[HEADER_SIZE];
            stream.Position = 0;
            stream.EnsureRead(header, 0, HEADER_SIZE);

            if(!header.AsSpan(0, 16).SequenceEqual(_sqliteMagic)) return null;

            // Page size is a power of two from 512 to 32768, or 1 for 65536
            uint pageSize = BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(16));

            if(pageSize == 1) pageSize = 65536;

            if(pageSize < 512 || (pageSize & pageSize - 1) != 0) return null;

            uint usable = pageSize - header[20];

            if(usable < 480) return null;

            // The page count in the header is only valid when the change counters agree; the file length says it
            uint pages = (uint)(stream.Length / pageSize);

            Encoding encoding = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(56)) switch
                                {
                                    2 => Encoding.Unicode,
                                    3 => Encoding.BigEndianUnicode,
                                    _ => Encoding.UTF8
                                };

            return new SqliteReader(stream, pageSize, usable, pages, encoding);
        }

        byte[] ReadPage(uint page)
        {
            if(page < 1 || page > _pages) throw new InvalidDataException();

            byte[] data = new byte[_pageSize];
            _stream.Position = (long)(page - 1) * _pageSize;
            _stream.EnsureRead(data, 0, (int)_pageSize);

            return data;
        }

        /// <summary>Reads a SQLite varint, big-endian, seven bits per byte but the ninth, that gives eight</summary>
        static long ReadVarint(ReadOnlySpan<byte> buffer, ref int position)
        {
            ulong value = 0;

            for(int i = 0; i < 9; i++)
            {
                if(position >= buffer.Length) throw new InvalidDataException();

                byte b = buffer[position++];

                if(i == 8) return (long)(value << 8 | b);

                value = value << 7 | (uint)(b & 0x7F);

                if((b & 0x80) == 0) break;
            }

            return (long)value;
        }

        /// <summary>Gets the schema: type, name, table name, root page and SQL of everything in the database</summary>
        public List<(string type, string name, string table, long rootPage, string sql)> Schema()
        {
            List<(string type, string name, string table, long rootPage, string sql)> schema = [];

            foreach(object[] row in Rows(1))
            {
                if(row.Length < 5) continue;

                schema.Add((row[0] as string, row[1] as string, row[2] as string, row[3] as long? ?? 0,
                            row[4] as string));
            }

            return schema;
        }

        /// <summary>Gets the rows of a table, in rowid order</summary>
        /// <param name="rootPage">Root page of the table's b-tree</param>
        /// <returns>The values of each row: <c>null</c>, <see cref="long" />, <see cref="double" />,
        ///     <see cref="string" /> or <see cref="byte" /> arrays</returns>
        public IEnumerable<object[]> Rows(long rootPage)
        {
            Stack<uint> pending = new();
            pending.Push((uint)rootPage);
            int visited = 0;

            while(pending.Count > 0)
            {
                if(++visited > MAX_PAGES) throw new InvalidDataException();

                uint   number = pending.Pop();
                byte[] page   = ReadPage(number);
                int    start  = number == 1 ? HEADER_SIZE : 0;
                byte   type   = page[start];
                int    cells  = BinaryPrimitives.ReadUInt16BigEndian(page.AsSpan(start + 3));

                switch(type)
                {
                    case INTERIOR_TABLE:
                    {
                        // Children are pushed last to first, so they are walked first to last, then the right-most
                        pending.Push(BinaryPrimitives.ReadUInt32BigEndian(page.AsSpan(start + 8)));

                        for(int c = cells - 1; c >= 0; c--)
                        {
                            int cell = BinaryPrimitives.ReadUInt16BigEndian(page.AsSpan(start + 12 + c * 2));
                            pending.Push(BinaryPrimitives.ReadUInt32BigEndian(page.AsSpan(cell)));
                        }

                        break;
                    }
                    case LEAF_TABLE:
                        for(int c = 0; c < cells; c++)
                        {
                            int cell = BinaryPrimitives.ReadUInt16BigEndian(page.AsSpan(start + 8 + c * 2));

                            yield return ParseRecord(ReadPayload(page, cell));
                        }

                        break;
                    default:
                        throw new InvalidDataException();
                }
            }
        }

        /// <summary>Reads the payload of a cell of a table leaf page, with what overflows to other pages</summary>
        byte[] ReadPayload(byte[] page, int cell)
        {
            int  position = cell;
            long size     = ReadVarint(page, ref position);
            ReadVarint(page, ref position); // rowid

            if(size < 0 || size > int.MaxValue) throw new InvalidDataException();

            // How much of the payload is in the page, per the file format documentation
            long maxLocal = _usable - 35;
            long local    = size;

            if(size > maxLocal)
            {
                long minLocal = (_usable - 12) * 32 / 255 - 23;
                long k        = minLocal + (size - minLocal) % (_usable - 4);
                local = k <= maxLocal ? k : minLocal;
            }

            if(position + local > page.Length) throw new InvalidDataException();

            byte[] payload = new byte[size];
            Array.Copy(page, position, payload, 0, local);

            if(local == size) return payload;

            // Overflow pages: the next one's number, then the rest of the payload
            uint overflow = BinaryPrimitives.ReadUInt32BigEndian(page.AsSpan(position + (int)local));
            long done     = local;
            int  pages    = 0;

            while(done < size)
            {
                if(overflow == 0 || ++pages > MAX_PAGES) throw new InvalidDataException();

                byte[] next  = ReadPage(overflow);
                long   chunk = Math.Min(size - done, _usable - 4);
                Array.Copy(next, 4, payload, done, chunk);
                done     += chunk;
                overflow =  BinaryPrimitives.ReadUInt32BigEndian(next);
            }

            return payload;
        }

        /// <summary>Gets the values of a record</summary>
        object[] ParseRecord(byte[] record)
        {
            int  position   = 0;
            long headerSize = ReadVarint(record, ref position);

            if(headerSize < 1 || headerSize > record.Length) throw new InvalidDataException();

            List<long> types = [];

            while(position < headerSize) types.Add(ReadVarint(record, ref position));

            object[] values = new object[types.Count];
            int      body   = (int)headerSize;

            for(int i = 0; i < types.Count; i++)
            {
                long type   = types[i];
                int  length = SerialLength(type);

                if(length < 0 || body + length > record.Length) throw new InvalidDataException();

                ReadOnlySpan<byte> bytes = record.AsSpan(body, length);
                body += length;

                values[i] = type switch
                            {
                                0                        => null,
                                >= 1 and <= 6            => SignedBigEndian(bytes),
                                7                        => BinaryPrimitives.ReadDoubleBigEndian(bytes),
                                8                        => 0L,
                                9                        => 1L,
                                >= 12 when type % 2 == 0 => bytes.ToArray(),
                                >= 13                    => _encoding.GetString(bytes),
                                _                        => throw new InvalidDataException()
                            };
            }

            return values;
        }

        /// <summary>Gets the length of a value of a serial type</summary>
        static int SerialLength(long type)
        {
            return type switch
                   {
                       0 or 8 or 9               => 0,
                       1                         => 1,
                       2                         => 2,
                       3                         => 3,
                       4                         => 4,
                       5                         => 6,
                       6 or 7                    => 8,
                       >= 12 and <= int.MaxValue => (int)((type - 12) / 2),
                       _                         => -1
                   };
        }

        static long SignedBigEndian(ReadOnlySpan<byte> bytes)
        {
            long value = (sbyte)bytes[0];

            for(int i = 1; i < bytes.Length; i++) value = value << 8 | bytes[i];

            return value;
        }
    }
}