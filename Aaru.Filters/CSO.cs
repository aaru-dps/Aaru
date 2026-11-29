using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Helpers;
using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using Marshal = Aaru.Helpers.Marshal;

namespace Aaru.Filters;

/// <summary>
/// Decodes CSO files (BOOSTER's Compressed ISO9660)
/// </summary>
public sealed class CSO : IFilter
{
    private static ReadOnlySpan<byte> CsoMagic => "CISO"u8; // 43 49 53 4F

    Stream _dataStream;

    CsoStream _forkStream;

    /// <inheritdoc />
    public string Name => Localization.CSO_Name;

    /// <inheritdoc />
    public Guid Id => new("B4E9E655-8B6D-4957-A0B0-95DE9A637548");

    /// <inheritdoc />
    public string Author => Authors.RicardoEscobar;

    /// <inheritdoc />
    public string BasePath { get; private set; }

    /// <inheritdoc />
    public DateTime CreationTime { get; private set; }

    /// <inheritdoc />
    public long DataForkLength => _forkStream.Length;

    /// <inheritdoc />
    public string Filename => System.IO.Path.GetFileNameWithoutExtension(BasePath) + ".iso";

    /// <inheritdoc />
    public DateTime LastWriteTime { get; private set; }

    /// <inheritdoc />
    public long Length => _dataStream.Length;

    /// <inheritdoc />
    public string Path => BasePath;

    /// <inheritdoc />
    public string ParentFolder => System.IO.Path.GetDirectoryName(BasePath);

    /// <inheritdoc />
    public long ResourceForkLength => 0;

    /// <inheritdoc />
    public bool HasResourceFork => false;

    /// <inheritdoc />
    public void Close()
    {
        _dataStream?.Close();
        _dataStream = null;
        _forkStream?.Close();
        _forkStream = null;
        BasePath = null;
    }

    /// <inheritdoc />
    public Stream GetDataForkStream()
    {
        return _forkStream;
    }

    /// <inheritdoc />
    public Stream GetResourceForkStream()
    {
        return null;
    }

    /// <inheritdoc />
    public bool Identify(byte[] buffer)
    {
        return buffer.StartsWith(CsoMagic);
    }

    /// <inheritdoc />
    public bool Identify(Stream stream)
    {
        byte[] buffer = new byte[4];

        if(stream.Length < 24) return false;

        stream.Seek(0, SeekOrigin.Begin);
        stream.EnsureRead(buffer, 0, 4);
        stream.Seek(0, SeekOrigin.Begin);

        return buffer.StartsWith(CsoMagic);
    }

    /// <inheritdoc />
    public bool Identify(string path)
    {
        if(!File.Exists(path)) return false;

        FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read);
        byte[] buffer = new byte[4];

        if(stream.Length < 24) return false;

        stream.Seek(0, SeekOrigin.Begin);
        stream.EnsureRead(buffer, 0, 4);
        stream.Seek(0, SeekOrigin.Begin);

