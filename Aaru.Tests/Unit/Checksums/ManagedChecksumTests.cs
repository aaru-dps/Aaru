// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : ManagedChecksumTests.cs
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
using System.Linq;
using Aaru.Checksums;
using Aaru.CommonTypes.Interfaces;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Checksums;

/// <summary>
///     Corpus-free tests of the checksum implementations that do not use the native library, including their SIMD
///     paths. Every result is compared with a reference that processes one bit or one byte at a time, for lengths
///     and split points that cross every block size the implementations use.
/// </summary>
[TestFixture]
[Category("Unit")]
[NonParallelizable]
public class ManagedChecksumTests
{
    const string CRC16_IBM   = "CRC-16 IBM";
    const string CRC16_CCITT = "CRC-16 CCITT";
    const string CRC32       = "CRC-32";
    const string CRC64       = "CRC-64";
    const string ADLER32     = "Adler-32";
    const string FLETCHER16  = "Fletcher-16";
    const string FLETCHER32  = "Fletcher-32";

    static readonly string[] _algorithms = [CRC16_IBM, CRC16_CCITT, CRC32, CRC64, ADLER32, FLETCHER16, FLETCHER32];

    static readonly int[] _lengths =
        Enumerable.Range(0, 301).Concat([2352, 5551, 5552, 5553, 65536, 1048576 + 13]).ToArray();

    bool _previousForceManaged;

    [SetUp]
    public void SetUp()
    {
        _previousForceManaged = Native.ForceManaged;
        Native.ForceManaged   = true;
    }

    [TearDown]
    public void TearDown() => Native.ForceManaged = _previousForceManaged;

    static byte[] RandomBuffer(int length)
    {
        var  buffer = new byte[length];
        uint state  = 0x12345678;

        for(var i = 0; i < length; i++)
        {
            state     = state * 1664525 + 1013904223;
            buffer[i] = (byte)(state >> 24);
        }

        return buffer;
    }

    static byte[] FilledBuffer(int length)
    {
        var buffer = new byte[length];

        Array.Fill(buffer, (byte)0xFF);

        return buffer;
    }

    static IEnumerable<byte[]> Buffers(int length)
    {
        yield return RandomBuffer(length);
        yield return FilledBuffer(length);
    }

    static IChecksum Create(string algorithm) => algorithm switch
                                                 {
                                                     CRC16_IBM   => new CRC16IbmContext(),
                                                     CRC16_CCITT => new CRC16CcittContext(),
                                                     CRC32       => new Crc32Context(),
                                                     CRC64       => new Crc64Context(),
                                                     ADLER32     => new Adler32Context(),
                                                     FLETCHER16  => new Fletcher16Context(),
                                                     FLETCHER32  => new Fletcher32Context(),
                                                     _           => throw new ArgumentException(algorithm)
                                                 };

    static string Reference(string algorithm, byte[] data) => algorithm switch
                                                              {
                                                                  CRC16_IBM   => ReferenceCrc16Ibm(data),
                                                                  CRC16_CCITT => ReferenceCrc16Ccitt(data),
                                                                  CRC32       => ReferenceCrc32(data),
                                                                  CRC64       => ReferenceCrc64(data),
                                                                  ADLER32     => ReferenceAdler32(data),
                                                                  FLETCHER16  => ReferenceFletcher(data, 0xFF,   2),
                                                                  FLETCHER32  => ReferenceFletcher(data, 0xFFFF, 4),
                                                                  _           => throw new ArgumentException(algorithm)
                                                              };

    static string ReferenceCrc16Ibm(byte[] data)
    {
        ushort crc = 0;

        foreach(byte b in data)
        {
            crc ^= b;

            for(var i = 0; i < 8; i++) crc = (ushort)((crc & 1) != 0 ? crc >> 1 ^ 0xA001 : crc >> 1);
        }

        return crc.ToString("x4");
    }

    static string ReferenceCrc16Ccitt(byte[] data)
    {
        ushort crc = 0;

        foreach(byte b in data)
        {
            crc ^= (ushort)(b << 8);

            for(var i = 0; i < 8; i++) crc = (ushort)((crc & 0x8000) != 0 ? crc << 1 ^ 0x1021 : crc << 1);
        }

        return ((ushort)~crc).ToString("x4");
    }

    static string ReferenceCrc32(byte[] data)
    {
        var crc = 0xFFFFFFFF;

        foreach(byte b in data)
        {
            crc ^= b;

            for(var i = 0; i < 8; i++) crc = (crc & 1) != 0 ? crc >> 1 ^ 0xEDB88320 : crc >> 1;
        }

        return (~crc).ToString("x8");
    }

