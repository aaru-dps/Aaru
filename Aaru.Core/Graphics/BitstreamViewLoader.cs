// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : BitstreamViewLoader.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Gets the cells of a track from an image, for the bitstream visualiser.
//
// --[ License ] --------------------------------------------------------------
//
//     This program is free software: you can redistribute it and/or modify
//     it under the terms of the GNU General public License as
//     published by the Free Software Foundation, either version 3 of the
//     License, or (at your option) any later version.
//
//     This program is distributed in the hope that it will be useful,
//     but WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//     GNU General public License for more details.
//
//     You should have received a copy of the GNU General public License
//     along with this program.  If not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;
using System.Collections.Generic;
using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Flux;
using Aaru.Flux.Decoders;
using Aaru.Flux.Recovery;

namespace Aaru.Core.Graphics;

/// <summary>What became of loading the cells of a track</summary>
public enum BitstreamViewStatus : byte
{
    /// <summary>The view is loaded</summary>
    Loaded,
    /// <summary>The image holds neither a bitstream nor flux for the track</summary>
    NothingForTrack,
    /// <summary>The image holds flux for the track, but no recorded data was found on it</summary>
    NothingRecorded,
    /// <summary>The image could not be read</summary>
    ReadError
}

/// <summary>The outcome of loading the cells of a track</summary>
/// <param name="Status">What became of it</param>
/// <param name="View">The view, when <paramref name="Status" /> is <see cref="BitstreamViewStatus.Loaded" /></param>
/// <param name="Error">The error the image gave, for <see cref="BitstreamViewStatus.ReadError" /></param>
public sealed record BitstreamViewResult(BitstreamViewStatus Status, BitstreamView View,
                                         ErrorNumber         Error = ErrorNumber.NoError);

/// <summary>
///     Gets the cells of a track for the bitstream visualiser: from the bitstream the image stores for it, or, if it
///     has none and holds flux, by decoding the track's flux in memory as the image decode does.
/// </summary>
public static class BitstreamViewLoader
{
    /// <summary>Whether the image stores a bitstream for a track</summary>
    public static bool HasBitstream(IBaseImage image, uint head, ushort track, byte subTrack) =>
        image is IBitstreamImage bitstreams &&
        bitstreams.GetAllBitstreams(out List<BitstreamInfo> list) == ErrorNumber.NoError &&
        list != null && list.Any(b => b.Head == head && b.Track == track && b.SubTrack == subTrack);

    /// <summary>Whether the image holds flux for a track</summary>
    public static bool HasFlux(IBaseImage image, uint head, ushort track, byte subTrack) =>
        image is IFluxImage flux && flux.GetAllFluxCaptures(out List<FluxCapture> list) == ErrorNumber.NoError &&
        list != null && list.Any(c => c.Head == head && c.Track == track && c.SubTrack == subTrack);

    /// <summary>The decoders that read the tracks of the image decode, in the order it tries them</summary>
    public static IRecoverableDecoder[] Decoders() => [new IbmMfmDecoder(), new IbmFmDecoder(), new AmigaDecoder()];

    /// <summary>Loads the cells of a track</summary>
    /// <param name="image">Image</param>
    /// <param name="head">Physical head</param>
    /// <param name="track">Physical track</param>
    /// <param name="subTrack">Quarter or half step, 0 normally</param>
    /// <returns>The view, or why there is none</returns>
    public static BitstreamViewResult Load(IBaseImage image, uint head, ushort track, byte subTrack)
    {
        if(HasBitstream(image, head, track, subTrack))
            return FromBitstream((IBitstreamImage)image, head, track, subTrack);

        if(HasFlux(image, head, track, subTrack)) return FromFlux((IFluxImage)image, head, track, subTrack);

        return new BitstreamViewResult(BitstreamViewStatus.NothingForTrack, null);
    }

    /// <summary>Loads the bitstream an image stores for a track</summary>
    public static BitstreamViewResult FromBitstream(IBitstreamImage image, uint head, ushort track, byte subTrack)
    {
        ErrorNumber errno = image.ReadBitstream(head, track, subTrack, out BitstreamInfo info, out byte[] bits, out _);

        if(errno != ErrorNumber.NoError) return new BitstreamViewResult(BitstreamViewStatus.ReadError, null, errno);

        if(image.ReadBitstreamWeakMask(head, track, subTrack, out byte[] weak) != ErrorNumber.NoError) weak = null;

        if(image.ReadBitstreamSources(head, track, subTrack, out BitstreamSource[] sources) != ErrorNumber.NoError)
            sources = [];

        return new BitstreamViewResult(BitstreamViewStatus.Loaded,
                                       BitstreamView.Create(info, bits, weak, null, 0, BitstreamOrigin.Stored,
                                                            sources, Decoder(info, bits)));
    }

    /// <summary>Picks the decoder for the cells of a track: the encoding's, or the one that reads most fields</summary>
    public static IRecoverableDecoder Decoder(BitstreamInfo info, byte[] bits)
    {
        IRecoverableDecoder[] all = Decoders();

        IRecoverableDecoder named = all.FirstOrDefault(d => d.Encodings.Contains(info.Encoding));

        if(named != null) return named;

        IRecoverableDecoder best  = null;
        int                 found = 0;

        foreach(IRecoverableDecoder decoder in all)
        {
            int count = info.BitLength == 0 ? 0 : decoder.Fields(bits, info.BitLength).Length;

            if(count <= found) continue;

            best  = decoder;
            found = count;
        }

        return best;
    }

