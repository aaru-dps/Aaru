// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : ReplayedStream.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Read-only view of a VHDX file with its log replayed in memory.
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
using Aaru.Helpers;

namespace Aaru.Images;

public sealed partial class Vhdx
{
#region Nested type: ReplayedStream

    /// <summary>
    ///     Read-only view of a VHDX file with the writes of its log applied, without modifying the file. Log writes are
    ///     always whole 4 KiB sectors at 4 KiB aligned offsets.
    /// </summary>
    sealed class ReplayedStream : Stream
    {
        readonly Stream                 _baseStream;
        readonly Dictionary<long, byte[]> _sectors = [];
        readonly List<(long start, long end)> _zeroes = [];
        long                            _length;
        long                            _position;

        internal ReplayedStream(Stream baseStream)
        {
            _baseStream = baseStream;
            _length     = baseStream.Length;
        }

        public override bool CanRead  => true;
        public override bool CanSeek  => true;
        public override bool CanWrite => false;
        public override long Length   => _length;

        public override long Position
        {
            get => _position;
            set => _position = value;
        }

        /// <summary>Applies a data descriptor, a whole 4 KiB sector</summary>
        internal void WriteSector(long offset, byte[] data)
        {
            _sectors[offset] = data;
            _length          = Math.Max(_length, offset + LOG_SECTOR_SIZE);
        }

        /// <summary>Applies a zero descriptor, replacing any sector written before in that range</summary>
        internal void WriteZeroes(long offset, long length)
        {
            foreach(long sector in _sectors.Keys.Where(s => s >= offset && s < offset + length).ToList())
                _sectors.Remove(sector);

            _zeroes.Add((offset, offset + length));
            _length = Math.Max(_length, offset + length);
        }

        /// <summary>Makes the file at least as long as the log says</summary>
        internal void Extend(long length) => _length = Math.Max(_length, length);

        public override int Read(byte[] buffer, int offset, int count)
        {
            int read = 0;

            while(read < count && _position < _length)
            {
                long sector   = _position & ~(LOG_SECTOR_SIZE - 1L);
                int  inSector = (int)(_position - sector);
                int  chunk    = (int)Math.Min(Math.Min(count - read, LOG_SECTOR_SIZE - inSector), _length - _position);

                if(_sectors.TryGetValue(sector, out byte[] data))
                    Array.Copy(data, inSector, buffer, offset + read, chunk);
                else if(_zeroes.Any(z => _position >= z.start && _position < z.end))
                    Array.Clear(buffer, offset + read, chunk);
                else
                {
                    int fromFile = (int)Math.Clamp(_baseStream.Length - _position, 0, chunk);
                    _baseStream.Position = _position;
                    _baseStream.EnsureRead(buffer, offset + read, fromFile);

                    // Past the end of the file, as the log may make the file larger
                    Array.Clear(buffer, offset + read + fromFile, chunk - fromFile);
                }

                read      += chunk;
                _position += chunk;
            }

            return read;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            _position = origin switch
                        {
                            SeekOrigin.Begin   => offset,
                            SeekOrigin.Current => _position + offset,
                            _                  => _length   + offset
                        };

            return _position;
        }

        public override void Flush() { }

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

#endregion
}