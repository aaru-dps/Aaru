// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Dumping.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes the tracks of a floppy dump as they are dumped, and writes them
//     into the image being dumped into once the dump ends.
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
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Flux;
using Aaru.Flux.Recovery;
using Aaru.Images;
using Aaru.Localization;
using Humanizer;

namespace Aaru.Core.Image;

public sealed partial class Decode
{
    /// <summary>
    ///     The decoders every track given while dumping is decoded with: the same ones, as the first track's decoder is
    ///     tried first on the others only if it is one of them
    /// </summary>
    readonly IRecoverableDecoder[] _dumpDecoders = FluxDecoders();

    /// <summary>Guards the tracks given while dumping</summary>
    readonly Lock _dumpLock = new();

    /// <summary>
    ///     By physical track, how to read its revolutions and where each comes from, as last given: a track read again
    ///     replaces what was given of it before
    /// </summary>
    readonly Dictionary<(uint head, ushort track, byte subTrack),
        Func<(List<Revolution> revolutions, List<(uint capture, uint revolution)> origins)>> _dumpReads = [];

    /// <summary>By physical track, its decode running in the background</summary>
    readonly Dictionary<(uint head, ushort track, byte subTrack), Task<(Decoded track, TrackRecoveryResult result)>>
        _dumpDecodes = [];

    /// <summary>The track decoded first, whose decoder and cell time are tried first on the others</summary>
    (uint head, ushort track, byte subTrack)? _hintTrack;

    /// <summary>The decode of <see cref="_hintTrack" /></summary>
    Task<(Decoded track, TrackRecoveryResult result)> _hintDecode;

    /// <summary>Whether <see cref="_hintTrack" /> was given again after the others were decoded with it</summary>
    bool _hintReplaced;

    /// <summary>When the first track began decoding and the last one ended, in <see cref="Stopwatch" /> ticks</summary>
    long _decodeFirst, _decodeLast;

    /// <summary>
    ///     How long decoding the tracks took, from the first track beginning to the last ending: most of it while the
    ///     dump goes on
    /// </summary>
    public TimeSpan DecodingTime
    {
        get
        {
            lock(_dumpLock)
            {
                return _decodeLast > _decodeFirst
                           ? Stopwatch.GetElapsedTime(_decodeFirst, _decodeLast)
                           : TimeSpan.Zero;
            }
        }
    }

    /// <summary>How long writing the tracks into the image took</summary>
    public TimeSpan WritingTime { get; private set; }

    /// <summary>Set while the tracks are written: stopping then would leave the image half written</summary>
    volatile bool _writing;

    /// <summary>
    ///     Creates a decode of the tracks of a floppy being dumped: given with <see cref="AddTrack" /> as they are
    ///     dumped, decoded in the background, and written with <see cref="WriteDumped" /> into the image dumped into
    /// </summary>
    /// <param name="bitstreams">Write bitstreams</param>
    /// <param name="sectors">Write sectors</param>
    /// <param name="recovery">Switches of the recovery engine</param>
    public Decode(bool bitstreams, bool sectors, RecoveryOptions recovery) : this(null, null, null, null, bitstreams,
        sectors, true, false, recovery, null, null, null) {}

