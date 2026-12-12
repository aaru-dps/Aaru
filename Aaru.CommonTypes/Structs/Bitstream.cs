// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Bitstream.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Defines structures of floppy bitstreams.
//
// --[ License ] --------------------------------------------------------------
//
//     Permission is hereby granted, free of charge, to any person obtaining a
//     copy of this software and associated documentation files (the
//     "Software"), to deal in the Software without restriction, including
//     without limitation the rights to use, copy, modify, merge, publish,
//     distribute, sublicense, and/or sell copies of the Software, and to
//     permit persons to whom the Software is furnished to do so, subject to
//     the following conditions:
//
//     The above copyright notice and this permission notice shall be included
//     in all copies or substantial portions of the Software.
//
//     THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS
//     OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF
//     MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT.
//     IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY
//     CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT,
//     TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE
//     SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;
using Aaru.Localization;


using System.Runtime.InteropServices;
using Aaru.CommonTypes.Enums;

namespace Aaru.CommonTypes.Structs;

/// <summary>
///     Describes the bitstream of a track: the cells recorded on it, every clock and data cell of its encoding. Laid out
///     as libaaruformat's BitstreamInfo (40 bytes), so it is passed to it as is.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct BitstreamInfo
{
    /// <summary>Physical head</summary>
    public uint Head;
    /// <summary>Physical track</summary>
    public ushort Track;
    /// <summary>Quarter or half step, 0 normally</summary>
    public byte SubTrack;
    /// <summary>How the bitstream was built</summary>
    public BitstreamConstruction Construction;
    /// <summary>Encoding of the track</summary>
    public FloppyEncoding Encoding;
    /// <summary>Flags</summary>
    public BitstreamFlags Flags;
    /// <summary>Number of cells: one revolution, starting at the first index offset when there is one</summary>
    public uint BitLength;
    /// <summary>Nominal duration of a cell in picoseconds, 0 if unknown</summary>
    public ulong NominalCellTime;
    /// <summary>Cell where the write of the track starts and ends, valid with <see cref="BitstreamFlags.HasWriteSplice" /></summary>
    public uint WriteSplice;
    /// <summary>Number of index offsets; ignored when writing</summary>
    public ushort IndexCount;
    /// <summary>Cells identical in every revolution used to build the bitstream, per 10 000; 0xFFFF if unknown</summary>
    public ushort Agreement;
    /// <summary>Number of cell time runs; ignored when writing</summary>
    public uint CellRunCount;
    /// <summary>Number of sources; ignored when writing</summary>
    public uint SourceCount;
}

/// <summary>From <see cref="FirstCell" /> on, cells last <see cref="CellTime" /> picoseconds.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct BitstreamCellRun
{
    /// <summary>First cell of the run</summary>
    public uint FirstCell;
    /// <summary>Duration of each cell of the run, in picoseconds</summary>
    public ulong CellTime;
}

/// <summary>
///     The cells from <see cref="FirstCell" /> to <see cref="LastCell" /> came from that revolution of that flux capture
///     of the same track.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct BitstreamSource
{
    /// <summary>Flux capture of the same head, track and sub-track</summary>
    public uint CaptureIndex;
    /// <summary>Revolution of that capture, counted from 0</summary>
    public uint Revolution;
    /// <summary>First cell taken from it</summary>
    public uint FirstCell;
    /// <summary>Last cell taken from it</summary>
    public uint LastCell;
}