    /// <summary>
    ///     Decodes the flux of a track in memory with the recovery engine, as the image decode does, and compares the
    ///     cells each revolution decides with those of the bitstream
    /// </summary>
    public static BitstreamViewResult FromFlux(IFluxImage image, uint head, ushort track, byte subTrack)
    {
        if(image.GetAllFluxCaptures(out List<FluxCapture> captures) != ErrorNumber.NoError || captures is null)
            return new BitstreamViewResult(BitstreamViewStatus.ReadError, null, ErrorNumber.InvalidArgument);

        List<Revolution>                      revolutions = [];
        List<(uint capture, uint revolution)> origins     = [];
        ErrorNumber                           last        = ErrorNumber.NoError;

        foreach(FluxCapture capture in captures.Where(c => c.Head == head && c.Track == track && c.SubTrack == subTrack)
                                               .OrderBy(static c => c.CaptureIndex))
        {
            ErrorNumber read = image.ReadFluxCapture(head, track, subTrack, capture.CaptureIndex,
                                                     out ulong indexResolution, out ulong dataResolution,
                                                     out byte[] indexBuffer, out byte[] dataBuffer);

            if(read != ErrorNumber.NoError)
            {
                last = read;

                continue;
            }

            List<Revolution> captured = FluxTrack.Revolutions(dataResolution, FluxCodec.Decode(dataBuffer),
                                                              indexResolution, FluxCodec.Decode(indexBuffer));

            for(int r = 0; r < captured.Count; r++) origins.Add((capture.CaptureIndex, (uint)r));

            revolutions.AddRange(captured);
        }

        if(revolutions.Count == 0)
        {
            return last == ErrorNumber.NoError
                       ? new BitstreamViewResult(BitstreamViewStatus.NothingForTrack, null)
                       : new BitstreamViewResult(BitstreamViewStatus.ReadError, null, last);
        }

        TrackRecoveryResult result = TrackRecovery.Recover(revolutions, Decoders(), new RecoveryOptions());

        if(result.Bitstream is null) return new BitstreamViewResult(BitstreamViewStatus.NothingRecorded, null);

        uint   length = result.Bitstream.SeamlessLength();
        byte[] bits   = Trim(result.Bitstream.Bits, length);
        byte[] weak   = result.WeakMask is null ? null : Trim(result.WeakMask, length);

        BitstreamFlags flags = BitstreamFlags.None;

        if(weak != null) flags |= BitstreamFlags.HasWeakMask;

        uint splice = 0;

        if(result.WriteSplice is { } found && found.Cell < length)
        {
            flags  |= BitstreamFlags.HasWriteSplice;
            splice =  (uint)found.Cell;
        }

        // The cells every other revolution decides, by the loop that reads them all alike
        List<(byte[] bits, long length)> others = [];

        for(int r = 0; r < revolutions.Count && result.CellTime > 0; r++)
        {
            if(r == result.Revolution) continue;

            CellStream stream = Pll.Recover(revolutions[r], result.CellTime);

            if(stream.Length > 0) others.Add((stream.Bits, stream.Length));
        }

        byte[] agreement = others.Count > 0 ? BitstreamAgreement.Compute(bits, length, others) : null;

        BitstreamInfo info = new()
        {
            Head            = head,
            Track           = track,
            SubTrack        = subTrack,
            Construction    = BitstreamConstruction.SingleRevolution,
            Encoding        = result.Decoder?.Encodings.FirstOrDefault() ?? FloppyEncoding.Unknown,
            Flags           = flags,
            BitLength       = length,
            NominalCellTime = (ulong)Math.Round(result.CellTime * 1000),
            WriteSplice     = splice,
            Agreement       = 0xFFFF,
            SourceCount     = 1
        };

        BitstreamSource[] sources = [];

        if(result.Revolution >= 0 && result.Revolution < origins.Count)
        {
            sources =
            [
                new BitstreamSource
                {
                    CaptureIndex = origins[result.Revolution].capture,
                    Revolution   = origins[result.Revolution].revolution,
                    FirstCell    = 0,
                    LastCell     = length == 0 ? 0 : length - 1
                }
            ];
        }

        return new BitstreamViewResult(BitstreamViewStatus.Loaded,
                                       BitstreamView.Create(info, bits, weak, agreement,
                                                            agreement is null ? 0 : others.Count + 1,
                                                            BitstreamOrigin.DecodedFromFlux, sources, result.Decoder));
    }

    /// <summary>A cell buffer cut to a number of cells, the rest of its last byte cleared</summary>
    static byte[] Trim(byte[] bits, uint length)
    {
        byte[] trimmed = new byte[(length + 7) / 8];
        Array.Copy(bits, trimmed, Math.Min(trimmed.Length, bits.Length));

        if(length % 8 != 0) trimmed[^1] &= (byte)(0xFF << (int)(8 - length % 8));

        return trimmed;
    }
}