    /// <summary>
    ///     Gives a track dumped, every capture of it, to be decoded in the background with the recovery engine as
    ///     <c>image decode</c> decodes it. A track given again replaces what was given of it before.
    /// </summary>
    /// <param name="head">Physical head</param>
    /// <param name="track">Physical track</param>
    /// <param name="subTrack">Quarter or half step, 0 normally</param>
    /// <param name="resolution">Picoseconds per tick of the flux and index pulses</param>
    /// <param name="captures">
    ///     Every capture of the track: its index in the image, its index pulses and its flux, as stored
    /// </param>
    public void AddTrack(uint head, ushort track, byte subTrack, ulong resolution,
                         IReadOnlyList<(uint capture, byte[] index, byte[] data)> captures)
    {
        (uint capture, byte[] index, byte[] data)[] held = captures.OrderBy(static c => c.capture).ToArray();

        AddRevolutions(head, track, subTrack, () =>
        {
            List<Revolution>                      revolutions = [];
            List<(uint capture, uint revolution)> origins     = [];

            foreach((uint capture, byte[] index, byte[] data) in held)
            {
                List<Revolution> captured = FluxTrack.Revolutions(resolution, FluxCodec.Decode(data), resolution,
                                                                  FluxCodec.Decode(index));

                for(int r = 0; r < captured.Count; r++) origins.Add((capture, (uint)r));

                revolutions.AddRange(captured);
            }

            return (revolutions, origins);
        });
    }

    /// <summary>Gives a track dumped, as how to read its revolutions, to be decoded in the background</summary>
    /// <param name="head">Physical head</param>
    /// <param name="track">Physical track</param>
    /// <param name="subTrack">Quarter or half step, 0 normally</param>
    /// <param name="read">Gives the revolutions of the track, and by revolution the capture it comes from</param>
    internal void AddRevolutions(
        uint head, ushort track, byte subTrack,
        Func<(List<Revolution> revolutions, List<(uint capture, uint revolution)> origins)> read)
    {
        (uint head, ushort track, byte subTrack) key = (head, track, subTrack);

        lock(_dumpLock)
        {
            _dumpReads[key] = read;

            if(_hintTrack is null)
            {
                _hintTrack       = key;
                _hintDecode      = Task.Run(() => DecodeDumped(key, read, null));
                _dumpDecodes[key] = _hintDecode;

                return;
            }

            if(_hintTrack == key) _hintReplaced = true;

            Task<(Decoded track, TrackRecoveryResult result)> hint = _hintDecode;

            _dumpDecodes[key] = Task.Run(async () =>
            {
                (Decoded _, TrackRecoveryResult first) = await hint.ConfigureAwait(false);

                return DecodeDumped(key, read, first);
            });
        }
    }

    /// <summary>Decodes a track given while dumping</summary>
    (Decoded track, TrackRecoveryResult result) DecodeDumped((uint head, ushort track, byte subTrack) key,
                                                             Func<(List<Revolution> revolutions,
                                                                 List<(uint capture, uint revolution)> origins)> read,
                                                             TrackRecoveryResult previous)
    {
        long began = Stopwatch.GetTimestamp();

        (List<Revolution> revolutions, List<(uint capture, uint revolution)> origins) = read();

        Decoded decoded = DecodeRevolutions(key.head, key.track, key.subTrack, revolutions, origins, _dumpDecoders,
                                            _recovery, previous, out TrackRecoveryResult result);

        long ended = Stopwatch.GetTimestamp();

        RaiseTrackDecoded(decoded);

        lock(_dumpLock)
        {
            if(_decodeFirst == 0 || began < _decodeFirst) _decodeFirst = began;

            if(ended > _decodeLast) _decodeLast = ended;
        }

        return (decoded, result);
    }