        return buffer.StartsWith(CsoMagic);
    }

    /// <inheritdoc />
    public ErrorNumber Open(Stream stream)
    {
        _forkStream = new CsoStream(stream);
        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber Open(string path)
    {
        _dataStream = new FileStream(path, FileMode.Open, FileAccess.Read);
        BasePath = System.IO.Path.GetFullPath(path);

        FileInfo fi = new FileInfo(path);
        CreationTime = fi.CreationTimeUtc;
        LastWriteTime = fi.LastWriteTimeUtc;

        return Open(_dataStream);
    }

    #region Nested type: CsoStream

    private class CsoStream : Stream
    {
        private readonly Stream _baseStream;
        private const uint MAGIC = 0x4F534943; // "CISO" little-endian
        private const int HEADER_LENGTH = 24;
        private const uint PLAIN_FLAG = 0x8000_0000;
        private const int MAX_BLOCK_SIZE = 1 << 24;
        private readonly bool _leaveOpen;
        private readonly uint[] _index;
        private readonly CsoHeader _header;
        private readonly long _length;
        private readonly byte[] _scratch;
        private readonly int[] _cachedBlock;
        private readonly long[] _cacheStamp;
        private readonly byte[][] _cacheData;
        private long _tick;
        private long _position;
        private bool _disposed;

        public CsoStream(Stream baseStream, int cacheBlockSize = 16, bool leaveOpen = false)
        {
            ArgumentNullException.ThrowIfNull(baseStream);

            if(!baseStream.CanSeek || !baseStream.CanRead)
                throw new ArgumentException("Must be a readable, seekable stream");

            if(cacheBlockSize < 1)
                throw new ArgumentOutOfRangeException(nameof(cacheBlockSize), "At least one cache block is required.");

            Span<byte> header = stackalloc byte[HEADER_LENGTH];
            baseStream.Position = 0;
            FillSpan(baseStream, header);
            _header = Marshal.SpanToStructureLittleEndian<CsoHeader>(header);
            if(_header.Magic != MAGIC)
                throw new InvalidDataException("Not a CSO file (bad magic).");

            if(_header.Version > 1) throw new NotSupportedException($"CSO version {_header.Version} is not supported.");
            if(_header.HeaderSize < HEADER_LENGTH) throw new InvalidDataException("Invalid CSO header size.");
            if(_header.BlockSize == 0 || _header.BlockSize > MAX_BLOCK_SIZE)
                throw new InvalidDataException("Invalid CSO block size.");

            if(_header.Align > 31) throw new InvalidDataException("Invalid CSO index shift.");
            if(_header.TotalBytes > long.MaxValue) throw new InvalidDataException("Invalid CSO total size.");

            // --- index ---
            long numBlocks = (long)((_header.TotalBytes + _header.BlockSize - 1) / _header.BlockSize);
            if(numBlocks >= baseStream.Length / 4 || numBlocks > int.MaxValue - 1)
                throw new InvalidDataException("CSO block index is truncated or too large.");

            int indexBytes = checked((int)(numBlocks + 1) * 4);
            if(_header.HeaderSize + indexBytes > baseStream.Length)
                throw new InvalidDataException("CSO block index is truncated.");

            byte[] raw = new byte[indexBytes];
            baseStream.Position = _header.HeaderSize;
            FillSpan(baseStream, raw);

            uint[] index = new uint[numBlocks + 1];
            for(int i = 0; i < index.Length; i++)
                index[i] = BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(i * 4));

            _baseStream = baseStream;
            _leaveOpen = leaveOpen;
            _index = index;
            _length = (long)_header.TotalBytes;

            _scratch = new byte[_header.BlockSize * 2];
            _cachedBlock = new int[cacheBlockSize];
            _cacheStamp = new long[cacheBlockSize];
            _cacheData = new byte[cacheBlockSize][];
            Array.Fill(_cachedBlock, -1);
        }

        public override bool CanRead => !_disposed;

        public override bool CanSeek => !_disposed;

        public override bool CanWrite => false;

        public override long Length { get { ObjectDisposedException.ThrowIf(_disposed, this); return _length; } }

        public override long Position
        {
            get { ObjectDisposedException.ThrowIf(_disposed, this); return _position; }
            set
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                if(value < 0) throw new ArgumentOutOfRangeException(nameof(value));
                _position = value;
            }
        }

        public override void Flush()
        {
            throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if(buffer is null) throw new ArgumentNullException(nameof(buffer));
            return Read(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            int total = 0;
            while(!buffer.IsEmpty && _position < _length)
            {
                int block = (int)(_position / _header.BlockSize);
                int offset = (int)(_position - block * _header.BlockSize);

                byte[] data = GetBlock(block);
                int n = Math.Min(buffer.Length, BlockLength(block) - offset);

                data.AsSpan(offset, n).CopyTo(buffer);
                buffer = buffer.Slice(n);
                _position += n;
                total += n;
            }
            return total;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            long target = origin switch
            {
                SeekOrigin.Begin => offset,
                SeekOrigin.Current => _position + offset,
                SeekOrigin.End => _length + offset,
                _ => throw new ArgumentOutOfRangeException(nameof(origin))
            };

            if(target < 0) throw new IOException("Attempted to seek before the beginning of the stream.");
            _position = target;
            return target;
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        private static void FillSpan(Stream stream, Span<byte> buffer)
        {
            while(!buffer.IsEmpty)
            {
                int n = stream.Read(buffer);
                if(n <= 0)
                    throw new InvalidDataException("Unexpected end of CSO data.");
                buffer = buffer.Slice(n);
            }
        }

        private void DecodeBlock(int block, byte[] destination)
        {
            uint entry = _index[block];
            long start = (long)(entry & ~PLAIN_FLAG) << _header.Align;
            long end = (long)(_index[block + 1] & ~PLAIN_FLAG) << _header.Align;
            long storedLength = end - start;
            int expected = BlockLength(block);

            if(storedLength <= 0 || storedLength > _scratch.Length)
                throw new InvalidDataException($"CSO block {block} has an invalid stored size.");

            _baseStream.Position = start;
            Span<byte> stored = _scratch.AsSpan(0, (int)storedLength);
            FillSpan(_baseStream, stored);

            if((entry & PLAIN_FLAG) != 0)
            {
                if(storedLength < expected)
                    throw new InvalidDataException($"CSO block {block} is shorter than expected.");

                stored.Slice(0, expected).CopyTo(destination);
                return;
            }

            using MemoryStream input = new MemoryStream(_scratch, 0, (int)storedLength, writable: false);
            using DeflateStream deflate = new DeflateStream(input, CompressionMode.Decompress);
            FillSpan(deflate, destination.AsSpan(0, expected));
        }

        private byte[] GetBlock(int block)
        {
            // Hit?
            for(int i = 0; i < _cachedBlock.Length; i++)
            {
                if(_cachedBlock[i] == block)
                {
                    _cacheStamp[i] = ++_tick;
                    return _cacheData[i];
                }
            }

            // Miss: pick the least recently used slot (empty slots have stamp 0, so they go first).
            int victim = 0;
            for(int i = 1; i < _cacheStamp.Length; i++)
            {
                if(_cacheStamp[i] < _cacheStamp[victim])
                    victim = i;
            }

            _cachedBlock[victim] = -1;
            byte[] buffer = _cacheData[victim] ??= new byte[_header.BlockSize];

            DecodeBlock(block, buffer);

            _cachedBlock[victim] = block;
            _cacheStamp[victim] = ++_tick;
            return buffer;
        }

        private int BlockLength(int block) => (int)Math.Min(_header.BlockSize, _length - block * _header.BlockSize);

        protected override void Dispose(bool disposing)
        {
            if(!_disposed)
            {
                _disposed = true;
                if(disposing && !_leaveOpen)
                    _baseStream.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    #endregion
    #region Nested type: CsoHeader
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct CsoHeader
    {
        public uint Magic;
        public uint HeaderSize;
        public ulong TotalBytes;
        public uint BlockSize;
        public byte Version;
        public byte Align;
        public ushort Reserved;
    }
    #endregion
}