// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Constants.cs
// Author(s)      : Rebecca Wallander <sakcheen+github@gmail.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains constants for HxC Stream flux images.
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
// Copyright © 2011-2026 Rebecca Wallander
// ****************************************************************************/

using System.Diagnostics.CodeAnalysis;

namespace Aaru.Images;

[SuppressMessage("ReSharper", "UnusedType.Global")]
public sealed partial class HxCStream
{
    /// <summary>Sample period, in picoseconds, when the metadata gives no sample rate: Pauline's 25 MHz</summary>
    const ushort DEFAULT_RESOLUTION = 40000;

    /// <summary>Sample period, in picoseconds, of Pauline's high resolution mode, 50 MHz</summary>
    const ushort HIGH_RESOLUTION = 20000;

    readonly byte[] _hxcStreamSignature =
    [
        0x43, 0x48, 0x4b, 0x48 // CHKH
    ];

    const uint METADATA_ID  = 0x0;
    const uint IO_STREAM_ID = 0x1;
    const uint STREAM_ID    = 0x2;

    /// <summary>Size of a chunk header: signature, size, number</summary>
    const int CHUNK_HEADER_SIZE = 12;

    /// <summary>Size of a packet's common header: type and payload size</summary>
    const int PACKET_HEADER_SIZE = 8;

    /// <summary>Size of an I/O packet's header: type, payload size, packed and unpacked sizes</summary>
    const int IO_HEADER_SIZE = 16;

    /// <summary>Size of a flux packet's header: type, payload size, packed and unpacked sizes, transitions</summary>
    const int STREAM_HEADER_SIZE = 20;

    /// <summary>Sample clocks between two I/O samples: Pauline samples its 16 inputs every 16 flux samples</summary>
    const int TICKS_PER_IO_SAMPLE = 16;

    /// <summary>
    ///     I/O samples of a chunk as Pauline cuts its captures: a chunk is 781248 bytes of the capture memory, one
    ///     16-bit flux word and one 16-bit I/O word per sample, at either sample rate
    /// </summary>
    const int IO_SAMPLES_PER_CHUNK = 195312;

    /// <summary>I/O channel of the index signal</summary>
    const ushort INDEX_SIGNAL = 0x0001;

    /// <summary>I/O channel of the write protect signal</summary>
    const ushort WRITE_PROTECT_SIGNAL = 0x0020;

    /// <summary>The largest interval a flux value holds, 28 bits; Pauline writes longer ones as this</summary>
    const uint MAX_FLUX_VALUE = 0x0FFFFFFF;

    /// <summary>The highest track number a file name holds</summary>
    const ushort MAX_FILE_TRACK = 999;

    /// <summary>How long the index signal is written active, in picoseconds: about as long as drives hold it</summary>
    const ulong INDEX_PULSE_LENGTH = 2_000_000_000;

    /// <summary>A file of a set: the set's prefix, the track, the side, the capture if not the first one</summary>
    const string TRACK_FILE_PATTERN =
        @"(?<track>\d{2,3})\.(?<head>[01])(\.(?<capture>[1-9]\d{0,5}))?\.hxcstream$";
}