    /// <summary>
    ///     Waits for the tracks given while dumping to be decoded, as <c>image decode</c> decodes them: the first track
    ///     of the disk is decoded first, and its decoder and cell time tried first on the others. If the tracks were
    ///     given in another order, as a resumed dump or a track read again at the end gives them, they are decoded
    ///     again in that one.
    /// </summary>
    /// <returns>The tracks decoded, in the order of the disk, with what the recovery engine made of each</returns>
    List<(Decoded track, TrackRecoveryResult result)> WaitDumped()
    {
        List<(uint head, ushort track, byte subTrack)> keys;
        (uint head, ushort track, byte subTrack)?      hint;
        bool                                           replaced;

        lock(_dumpLock)
        {
            keys = _dumpReads.Keys.OrderBy(static k => k.track)
                             .ThenBy(static k => k.head)
                             .ThenBy(static k => k.subTrack)
                             .ToList();

            hint     = _hintTrack;
            replaced = _hintReplaced;
        }

        if(keys.Count == 0) return [];

        Dictionary<(uint head, ushort track, byte subTrack), (Decoded track, TrackRecoveryResult result)> done = [];

        InitProgress?.Invoke();

        // Decoded with another track's hint than image decode would use: decoded again with the first track's
        if(replaced || hint != keys[0])
        {
            Func<(List<Revolution> revolutions, List<(uint capture, uint revolution)> origins)> firstRead;

            lock(_dumpLock) firstRead = _dumpReads[keys[0]];

            done[keys[0]] = DecodeDumped(keys[0], firstRead, null);

            TrackRecoveryResult first = done[keys[0]].result;
            int                 count = 1;

            UpdateProgress?.Invoke(string.Format(UI.Decoding_track_0_of_head_1, keys[0].track, keys[0].head), count,
                                   keys.Count);

            Parallel.For(1, keys.Count, k =>
            {
                if(_aborted) return;

                Func<(List<Revolution> revolutions, List<(uint capture, uint revolution)> origins)> read;

                lock(_dumpLock) read = _dumpReads[keys[k]];

                (Decoded track, TrackRecoveryResult result) decoded = DecodeDumped(keys[k], read, first);

                lock(done) done[keys[k]] = decoded;

                UpdateProgress?.Invoke(string.Format(UI.Decoding_track_0_of_head_1, keys[k].track, keys[k].head),
                                       Interlocked.Increment(ref count), keys.Count);
            });
        }
        else
        {
            for(int k = 0; k < keys.Count && !_aborted; k++)
            {
                Task<(Decoded track, TrackRecoveryResult result)> task;

                lock(_dumpLock) task = _dumpDecodes[keys[k]];

                UpdateProgress?.Invoke(string.Format(UI.Decoding_track_0_of_head_1, keys[k].track, keys[k].head),
                                       k + 1, keys.Count);

                // Bounded, so a stop asked for is heard while a track is still being decoded
                while(!task.Wait(200))
                {
                    if(_aborted) break;
                }

                if(task.IsCompletedSuccessfully) done[keys[k]] = task.Result;
            }
        }

        EndProgress?.Invoke();

        return keys.Where(done.ContainsKey).Select(k => done[k]).ToList();
    }

    /// <summary>
    ///     Whether the address mappings of an image that holds sectors already, and the tables they name, are those of
    ///     the layout: they can not change once sectors are written
    /// </summary>
    static bool SameAddresses(AaruFormat output, FloppyLayout layout)
    {
        if(!output.FloppyMappings.SequenceEqual(layout.FloppyMappings)) return false;

        IReadOnlyDictionary<byte, ushort[]>      skewTables  = output.FloppySkewTables;
        IReadOnlyDictionary<byte, FloppyPiece[]> pieceTables = output.FloppyPieceTables;

        foreach(KeyValuePair<byte, ushort[]> table in layout.FloppySkewTables)
        {
            if(skewTables.TryGetValue(table.Key, out ushort[] entries) && !entries.SequenceEqual(table.Value))
                return false;
        }

        foreach(KeyValuePair<byte, FloppyPiece[]> table in layout.FloppyPieceTables)
        {
            if(pieceTables.TryGetValue(table.Key, out FloppyPiece[] pieces) && !pieces.SequenceEqual(table.Value))
                return false;
        }

        return true;
    }

