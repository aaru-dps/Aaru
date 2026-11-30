using System;
using System.IO;

namespace Aaru.Archives;

public sealed partial class Stfs
{
#region Nested type: StfsStream

    private class StfsStream : Stream
    {
        readonly Stream _baseStream;
        readonly int    _blockSeparation;
        readonly int    _headerSize;
        readonly bool   _isConsole;
        readonly long   _length;
        readonly int    _startingBlock;
        long            _position;

        internal StfsStream(Stream baseStream, int length, int startingBlock, int headerSize, byte blockSeparation,
                            bool   isConsole)
        {
            _baseStream      = baseStream;
            _length          = length;
            _position        = 0;
            _startingBlock   = startingBlock;
            _headerSize      = headerSize;
            _blockSeparation = blockSeparation;
            _isConsole       = isConsole;
        }

        /// <inheritdoc />
        public override bool CanRead => true;
        /// <inheritdoc />
        public override bool CanSeek => true;
        /// <inheritdoc />
        public override bool CanWrite => false;
        /// <inheritdoc />
        public override long Length => _length;

        /// <inheritdoc />
        public override long Position
        {
            get => _position;
            set => Seek(value, SeekOrigin.Begin);
        }

        /// <inheritdoc />
        public override void Flush()
        {
            // No-op
        }

        /// <inheritdoc />
        public override int Read(byte[] buffer, int offset, int count)
        {
            var totalRead = 0;

            // Validate parameters
            ArgumentNullException.ThrowIfNull(buffer);

            if(offset < 0 || count < 0) throw new ArgumentOutOfRangeException("Offset and count must be non-negative");

            if(buffer.Length - offset < count)
                throw new ArgumentException("Buffer too small for the requested offset and count");

            // Read block by block, a block of data is never split in the package but consecutive blocks may be
            // separated by hash tables
            while(count > 0 && _position < _length)
            {
                // Physical block for the logical block of the current position
                int currentBlock = ComputeBlockNumber((int)(_position / 0x1000) + _startingBlock,
                                                      _headerSize,
                                                      _blockSeparation,
                                                      _isConsole);

                var blockOffset = (int)(_position % 0x1000);

                // Do not read past the block, the requested count or the end of the file
                var toRead = (int)Math.Min(Math.Min(count, 0x1000 - blockOffset), _length - _position);

                _baseStream.Position = BlockToPosition(currentBlock, _headerSize) + blockOffset;
                _baseStream.ReadExactly(buffer, offset, toRead);

                _position += toRead;
                offset    += toRead;
                count     -= toRead;
                totalRead += toRead;
            }

            return totalRead;
        }

        /// <inheritdoc />
        public override long Seek(long offset, SeekOrigin origin)
        {
            long newPos = origin switch
                          {
                              SeekOrigin.Begin   => offset,
                              SeekOrigin.Current => _position + offset,
                              SeekOrigin.End     => _length   + offset,
                              _                  => throw new ArgumentException("Invalid SeekOrigin", nameof(origin))
                          };

            if(newPos < 0 || newPos > _length) throw new IOException("Attempt to seek outside the strean");

            _position = newPos;

            return _position;
        }

        /// <inheritdoc />
        public override void SetLength(long value)
        {
            throw new NotSupportedException("Stream is read-only");
        }

        /// <inheritdoc />
        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException("Stream is read-only");
        }
    }

#endregion
}