    static string ReferenceCrc64(byte[] data)
    {
        var crc = 0xFFFFFFFFFFFFFFFF;

        foreach(byte b in data)
        {
            crc ^= b;

            for(var i = 0; i < 8; i++) crc = (crc & 1) != 0 ? crc >> 1 ^ 0xC96C5795D7870F42 : crc >> 1;
        }

        return (~crc).ToString("x16");
    }

    static string ReferenceAdler32(byte[] data)
    {
        uint sum1 = 1;
        uint sum2 = 0;

        foreach(byte b in data)
        {
            sum1 = (sum1 + b)    % 65521;
            sum2 = (sum2 + sum1) % 65521;
        }

        return (sum2 << 16 | sum1).ToString("x8");
    }

    // The sums start at the modulus, which only stays visible when there is no data to reduce them
    static string ReferenceFletcher(byte[] data, uint module, int sumDigits)
    {
        uint sum1 = module;
        uint sum2 = module;

        foreach(byte b in data)
        {
            sum1 = (sum1 + b)    % module;
            sum2 = (sum2 + sum1) % module;
        }

        return sum2.ToString("x" + sumDigits) + sum1.ToString("x" + sumDigits);
    }

    static string Hash(string algorithm, byte[] data, params int[] splits)
    {
        IChecksum ctx      = Create(algorithm);
        var       position = 0;

        foreach(int end in splits.Append(data.Length))
        {
            byte[] chunk = data[position..end];

            ctx.Update(chunk, (uint)chunk.Length);
            position = end;
        }

        return ctx.End();
    }

    [Test]
    public void MatchesReferenceForEveryLength([ValueSource(nameof(_algorithms))] string algorithm)
    {
        foreach(int length in _lengths)
        {
            foreach(byte[] data in Buffers(length))
                Hash(algorithm, data).Should().Be(Reference(algorithm, data), "length is {0}", length);
        }
    }

    [Test]
    public void LengthSmallerThanBufferOnlyHashesThatLength([ValueSource(nameof(_algorithms))] string algorithm)
    {
        byte[] data = RandomBuffer(300);

        for(var length = 0; length <= 300; length++)
        {
            IChecksum ctx = Create(algorithm);

            ctx.Update(data, (uint)length);

            ctx.End().Should().Be(Reference(algorithm, data[..length]), "length is {0}", length);
        }
    }

    [Test]
    public void SplitUpdatesMatchSinglePass([ValueSource(nameof(_algorithms))] string algorithm)
    {
        foreach(byte[] data in Buffers(300))
        {
            string expected = Reference(algorithm, data);

            for(var split = 0; split <= 300; split++)
                Hash(algorithm, data, split).Should().Be(expected, "split is at {0}", split);
        }
    }

    [Test]
    public void ByteAtATimeMatchesSinglePass([ValueSource(nameof(_algorithms))] string algorithm)
    {
        foreach(byte[] data in Buffers(300))
            Hash(algorithm, data, Enumerable.Range(1, 299).ToArray()).Should().Be(Reference(algorithm, data));
    }

    [Test]
    public void EmptyUpdatesChangeNothing([ValueSource(nameof(_algorithms))] string algorithm)
    {
        foreach(byte[] data in Buffers(100))
        {
            Hash(algorithm, [],   0, 0).Should().Be(Reference(algorithm,              []));
            Hash(algorithm, data, 0, 0, 50, 50, 100).Should().Be(Reference(algorithm, data));
        }
    }

    [Test]
    public void NativeMatchesReference([ValueSource(nameof(_algorithms))] string algorithm)
    {
        Native.ForceManaged = false;

        if(!Native.IsSupported) Assert.Ignore("Native checksums library is not available");

        foreach(int length in _lengths)
        {
            foreach(byte[] data in Buffers(length))
                Hash(algorithm, data).Should().Be(Reference(algorithm, data), "length is {0}", length);
        }

        foreach(byte[] data in Buffers(300))
        {
            string expected = Reference(algorithm, data);

            for(var split = 0; split <= 300; split++)
                Hash(algorithm, data, split).Should().Be(expected, "split is at {0}", split);
        }
    }

    [Test]
    public void Crc16ContextsIdentifyThemselvesThroughTheInterface()
    {
        var       ibm           = new CRC16IbmContext();
        var       ccitt         = new CRC16CcittContext();
        IChecksum ibmChecksum   = ibm;
        IChecksum ccittChecksum = ccitt;
        IChecksum adlerChecksum = new Adler32Context();

        ibmChecksum.Id.Should().Be(ibm.Id);
        ibmChecksum.Name.Should().Be(ibm.Name);
        ccittChecksum.Id.Should().Be(ccitt.Id);
        ccittChecksum.Name.Should().Be(ccitt.Name);

        ibmChecksum.Id.Should().NotBe(adlerChecksum.Id);
        ccittChecksum.Id.Should().NotBe(adlerChecksum.Id);
        ibmChecksum.Id.Should().NotBe(ccittChecksum.Id);
    }
}