    /// <summary>
    ///     Writes the tracks given while dumping into the image dumped into, open still, once the dump ends: their
    ///     sectors, with the user and overflow sectors and the address mappings they need, and their bitstreams, and
    ///     the media type they are known as if the image has none. The image may hold sectors already, of an earlier
    ///     dump of the disk this one resumes: every track is written again, and sectors written are never moved.
    ///     Nothing is written if the image can not hold them so.
    /// </summary>
    /// <param name="output">Image dumped into, holding the flux of the tracks</param>
    /// <param name="driveType">Size of the drive that dumped the disk</param>
    /// <param name="userSectors">User sectors written, 0 if none</param>
    /// <returns>Error number</returns>
    public ErrorNumber WriteDumped(AaruFormat output, FloppyDriveType driveType, out ulong userSectors)
    {
        userSectors = 0;

        // The user's choice, but what they choose is told
        if(_recovery.RiskThreshold > RecoveryOptions.CALIBRATED_RISK_THRESHOLD &&
           !_recovery.NoReconstruction                                          &&
           (_recovery.Voting || _recovery.Splice || _recovery.Repair))
        {
            UpdateStatus?.Invoke(string.Format(UI.Decode_risk_threshold_0_above_1_measured_wrong_more_often_WithMarkup,
                                               _recovery.RiskThreshold, RecoveryOptions.CALIBRATED_RISK_THRESHOLD));
        }

        List<(Decoded track, TrackRecoveryResult result)> decoded = WaitDumped();

        // Once writing starts it is not stopped: a stop asked for now is heard once the image holds every track
        _writing = true;

        if(_aborted)
        {
            _writing = false;

            return ErrorNumber.Canceled;
        }

        // Only the last decode of each track counts
        _direct = _voted = _spliced = _repaired = _notRead = _writtenOver = _weak = 0;

        foreach((Decoded _, TrackRecoveryResult result) in decoded) Count(result);

        Report();

        List<Decoded> tracks = decoded.Select(static d => d.track).ToList();
        FloppyLayout  layout = Layout(tracks);

        // Sectors the image holds already, of the dump this one resumes, stay where they are: their sector size, and
        // the overflow addresses they took, are kept
        bool  hadSectors = output.Info.Sectors > 0 || output.Info.OverflowSectors > 0;
        ulong user       = _sectors ? layout.UserSectors : 0;
        ulong overflow   = _sectors ? layout.OverflowSectors : 0;

        uint sectorSize = hadSectors              ? output.Info.SectorSize :
                          layout.SectorSize > 0 ? layout.SectorSize : 512;

        if(hadSectors && overflow < output.Info.OverflowSectors) overflow = output.Info.OverflowSectors;

        // Checked before anything changes, so an image that can not hold the sectors is left as it is
        if(hadSectors && _sectors && (user < output.Info.Sectors || !SameAddresses(output, layout)))
        {
            ErrorMessage?.Invoke(UI.Decode_image_holds_sectors_laid_out_otherwise_WithMarkup);
            _writing = false;

            return ErrorNumber.WriteError;
        }

        if(overflow > uint.MaxValue || !output.SetUserSectors(user) || !output.SetOverflowSectors((uint)overflow) ||
           !output.SetSectorSize(sectorSize))
        {
            ErrorMessage?.Invoke(string.Format(UI.Decode_image_cannot_hold_sectors_0_WithMarkup, output.ErrorMessage));
            _writing = false;

            return ErrorNumber.WriteError;
        }

        // The media type the image has, if a dump before this one found it, else the one the sectors are known as
        if(output.Info.MediaType == MediaType.Unknown)
        {
            MediaType mediaType = GuessMediaType(layout, tracks, driveType);

            if(mediaType != MediaType.Unknown)
            {
                UpdateStatus?.Invoke(string.Format(Localization.Core.Media_identified_as_0, mediaType.Humanize()));

                if(!output.SetMediaType(mediaType))
                    ErrorMessage?.Invoke(string.Format(UI.Error_0_setting_metadata, output.ErrorMessage));
            }
        }

        try
        {
            long        began = Stopwatch.GetTimestamp();
            ErrorNumber errno = WriteTracks(output, tracks, layout);
            WritingTime = Stopwatch.GetElapsedTime(began);

            if(errno == ErrorNumber.NoError) userSectors = user;

            return errno;
        }
        finally
        {
            _writing = false;
        }
    }
}