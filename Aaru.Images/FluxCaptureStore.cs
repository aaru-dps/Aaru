// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FluxCaptureStore.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Holds the flux captures of an image read in memory or on demand.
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
using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Flux;

namespace Aaru.Images;

/// <summary>Ticks of a capture: between consecutive transitions and between consecutive index pulses</summary>
/// <param name="Data">Ticks between transitions, the first from the capture start</param>
/// <param name="Index">Ticks between index pulses, the first from the capture start</param>
readonly record struct CaptureTicks(uint[] Data, uint[] Index);

/// <summary>
///     The flux captures of an image whose format has no sub-tracks, each read when asked for: answers the
///     <see cref="Aaru.CommonTypes.Interfaces.IFluxImage" /> queries for the plugins of such formats
/// </summary>
sealed class FluxCaptureStore
{
    readonly SortedDictionary<(ushort track, uint head), List<Entry>> _captures = new();

    /// <summary>Number of captures held</summary>
    public int Count => _captures.Values.Sum(static c => c.Count);

    /// <summary>Highest track with a capture, -1 if none</summary>
    public int MaxTrack => _captures.Count == 0 ? -1 : _captures.Keys.Max(static k => k.track);

    /// <summary>Highest head with a capture, -1 if none</summary>
    public int MaxHead => _captures.Count == 0 ? -1 : (int)_captures.Keys.Max(static k => k.head);

    /// <summary>Adds a capture after the others of its track and head</summary>
    /// <param name="head">Physical head</param>
    /// <param name="track">Physical track</param>
    /// <param name="resolution">Duration of a tick of both streams, in picoseconds</param>
    /// <param name="read">Reads the capture when it is asked for</param>
    public void Add(uint head, ushort track, ulong resolution, Func<CaptureTicks> read)
    {
        if(!_captures.TryGetValue((track, head), out List<Entry> list))
        {
            list                      = [];
            _captures[(track, head)] = list;
        }

        list.Add(new Entry(resolution, read));
    }

    Entry? Find(uint head, ushort track, byte subTrack, uint captureIndex)
    {
        if(subTrack != 0 || !_captures.TryGetValue((track, head), out List<Entry> list)) return null;

        return captureIndex < list.Count ? list[(int)captureIndex] : null;
    }

    /// <summary>See <see cref="Aaru.CommonTypes.Interfaces.IFluxImage.CapturesLength" /></summary>
    public ErrorNumber CapturesLength(uint head, ushort track, byte subTrack, out uint length)
    {
        length = 0;

        if(subTrack != 0) return ErrorNumber.OutOfRange;

        if(_captures.TryGetValue((track, head), out List<Entry> list)) length = (uint)list.Count;

        return ErrorNumber.NoError;
    }

    /// <summary>See <see cref="Aaru.CommonTypes.Interfaces.IFluxImage.ReadFluxResolution" /></summary>
    public ErrorNumber ReadFluxResolution(uint      head, ushort track, byte subTrack, uint captureIndex,
                                          out ulong indexResolution, out ulong dataResolution)
    {
        Entry? entry = Find(head, track, subTrack, captureIndex);

        indexResolution = dataResolution = entry?.Resolution ?? 0;

        return entry is null ? ErrorNumber.OutOfRange : ErrorNumber.NoError;
    }

    /// <summary>See <see cref="Aaru.CommonTypes.Interfaces.IFluxImage.ReadFluxCapture" /></summary>
    public ErrorNumber ReadFluxCapture(uint       head, ushort track, byte subTrack, uint captureIndex,
                                       out ulong  indexResolution, out ulong dataResolution, out byte[] indexBuffer,
                                       out byte[] dataBuffer)
    {
        indexBuffer = dataBuffer = null;
        Entry? entry = Find(head, track, subTrack, captureIndex);

        indexResolution = dataResolution = entry?.Resolution ?? 0;

        if(entry is null) return ErrorNumber.OutOfRange;

        CaptureTicks ticks = entry.Value.Read();

        if(ticks.Data is null) return ErrorNumber.InvalidArgument;

        dataBuffer  = FluxCodec.Encode(ticks.Data);
        indexBuffer = FluxCodec.Encode(ticks.Index ?? []);

        return ErrorNumber.NoError;
    }

    /// <summary>See <see cref="Aaru.CommonTypes.Interfaces.IFluxImage.ReadFluxIndexCapture" /></summary>
    public ErrorNumber ReadFluxIndexCapture(uint head, ushort track, byte subTrack, uint captureIndex,
                                            out byte[] buffer)
    {
        ErrorNumber errno = ReadFluxCapture(head, track, subTrack, captureIndex, out _, out _, out buffer, out _);

        return errno;
    }

    /// <summary>See <see cref="Aaru.CommonTypes.Interfaces.IFluxImage.ReadFluxDataCapture" /></summary>
    public ErrorNumber ReadFluxDataCapture(uint head, ushort track, byte subTrack, uint captureIndex,
                                           out byte[] buffer)
    {
        ErrorNumber errno = ReadFluxCapture(head, track, subTrack, captureIndex, out _, out _, out _, out buffer);

        return errno;
    }

    /// <summary>See <see cref="Aaru.CommonTypes.Interfaces.IFluxImage.SubTrackLength" /></summary>
    public ErrorNumber SubTrackLength(uint head, ushort track, out byte length)
    {
        length = 0;

        if(!_captures.ContainsKey((track, head))) return ErrorNumber.OutOfRange;

        length = 1;

        return ErrorNumber.NoError;
    }

    /// <summary>See <see cref="Aaru.CommonTypes.Interfaces.IFluxImage.GetAllFluxCaptures" /></summary>
    public ErrorNumber GetAllFluxCaptures(out List<FluxCapture> captures)
    {
        captures = [];

        foreach(KeyValuePair<(ushort track, uint head), List<Entry>> location in _captures)
        {
            for(int i = 0; i < location.Value.Count; i++)
            {
                captures.Add(new FluxCapture
                {
                    Head            = location.Key.head,
                    Track           = location.Key.track,
                    SubTrack        = 0,
                    CaptureIndex    = (uint)i,
                    IndexResolution = location.Value[i].Resolution,
                    DataResolution  = location.Value[i].Resolution
                });
            }
        }

        return ErrorNumber.NoError;
    }

    readonly record struct Entry(ulong Resolution, Func<CaptureTicks> Read);
}