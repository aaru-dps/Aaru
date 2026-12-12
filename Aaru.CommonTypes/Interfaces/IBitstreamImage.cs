// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : IBitstreamImage.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Defines the interface to be implemented by images that store bitstreams.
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


using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;

namespace Aaru.CommonTypes.Interfaces;

/// <inheritdoc />
/// <summary>
///     Abstract class to implement bitstream reading plugins. A bitstream is the sequence of cells recorded on a track:
///     every clock and data cell of its encoding, not the decoded bytes. An image has at most one per head, track and
///     sub-track.
/// </summary>
/// <remarks>
///     Cells are packed most significant bit first: cell 0 is bit 7 of the first byte. Methods for streams a format does
///     not store return <see cref="ErrorNumber.NoData" />. A track with no bitstream returns
///     <see cref="ErrorNumber.SectorNotFound" />, as flux captures do.
/// </remarks>
[SuppressMessage("ReSharper", "UnusedMethodReturnValue.Global")]
[SuppressMessage("ReSharper", "UnusedMemberInSuper.Global")]
public interface IBitstreamImage : IBaseImage
{
    /// <summary>Lists the bitstreams of the image.</summary>
    /// <param name="bitstreams">The bitstreams, or null if an error occurred</param>
    /// <returns>Error number</returns>
    ErrorNumber GetAllBitstreams(out List<BitstreamInfo> bitstreams);

    /// <summary>Reads the bitstream of a track.</summary>
    /// <returns>Error number</returns>
    /// <param name="head">Physical head (0-based)</param>
    /// <param name="track">Physical track (position of the heads over the floppy media, 0-based)</param>
    /// <param name="subTrack">Physical sub-step of track (e.g. half-track)</param>
    /// <param name="info">Description of the bitstream</param>
    /// <param name="bits">The cells, ceil(BitLength / 8) bytes</param>
    /// <param name="indexOffsets">The cells at which index pulses fall, the track index first; empty for no index</param>
    ErrorNumber ReadBitstream(uint head, ushort track, byte subTrack, out BitstreamInfo info, out byte[] bits,
                              out uint[] indexOffsets);

    /// <summary>Reads the weak mask of a track's bitstream: 1 for each cell unstable from one revolution to the next.</summary>
    /// <returns>Error number, <see cref="ErrorNumber.NoData" /> if the bitstream has no weak mask</returns>
    /// <param name="head">Physical head (0-based)</param>
    /// <param name="track">Physical track (position of the heads over the floppy media, 0-based)</param>
    /// <param name="subTrack">Physical sub-step of track (e.g. half-track)</param>
    /// <param name="mask">The mask, one bit per cell, in the order of the cells</param>
    ErrorNumber ReadBitstreamWeakMask(uint head, ushort track, byte subTrack, out byte[] mask);

    /// <summary>Reads the cell time runs of a track's bitstream, for tracks whose cell time changes along the track.</summary>
    /// <returns>Error number, <see cref="ErrorNumber.NoData" /> if the bitstream has none</returns>
    /// <param name="head">Physical head (0-based)</param>
    /// <param name="track">Physical track (position of the heads over the floppy media, 0-based)</param>
    /// <param name="subTrack">Physical sub-step of track (e.g. half-track)</param>
    /// <param name="runs">The runs, by increasing first cell</param>
    ErrorNumber ReadBitstreamCellTimes(uint head, ushort track, byte subTrack, out BitstreamCellRun[] runs);

    /// <summary>Reads which revolution of which flux capture gave each part of a track's bitstream.</summary>
    /// <returns>Error number, <see cref="ErrorNumber.NoData" /> if the bitstream has none</returns>
    /// <param name="head">Physical head (0-based)</param>
    /// <param name="track">Physical track (position of the heads over the floppy media, 0-based)</param>
    /// <param name="subTrack">Physical sub-step of track (e.g. half-track)</param>
    /// <param name="sources">The sources</param>
    ErrorNumber ReadBitstreamSources(uint head, ushort track, byte subTrack, out BitstreamSource[] sources);

    /// <summary>Reads how a track's bitstream was made, as a JSON object (decoder, version, parameters…).</summary>
    /// <returns>Error number, <see cref="ErrorNumber.NoData" /> if it was not recorded</returns>
    /// <param name="head">Physical head (0-based)</param>
    /// <param name="track">Physical track (position of the heads over the floppy media, 0-based)</param>
    /// <param name="subTrack">Physical sub-step of track (e.g. half-track)</param>
    /// <param name="provenance">The JSON text</param>
    ErrorNumber ReadBitstreamProvenance(uint head, ushort track, byte subTrack, out string provenance);
}