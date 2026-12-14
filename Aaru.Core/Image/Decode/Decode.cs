// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Decode.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes flux captures and bitstreams into bitstreams and sectors.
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
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Aaru.CommonTypes;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Flux;
using Aaru.Flux.Decoders;
using Aaru.Flux.Recovery;
using Aaru.Images;
using Aaru.Localization;
using Humanizer;
using Version = Aaru.CommonTypes.Interop.Version;

namespace Aaru.Core.Image;

/// <summary>
///     Decodes an image of flux captures or bitstreams into one of bitstreams, sectors or both: the flux into cells with
///     the recovery engine, the cells into sectors. Plan R24.
/// </summary>
public sealed partial class Decode
{
    readonly IBaseWritableImage         _output;
    readonly IBaseImage                 _input;
    readonly string                     _outputPath;
    readonly Dictionary<string, string> _options;
    readonly bool                       _bitstreams;
    readonly bool                       _sectors;
    readonly bool                       _keepFlux;
    readonly bool                       _keepBitstream;
    readonly RecoveryOptions            _recovery;
    readonly string                     _driveManufacturer;
    readonly string                     _driveModel;
    readonly string                     _driveSerial;
    readonly FloppyDriveType            _driveType;
    volatile bool                       _aborted;
    int                                 _direct, _voted, _spliced, _repaired, _notRead, _writtenOver, _weak;

    /// <summary>A track decoded: what the engine made of it, as sectors and as a bitstream</summary>
    /// <param name="Reconstructed">
    ///     By sector of <paramref name="Floppy" />, whether the engine voted, spliced or repaired it; <c>null</c> when
    ///     decoded from a bitstream
    /// </param>
    internal sealed record Decoded(
        uint                     Head,
        ushort                   Track,
        byte                     SubTrack,
        FloppyTrack              Floppy,
        BitstreamInfo?           BitstreamInfo,
        byte[]                   Bits,
        byte[]                   WeakMask,
        BitstreamSource[]        Sources,
        bool[]                   Reconstructed,
        uint[]                   IndexOffsets = null);

    /// <summary>Creates a decode</summary>
    /// <param name="input">Image of flux captures or bitstreams</param>
    /// <param name="output">Image to write, not yet created</param>
    /// <param name="outputPath">Path of the image to write</param>
    /// <param name="options">Options of the output format</param>
    /// <param name="bitstreams">Write bitstreams</param>
    /// <param name="sectors">Write sectors</param>
    /// <param name="keepFlux">Write the input's flux captures too</param>
    /// <param name="keepBitstream">Write the input's bitstreams too</param>
    /// <param name="recovery">Switches of the recovery engine</param>
    /// <param name="driveManufacturer">Manufacturer of the drive that captured the flux</param>
    /// <param name="driveModel">Model of the drive that captured the flux</param>
    /// <param name="driveSerial">Serial number of the drive that captured the flux</param>
    /// <param name="driveType">Size of the drive that captured the flux</param>
    public Decode(IBaseImage input, IBaseWritableImage output, string outputPath, Dictionary<string, string> options,
                  bool bitstreams, bool sectors, bool keepFlux, bool keepBitstream, RecoveryOptions recovery,
                  string driveManufacturer, string driveModel, string driveSerial,
                  FloppyDriveType driveType = FloppyDriveType.Unknown)
    {
        _input             = input;
        _output            = output;
        _outputPath        = outputPath;
        _options           = options ?? [];
        _bitstreams        = bitstreams;
        _sectors           = sectors;
        _keepFlux          = keepFlux;
        _keepBitstream     = keepBitstream;
        recovery           ??= new RecoveryOptions();

        // Many tracks are decoded at the same time: their revolutions one after the other
        _recovery = new RecoveryOptions
        {
            NoReconstruction    = recovery.NoReconstruction,
            Voting              = recovery.Voting,
            Splice              = recovery.Splice,
            Repair              = recovery.Repair,
            RepairWeakChecks    = recovery.RepairWeakChecks,
            SequenceDetection   = recovery.SequenceDetection,
            RiskThreshold       = recovery.RiskThreshold,
            ParallelRevolutions = false
        };
        _driveManufacturer = driveManufacturer;
        _driveModel        = driveModel;
        _driveSerial       = driveSerial;
        _driveType         = driveType;
    }

    /// <summary>Creates a decode that only decodes the tracks in memory, with <see cref="DecodeTracks" /></summary>
    /// <param name="input">Image of flux captures or bitstreams</param>
    /// <param name="recovery">Switches of the recovery engine</param>
    public Decode(IBaseImage input, RecoveryOptions recovery) : this(input, null, null, null, false, true, false,
                                                                     false, recovery, null, null, null) {}

    /// <summary>Event raised when the progress bar is no longer needed</summary>
    public event EndProgressHandler EndProgress;

    /// <summary>Event raised when a progress bar is needed</summary>
    public event InitProgressHandler InitProgress;

    /// <summary>Event raised to update the status</summary>
    public event UpdateStatusHandler UpdateStatus;

    /// <summary>Event raised when an error occurs that does not stop the decode</summary>
    public event ErrorMessageHandler ErrorMessage;

    /// <summary>Event raised when an error stops the decode</summary>
    public event ErrorMessageHandler StoppingErrorMessage;

    /// <summary>Event raised to update the progress bar</summary>
    public event UpdateProgressHandler UpdateProgress;

    /// <summary>
    ///     Event raised, from any thread, as each track is decoded, with its sectors: tracks may be decoded many at a
    ///     time, in any order
    /// </summary>
    public event Action<DecodedTrack> TrackDecoded;

    /// <summary>Tells that a track was decoded</summary>
    void RaiseTrackDecoded(Decoded decoded)
    {
        TrackDecoded?.Invoke(new DecodedTrack(decoded.Head, decoded.Track, decoded.SubTrack, decoded.Floppy,
                                              decoded.BitstreamInfo?.BitLength ?? 0, decoded.Reconstructed));
    }

    /// <summary>Stops the decode, unless it is writing the tracks of a dump into the image dumped into</summary>
    public void Abort()
    {
        if(!_writing) _aborted = true;
    }

    /// <summary>
    ///     Checks that what was asked can be done: a layer to make, an input to make it from, and an output that can hold
    ///     every layer asked for
    /// </summary>
    /// <returns>The reason it cannot, or <c>null</c></returns>
    public string Check()
    {
        bool hasFlux       = HasFlux();
        bool hasBitstreams = HasBitstreams();

        if(!_bitstreams && !_sectors) return UI.Decode_choose_bitstreams_sectors_or_both;

        if(!hasFlux && !hasBitstreams) return UI.Decode_input_has_no_flux_nor_bitstreams;

        // An input of bitstreams is decoded into sectors: its bitstreams are kept, not made again
        if(_bitstreams && !hasFlux) return UI.Decode_input_is_bitstreams_keep_them_instead;

        if(_bitstreams && _keepBitstream) return UI.Decode_bitstreams_made_or_kept_not_both;

        if((_bitstreams || _keepBitstream) && _output is not IWritableBitstreamImage)
            return UI.Decode_output_cannot_hold_bitstreams;

        if(_keepBitstream && !hasBitstreams) return UI.Decode_input_has_no_bitstreams_to_keep;

        if(_sectors && _output is not AaruFormat) return UI.Decode_sectors_need_AaruFormat;

        if(_keepFlux && !hasFlux) return UI.Decode_input_has_no_flux_to_keep;

        if(_keepFlux && _output is not IWritableFluxImage) return UI.Decode_output_cannot_hold_flux;

        return null;
    }

    /// <summary>Decodes the input and writes the output</summary>
    /// <returns>Error number</returns>
    public ErrorNumber Start()
    {
        string problem = Check();

        if(problem != null)
        {
            StoppingErrorMessage?.Invoke(problem);

            return ErrorNumber.InvalidArgument;
        }

        // The user's choice, but what they choose is told
        if(_recovery.RiskThreshold > RecoveryOptions.CALIBRATED_RISK_THRESHOLD &&
           !_recovery.NoReconstruction                                          &&
           (_recovery.Voting || _recovery.Splice || _recovery.Repair))
        {
            UpdateStatus?.Invoke(string.Format(UI.Decode_risk_threshold_0_above_1_measured_wrong_more_often_WithMarkup,
                                               _recovery.RiskThreshold, RecoveryOptions.CALIBRATED_RISK_THRESHOLD));
        }

        // From the flux of the tracks that have any, else from their bitstreams
        List<Decoded> tracks = FromInput();

        if(_aborted) return ErrorNumber.NoError;

        if(HasFlux()) Report();

        FloppyLayout layout = Layout(tracks);

        ulong userSectors     = _sectors ? layout.UserSectors : 0;
        ulong overflowSectors = _sectors ? layout.OverflowSectors : 0;
        uint  sectorSize      = _sectors && layout.SectorSize > 0 ? layout.SectorSize : 512;

        // Sectors alone, and none decoded, would give an image with nothing in it, that can't be closed
        if(_sectors && userSectors == 0 && overflowSectors == 0 && !_bitstreams && !_keepBitstream && !_keepFlux)
        {
            StoppingErrorMessage?.Invoke(UI.Decode_no_sectors_decoded);

            return ErrorNumber.NoData;
        }

        // The input's media type if it knows one, else the one the decoded geometry is known as
        MediaType mediaType = _input.Info.MediaType;

        if(mediaType == MediaType.Unknown)
        {
            // The drive's size tells apart media types of the same geometry
            FloppyDriveType driveType = _driveType != FloppyDriveType.Unknown
                                            ? _driveType
                                            : _input.DumpHardware?.Select(static h => h.DriveType)
                                                    .FirstOrDefault(static t => t is not null) ??
                                              FloppyDriveType.Unknown;

            mediaType = GuessMediaType(layout, tracks, driveType);

            if(mediaType != MediaType.Unknown)
                UpdateStatus?.Invoke(string.Format(Localization.Core.Media_identified_as_0, mediaType.Humanize()));
        }

        UpdateStatus?.Invoke(UI.Invoke_Opening_image_file);

        if(!_output.Create(_outputPath, mediaType, _options, userSectors, 0, (uint)overflowSectors, sectorSize))
        {
            StoppingErrorMessage?.Invoke(string.Format(UI.Error_0_creating_output_image, _output.ErrorMessage));

            return ErrorNumber.CannotCreateFormat;
        }

        ErrorNumber errno = WriteTracks(_output, tracks, layout);

        if(errno == ErrorNumber.NoError && _keepBitstream)
            errno = KeepBitstreams((IBitstreamImage)_input, (IWritableBitstreamImage)_output);

        if(errno == ErrorNumber.NoError && _keepFlux) errno = WriteFlux((IFluxImage)_input, (IWritableFluxImage)_output);

        if(errno != ErrorNumber.NoError) return errno;

        SetMetadata(userSectors);

        UpdateStatus?.Invoke(UI.Closing_output_image);

        if(_output.Close()) return ErrorNumber.NoError;

        StoppingErrorMessage?.Invoke(string.Format(UI.Error_0_closing_output_image_Contents_are_not_correct,
                                                   _output.ErrorMessage));

        return ErrorNumber.WriteError;
    }

    /// <summary>
    ///     The address mappings, and the sectors they give, from the tracks decoded; tells how many of the disk's
    ///     logical sectors were read
    /// </summary>
    /// <param name="tracks">Tracks decoded</param>
    /// <returns>The layout, completed</returns>
    internal FloppyLayout Layout(List<Decoded> tracks)
    {
        FloppyLayout layout = new();

        foreach(Decoded track in tracks.Where(static t => t.Floppy != null))
        {
            layout.AddTrack(track.Floppy.Info);

            foreach(FloppySectorInfo sector in track.Floppy.Sectors)
                layout.AddSector(track.Head, track.Track, track.SubTrack, sector,
                                 track.Floppy.Data.AsSpan((int)sector.Offset, (int)sector.Length).ToArray());
        }

        layout.Complete();

        ReportLogical(layout);

        return layout;
    }

    /// <summary>The media type the tracks decoded are known as</summary>
    /// <param name="layout">Layout of the tracks</param>
    /// <param name="tracks">Tracks decoded</param>
    /// <param name="driveType">Size of the drive that read them: it tells apart media types of one geometry</param>
    /// <returns>The media type, <see cref="MediaType.Unknown" /> if none is known</returns>
    internal static MediaType GuessMediaType(FloppyLayout layout, List<Decoded> tracks, FloppyDriveType driveType)
    {
        return layout.GuessMediaType(driveType, FloppyPlatformHint.Of(layout, tracks.Select(static t => t.Floppy)));
    }

    /// <summary>
    ///     Writes what was asked of the tracks decoded into an image already created: their sectors, the address
    ///     mappings and tables first, and their bitstreams
    /// </summary>
    /// <param name="output">Image to write, created</param>
    /// <param name="tracks">Tracks decoded</param>
    /// <param name="layout">Their layout, from <see cref="Layout" /></param>
    /// <returns>Error number</returns>
    internal ErrorNumber WriteTracks(IBaseWritableImage output, List<Decoded> tracks, FloppyLayout layout)
    {
        ErrorNumber errno = ErrorNumber.NoError;

        if(_sectors) errno = WriteSectors((IWritableFloppyImage)output, tracks, layout);

        if(errno == ErrorNumber.NoError && _bitstreams)
            errno = WriteBitstreams((IWritableBitstreamImage)output, tracks);

        return errno;
    }

    /// <summary>
    ///     Decodes every track of the input into sectors, from its flux captures where it holds any, else from its
    ///     bitstreams, writing nothing
    /// </summary>
    /// <returns>The tracks decoded, empty if the input holds neither flux nor bitstreams</returns>
    public List<DecodedTrack> DecodeTracks()
    {
        return InMemory(FromInput());
    }

    /// <summary>
    ///     Decodes every track of the input: from its flux captures, and from its bitstreams the tracks that have no
    ///     flux, as images that store some tracks as flux and others as bitstreams (WOZ 2.1, MOOF) do
    /// </summary>
    List<Decoded> FromInput()
    {
        if(!HasFlux()) return HasBitstreams() ? FromBitstreams((IBitstreamImage)_input) : [];

        List<Decoded> tracks = FromFlux((IFluxImage)_input);

        if(_aborted || !HasBitstreams()) return tracks;

        HashSet<(uint head, ushort track, byte subTrack)> flux =
            tracks.Select(static t => (t.Head, t.Track, t.SubTrack)).ToHashSet();

        List<Decoded> bitstreams = FromBitstreams((IBitstreamImage)_input, flux);

        if(bitstreams.Count == 0) return tracks;

        return tracks.Concat(bitstreams)
                     .OrderBy(static t => t.Track)
                     .ThenBy(static t => t.Head)
                     .ThenBy(static t => t.SubTrack)
                     .ToList();
    }

    /// <summary>
    ///     Decodes the bitstreams of the input into sectors with the bitstream decoders, writing nothing; its flux
    ///     captures, if it holds any, are not looked at
    /// </summary>
    /// <returns>The tracks decoded, empty if the input holds no bitstreams</returns>
    public List<DecodedTrack> DecodeBitstreamTracks()
    {
        return InMemory(HasBitstreams() ? FromBitstreams((IBitstreamImage)_input) : []);
    }

    /// <summary>Tracks decoded, as given to callers that decode in memory</summary>
    static List<DecodedTrack> InMemory(List<Decoded> tracks)
    {
        return tracks.Select(static t => new DecodedTrack(t.Head, t.Track, t.SubTrack, t.Floppy,
                                                          t.BitstreamInfo?.BitLength ?? 0, t.Reconstructed))
                     .ToList();
    }

    /// <summary>The physical tracks of the input: of its flux captures and of its bitstreams</summary>
    IEnumerable<(uint head, ushort cylinder, byte subTrack)> ReadTracks()
    {
        IEnumerable<(uint head, ushort cylinder, byte subTrack)> tracks = [];

        if(HasFlux())
        {
            ((IFluxImage)_input).GetAllFluxCaptures(out List<FluxCapture> captures);

            tracks = captures.Select(static c => (c.Head, c.Track, c.SubTrack));
        }

        if(!HasBitstreams()) return tracks;

        ((IBitstreamImage)_input).GetAllBitstreams(out List<BitstreamInfo> bitstreams);

        return tracks.Concat(bitstreams.Select(static b => (b.Head, b.Track, b.SubTrack))).Distinct();
    }

    /// <summary>Whether the input holds flux captures: an image may be able to and hold none</summary>
    bool HasFlux() => _input is IFluxImage flux                                                   &&
                      flux.GetAllFluxCaptures(out List<FluxCapture> captures) == ErrorNumber.NoError &&
                      captures is { Count: > 0 };

    /// <summary>Whether the input holds bitstreams</summary>
    bool HasBitstreams() => _input is IBitstreamImage image                                                &&
                            image.GetAllBitstreams(out List<BitstreamInfo> bitstreams) == ErrorNumber.NoError &&
                            bitstreams is { Count: > 0 };

    /// <summary>
    ///     Decodes every track of the flux captures with the recovery engine, many at the same time; the first track's
    ///     decoder and cell time are tried first on the others
    /// </summary>
    List<Decoded> FromFlux(IFluxImage input)
    {
        if(input.GetAllFluxCaptures(out List<FluxCapture> captures) != ErrorNumber.NoError || captures is null)
            return [];

        List<IGrouping<(uint Head, ushort Track, byte SubTrack), FluxCapture>> groups =
            captures.GroupBy(static c => (c.Head, c.Track, c.SubTrack))
                    .OrderBy(static g => g.Key.Track)
                    .ThenBy(static g => g.Key.Head)
                    .ThenBy(static g => g.Key.SubTrack)
                    .ToList();

        IRecoverableDecoder[] decoders = FluxDecoders();

        ConcurrentDictionary<int, Decoded>             decoded = [];
        ConcurrentDictionary<int, TrackRecoveryResult> results = [];
        TrackRecoveryResult                            first   = null;
        int                                            done    = 0;

        Decoded One(int g, TrackRecoveryResult previous, out TrackRecoveryResult result)
        {
            (uint head, ushort track, byte subTrack) = groups[g].Key;

            // Every revolution of every capture of the track, and where each comes from
            List<Revolution>                      revolutions = [];
            List<(uint capture, uint revolution)> origins     = [];

            foreach(FluxCapture capture in groups[g].OrderBy(static c => c.CaptureIndex))
            {
                ErrorNumber read;
                ulong       indexResolution, dataResolution;
                byte[]      indexBuffer,     dataBuffer;

                // Tracks are decoded many at a time, but images need not be read so
                lock(input)
                {
                    read = input.ReadFluxCapture(head, track, subTrack, capture.CaptureIndex, out indexResolution,
                                                 out dataResolution, out indexBuffer, out dataBuffer);
                }

                if(read != ErrorNumber.NoError) continue;

                List<Revolution> captured = FluxTrack.Revolutions(dataResolution, FluxCodec.Decode(dataBuffer),
                                                                  indexResolution, FluxCodec.Decode(indexBuffer));

                for(int r = 0; r < captured.Count; r++) origins.Add((capture.CaptureIndex, (uint)r));

                revolutions.AddRange(captured);
            }

            Decoded decodedTrack = DecodeRevolutions(head, track, subTrack, revolutions, origins, decoders, _recovery,
                                                     previous, out result);

            results[g] = result;
            Count(result);
            RaiseTrackDecoded(decodedTrack);

            return decodedTrack;
        }

        InitProgress?.Invoke();

        if(groups.Count > 0)
        {
            decoded[0] = One(0, null, out first);
            UpdateProgress?.Invoke(string.Format(UI.Decoding_track_0_of_head_1, groups[0].Key.Track, groups[0].Key.Head),
                                   ++done, groups.Count);
        }

        Parallel.For(1, groups.Count, (g, state) =>
        {
            if(_aborted)
            {
                state.Stop();

                return;
            }

            decoded[g] = One(g, first, out _);

            int count = Interlocked.Increment(ref done);

            UpdateProgress?.Invoke(string.Format(UI.Decoding_track_0_of_head_1, groups[g].Key.Track, groups[g].Key.Head),
                                   count, groups.Count);
        });

        EndProgress?.Invoke();

        List<int> order = decoded.Keys.Order().ToList();

        // Reads of sectors with an 8-bit check that the reads of the neighbouring tracks outvote are not taken
        List<DecodedFluxTrack> recovered = order.Select(g => new DecodedFluxTrack(decoded[g].Head, decoded[g].Track,
                                                                                  decoded[g].SubTrack,
                                                                                  decoded[g].Floppy, results[g]))
                                                .ToList();

        FloppyTrack[] checkedTracks = NeighbourReads.Check(recovered);

        return order.Select((g, i) => decoded[g] with { Floppy = checkedTracks[i] }).ToList();
    }

    /// <summary>The decoders the recovery engine tries on a track's flux</summary>
    internal static IRecoverableDecoder[] FluxDecoders()
    {
        return FloppyDecoders.All();
    }

    /// <summary>
    ///     Decodes the revolutions of a track with the recovery engine, into its sectors and its bitstream
    /// </summary>
    /// <param name="head">Physical head</param>
    /// <param name="track">Physical track</param>
    /// <param name="subTrack">Quarter or half step, 0 normally</param>
    /// <param name="revolutions">Every revolution of every capture of the track, in capture order</param>
    /// <param name="origins">By revolution, the capture it comes from and its number in it</param>
    /// <param name="decoders">Decoders to try</param>
    /// <param name="recovery">Switches of the recovery engine</param>
    /// <param name="previous">
    ///     A track decoded before, whose decoder and cell time are tried first; <c>null</c> if none
    /// </param>
    /// <param name="result">What the recovery engine made of the track</param>
    /// <returns>The track decoded</returns>
    internal static Decoded DecodeRevolutions(uint head, ushort track, byte subTrack, List<Revolution> revolutions,
                                              IReadOnlyList<(uint capture, uint revolution)> origins,
                                              IRecoverableDecoder[] decoders, RecoveryOptions recovery,
                                              TrackRecoveryResult previous, out TrackRecoveryResult result)
    {
        result = TrackRecovery.Recover(revolutions, decoders, recovery, 0, previous);

        FloppyTrack floppy = FloppyTrackBuilder.Build(result, head, track, subTrack, revolutions);

        // Sectors start at the first cell of the field they were recovered from
        HashSet<long> rebuilt = result.Fields.Values.Where(static f => f.Method != RecoveryMethod.Direct)
                                      .Select(static f => f.Field.FirstCell)
                                      .ToHashSet();

        bool[] reconstructed = floppy.Sectors.Select(s => rebuilt.Contains(s.DataBitOffset)).ToArray();

        if(result.Bitstream is null)
            return new Decoded(head, track, subTrack, floppy, null, null, null, null, reconstructed);

        // The bitstream: the revolution's cells from index to index, without those read past it, as many as join
        // its end to its start as the medium does, for fields that wrap the index to read across the join
        uint   length = result.Bitstream.SeamlessLength();
        byte[] bits   = Trim(result.Bitstream.Bits, length);
        byte[] weak   = result.WeakMask is null ? null : Trim(result.WeakMask, length);

        BitstreamFlags flags = BitstreamFlags.None;

        if(weak != null) flags |= BitstreamFlags.HasWeakMask;

        if(result.WriteSplice is { } splice && splice.Cell < length) flags |= BitstreamFlags.HasWriteSplice;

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
            WriteSplice     = (flags & BitstreamFlags.HasWriteSplice) != 0 ? (uint)result.WriteSplice!.Value.Cell : 0,
            Agreement       = 0xFFFF
        };

        (uint capture, uint revolution) origin =
            result.Revolution < origins.Count ? origins[result.Revolution] : (0, 0);

        BitstreamSource[] sources =
        [
            new()
            {
                CaptureIndex = origin.capture,
                Revolution   = origin.revolution,
                FirstCell    = 0,
                LastCell     = length - 1
            }
        ];

        // The index first, then the sector holes of hard-sectored media
        uint[] indexOffsets = result.Bitstream.SectorHoles.Length > 0
                                  ? [0, ..result.Bitstream.SectorHoles.Where(h => h < length)]
                                  : [0];

        return new Decoded(head, track, subTrack, floppy, info, bits, weak, sources, reconstructed, indexOffsets);
    }

    /// <summary>Counts how the sectors of a track were obtained, and those not read</summary>
    void Count(TrackRecoveryResult result)
    {
        foreach(RecoveredField field in result.Fields.Values)
        {
            switch(field.Method)
            {
                case RecoveryMethod.Voted:
                    Interlocked.Increment(ref _voted);

                    break;
                case RecoveryMethod.Spliced:
                    Interlocked.Increment(ref _spliced);

                    break;
                case RecoveryMethod.Repaired:
                    Interlocked.Increment(ref _repaired);

                    break;
                default:
                    Interlocked.Increment(ref _direct);

                    break;
            }
        }

        Interlocked.Add(ref _notRead, result.Failed.Count);
        Interlocked.Add(ref _writtenOver, result.Overwritten.Count);
        Interlocked.Add(ref _weak, result.Weak.Count);
    }

    /// <summary>
    ///     Tells how the sectors were obtained; that reconstructed ones may be wrong, or, when sectors were not read and
    ///     a technique that could recover them is off, that it can be asked for, and at what risk
    /// </summary>
    void Report()
    {
        string physical = UI.Decode_sectors_0_read_1_voted_2_spliced_3_repaired_4_not_read_5_written_over_6_weak_WithMarkup;

        UpdateStatus?.Invoke(string.Format(physical, _direct, _voted, _spliced, _repaired, _notRead, _writtenOver,
                                           _weak));

        int reconstructed = _voted + _spliced + _repaired;

        if(reconstructed > 0)
            UpdateStatus?.Invoke(string.Format(UI.Decode_0_sectors_reconstructed_may_be_wrong_WithMarkup,
                                               reconstructed));

        bool allOn = !_recovery.NoReconstruction && _recovery.Voting && _recovery.Splice && _recovery.Repair;

        if(_notRead > 0 && !allOn)
            UpdateStatus?.Invoke(string.Format(UI.Decode_0_sectors_not_read_reconstruction_off_WithMarkup, _notRead));
    }

    /// <summary>
    ///     Tells how many of the disk's logical sectors were read: those its mappings give, which a physical sector may
    ///     hold several of (XDF, 2M) or part of (2MGUI), and that may not be on the disk at all
    /// </summary>
    void ReportLogical(FloppyLayout layout)
    {
        ulong read     = 0;
        ulong notFound = 0;

        for(ulong address = 0; address < layout.UserSectors; address++)
        {
            layout.ReadSector(address, false, out _, out SectorStatus status);

            switch(status)
            {
                case SectorStatus.Dumped:
                    read++;

                    break;
                case SectorStatus.NotDumped:
                    notFound++;

                    break;
            }
        }

        UpdateStatus?.Invoke(string.Format(UI.Decode_sectors_0_of_1_read_2_not_read_3_not_found_WithMarkup,
                                           read,
                                           layout.UserSectors,
                                           layout.UserSectors - read - notFound,
                                           notFound));
    }

    /// <summary>Decodes the bitstreams of the input into sectors with the bitstream decoders</summary>
    /// <param name="input">The input</param>
    /// <param name="skip">Tracks not to decode, as they were from their flux</param>
    List<Decoded> FromBitstreams(IBitstreamImage input,
                                 IReadOnlySet<(uint head, ushort track, byte subTrack)> skip = null)
    {
        if(input.GetAllBitstreams(out List<BitstreamInfo> bitstreams) != ErrorNumber.NoError || bitstreams is null)
            return [];

        if(skip is not null)
            bitstreams = bitstreams.Where(b => !skip.Contains((b.Head, b.Track, b.SubTrack))).ToList();

        List<Decoded> decoded = [];

        InitProgress?.Invoke();

        for(int i = 0; i < bitstreams.Count && !_aborted; i++)
        {
            BitstreamInfo listed = bitstreams[i];

            UpdateProgress?.Invoke(string.Format(UI.Decoding_track_0_of_head_1, listed.Track, listed.Head), i + 1,
                                   bitstreams.Count);

            if(input.ReadBitstream(listed.Head, listed.Track, listed.SubTrack, out BitstreamInfo info, out byte[] bits,
                                   out uint[] indexOffsets) !=
               ErrorNumber.NoError)
                continue;

            input.ReadBitstreamWeakMask(info.Head, info.Track, info.SubTrack, out byte[] weak);

            FloppyTrack floppy = null;

            // The decoders of the encoding the image states first
            foreach(IBitstreamDecoder decoder in FloppyDecoders.For(info.Encoding))
            {
                if(decoder.Decode(info, bits, indexOffsets, weak, out FloppyTrackInfo track,
                                  out FloppySectorInfo[] sectors, out byte[] data) !=
                   ErrorNumber.NoError)
                    continue;

                floppy = new FloppyTrack(track, sectors, data, new Dictionary<uint, byte[]>(),
                                         Tags(decoder, info, bits, sectors));

                break;
            }

            decoded.Add(new Decoded(info.Head, info.Track, info.SubTrack, floppy, info, bits, weak, null, null,
                                    indexOffsets));
            RaiseTrackDecoded(decoded[^1]);
        }

        EndProgress?.Invoke();

        return decoded;
    }

    /// <summary>A cell buffer cut to a number of cells, the rest of its last byte cleared</summary>
    static byte[] Trim(byte[] bits, uint length)
    {
        byte[] trimmed = new byte[(length + 7) / 8];
        Array.Copy(bits, trimmed, Math.Min(trimmed.Length, bits.Length));

        if(length % 8 != 0) trimmed[^1] &= (byte)(0xFF << (int)(8 - length % 8));

        return trimmed;
    }

    /// <summary>Writes the sectors of every track, the address mappings first</summary>
    ErrorNumber WriteSectors(IWritableFloppyImage output, List<Decoded> tracks, FloppyLayout layout)
    {
        foreach(KeyValuePair<byte, ushort[]> table in layout.FloppySkewTables)
        {
            if(output.SetFloppySkewTable(table.Key, table.Value)) continue;

            StoppingErrorMessage?.Invoke(string.Format(UI.Error_0_setting_floppy_skew_table_1_not_continuing,
                                                       output.ErrorMessage, table.Key));

            return ErrorNumber.WriteError;
        }

        foreach(KeyValuePair<byte, FloppyPiece[]> table in layout.FloppyPieceTables.OrderBy(static t => t.Key))
        {
            if(output.SetFloppyPieceTable(table.Key, table.Value)) continue;

            StoppingErrorMessage?.Invoke(string.Format(UI.Error_0_setting_floppy_piece_table_1_not_continuing,
                                                       output.ErrorMessage,
                                                       table.Key));

            return ErrorNumber.WriteError;
        }

        if(layout.FloppyMappings.Count > 0 && !output.SetFloppyMappings(layout.FloppyMappings.ToArray()))
        {
            StoppingErrorMessage?.Invoke(string.Format(UI.Error_0_setting_floppy_address_mappings_not_continuing,
                                                       output.ErrorMessage));

            return ErrorNumber.WriteError;
        }

        UpdateStatus?.Invoke(UI.Decode_writing_sectors_WithMarkup);
        InitProgress?.Invoke();

        for(int i = 0; i < tracks.Count && !_aborted; i++)
        {
            Decoded track = tracks[i];

            if(track.Floppy is null) continue;

            UpdateProgress?.Invoke(string.Format(UI.Converting_track_0_of_head_1, track.Track, track.Head), i + 1,
                                   tracks.Count);

            // The layout may have judged sectors better than their CRC: a format's own check (2MGUI's sums)
            if(layout.GetFloppyTrackLayout(track.Head, track.Track, track.SubTrack, out _,
                                           out FloppySectorInfo[] judged) ==
               ErrorNumber.NoError &&
               judged.Length == track.Floppy.Sectors.Length)
            {
                for(int s = 0; s < judged.Length; s++) track.Floppy.Sectors[s].Status = judged[s].Status;
            }

            bool written = track.Floppy.Sectors.Length > 0
                               ? output.WriteFloppyTrack(track.Floppy.Info, track.Floppy.Sectors, track.Floppy.Data)
                               : output.SetFloppyTrackInfo(track.Floppy.Info);

            if(!written)
            {
                StoppingErrorMessage?.Invoke(string.Format(UI.Error_0_writing_track_1_of_head_2_not_continuing,
                                                           output.ErrorMessage, track.Track, track.Head));

                return ErrorNumber.WriteError;
            }

            foreach((uint slot, byte[] mask) in track.Floppy.WeakMasks)
                WriteTag(output, track, slot, SectorTagType.FloppyWeakMask, mask);

            foreach((uint slot, IReadOnlyDictionary<SectorTagType, byte[]> tags) in track.Floppy.Tags)
            {
                foreach((SectorTagType tag, byte[] value) in tags) WriteTag(output, track, slot, tag, value);
            }
        }

        EndProgress?.Invoke();

        return ErrorNumber.NoError;
    }

    /// <summary>Writes a tag of a sector, reporting and going on if the output refuses it</summary>
    void WriteTag(IWritableFloppyImage output, Decoded track, uint slot, SectorTagType tag, byte[] value)
    {
        if(output.WriteFloppySectorTag(track.Head, track.Track, track.SubTrack, slot, tag, value)) return;

        ErrorMessage?.Invoke(string.Format(UI.Error_0_writing_tag_1_of_sector_2_of_track_3_of_head_4_continuing,
                                           output.ErrorMessage, tag, slot, track.Track, track.Head));
    }

    /// <summary>
    ///     The tags of the sectors a bitstream decoder found, such as Amiga labels, by slot: from the same decoder's
    ///     fields, which start at the cell each sector's data does
    /// </summary>
    static Dictionary<uint, IReadOnlyDictionary<SectorTagType, byte[]>> Tags(IBitstreamDecoder decoder,
                                                                             BitstreamInfo info, byte[] bits,
                                                                             FloppySectorInfo[] sectors)
    {
        Dictionary<uint, IReadOnlyDictionary<SectorTagType, byte[]>> tags = [];

        if(decoder is not IRecoverableDecoder recoverable) return tags;

        Dictionary<long, RecoverableField> fields = [];

        foreach(RecoverableField field in recoverable.Fields(bits, info.BitLength))
            fields.TryAdd(field.FirstCell, field);

        // A track storing every cell twice, as HFE does with FM, was decoded from every other cell: its fields are
        // found there too, placed on the cells as stored
        if(sectors.Length > 0 && !sectors.Any(s => fields.ContainsKey(s.DataBitOffset)) && info.BitLength >= 2)
        {
            for(uint phase = 0; phase < 2; phase++)
            {
                uint length = (info.BitLength - phase) / 2;

                foreach(RecoverableField field in recoverable.Fields(IbmDecoder.Halve(bits, length, phase), length))
                    fields.TryAdd(field.FirstCell * 2 + phase, field);
            }
        }

        for(uint slot = 0; slot < sectors.Length; slot++)
        {
            if(!fields.TryGetValue(sectors[slot].DataBitOffset, out RecoverableField field)) continue;

            IReadOnlyDictionary<SectorTagType, byte[]> sectorTags = recoverable.Tags(field);

            if(sectorTags.Count > 0) tags[slot] = sectorTags;
        }

        return tags;
    }

    /// <summary>Writes the bitstream of every track that has one</summary>
    ErrorNumber WriteBitstreams(IWritableBitstreamImage output, List<Decoded> tracks)
    {
        UpdateStatus?.Invoke(UI.Decode_writing_bitstreams_WithMarkup);
        InitProgress?.Invoke();

        for(int i = 0; i < tracks.Count && !_aborted; i++)
        {
            Decoded track = tracks[i];

            if(track.BitstreamInfo is not { } info) continue;

            UpdateProgress?.Invoke(string.Format(UI.Converting_track_0_of_head_1, track.Track, track.Head), i + 1,
                                   tracks.Count);

            ErrorNumber errno = output.WriteBitstream(info, track.Bits, track.IndexOffsets ?? [0], track.WeakMask, null,
                                                      track.Sources, null);

            if(errno == ErrorNumber.NoError) continue;

            StoppingErrorMessage?.Invoke(string.Format(UI.Error_0_writing_track_1_of_head_2_not_continuing,
                                                       output.ErrorMessage, track.Track, track.Head));

            return errno;
        }

        EndProgress?.Invoke();

        return ErrorNumber.NoError;
    }

    /// <summary>Writes every bitstream of the input as it is, with what it has that the output can store</summary>
    ErrorNumber KeepBitstreams(IBitstreamImage input, IWritableBitstreamImage output)
    {
        if(input.GetAllBitstreams(out List<BitstreamInfo> bitstreams) != ErrorNumber.NoError || bitstreams is null)
            return ErrorNumber.NoError;

        UpdateStatus?.Invoke(UI.Decode_writing_bitstreams_WithMarkup);
        InitProgress?.Invoke();

        for(int i = 0; i < bitstreams.Count && !_aborted; i++)
        {
            BitstreamInfo bitstream = bitstreams[i];

            UpdateProgress?.Invoke(string.Format(UI.Converting_track_0_of_head_1, bitstream.Track, bitstream.Head),
                                   i + 1, bitstreams.Count);

            ErrorNumber errno = BitstreamCopy.Copy(input, bitstream, output, out string reason);

            if(errno == ErrorNumber.NoError) continue;

            StoppingErrorMessage?.Invoke(string.Format(UI.Error_0_writing_track_1_of_head_2_not_continuing,
                                                       reason, bitstream.Track, bitstream.Head));

            return errno;
        }

        EndProgress?.Invoke();

        return ErrorNumber.NoError;
    }

    /// <summary>Writes every flux capture of the input as it is</summary>
    ErrorNumber WriteFlux(IFluxImage input, IWritableFluxImage output)
    {
        if(input.GetAllFluxCaptures(out List<FluxCapture> captures) != ErrorNumber.NoError || captures is null)
            return ErrorNumber.NoError;

        UpdateStatus?.Invoke(UI.Decode_writing_flux_WithMarkup);
        InitProgress?.Invoke();

        for(int i = 0; i < captures.Count && !_aborted; i++)
        {
            FluxCapture capture = captures[i];

            UpdateProgress?.Invoke(string.Format(UI.Converting_track_0_of_head_1, capture.Track, capture.Head), i + 1,
                                   captures.Count);

            ErrorNumber errno = input.ReadFluxCapture(capture.Head, capture.Track, capture.SubTrack,
                                                      capture.CaptureIndex, out ulong indexResolution,
                                                      out ulong dataResolution, out byte[] indexBuffer,
                                                      out byte[] dataBuffer);

            if(errno == ErrorNumber.NoError)
            {
                errno = output.WriteFluxCapture(indexResolution, dataResolution, indexBuffer, dataBuffer,
                                                capture.Head, capture.Track, capture.SubTrack, capture.CaptureIndex);
            }

            if(errno == ErrorNumber.NoError) continue;

            StoppingErrorMessage?.Invoke(string.Format(UI.Error_0_writing_track_1_of_head_2_not_continuing,
                                                       output.ErrorMessage, capture.Track, capture.Head));

            return errno;
        }

        EndProgress?.Invoke();

        return ErrorNumber.NoError;
    }

    /// <summary>
    ///     The input's image information and dump hardware, the drive that captured the flux added, as given, and this
    ///     program as the software that decoded it
    /// </summary>
    /// <param name="userSectors">Sectors written; the drive read them all</param>
    void SetMetadata(ulong userSectors)
    {
        CommonTypes.Structs.ImageInfo info = _input.Info;
        info.DriveManufacturer = _driveManufacturer ?? info.DriveManufacturer;
        info.DriveModel        = _driveModel        ?? info.DriveModel;
        info.DriveSerialNumber = _driveSerial       ?? info.DriveSerialNumber;

        if(!_output.SetImageInfo(info))
            ErrorMessage?.Invoke(string.Format(UI.Error_0_setting_metadata, _output.ErrorMessage));

        List<DumpHardware> hardware = _input.DumpHardware?.ToList() ?? [];

        if(_driveManufacturer != null || _driveModel != null || _driveSerial != null ||
           _driveType         != FloppyDriveType.Unknown)
        {
            hardware.Add(new DumpHardware
            {
                Manufacturer = _driveManufacturer,
                Model        = _driveModel,
                Serial       = _driveSerial,
                DriveType    = _driveType == FloppyDriveType.Unknown ? null : _driveType,
                Software = new Software
                {
                    Name    = "Aaru",
                    Version = Version.GetInformationalVersion()
                }
            });
        }

        // The drive read every track and every sector: an entry naming none is not kept
        List<TrackExtent> tracks = TrackExtent.FromTracks(ReadTracks());

        foreach(DumpHardware entry in hardware.Where(static h => h.Tracks is not { Count: > 0 }))
            entry.Tracks = tracks;

        if(userSectors > 0)
        {
            foreach(DumpHardware entry in hardware.Where(static h => h.Extents is not { Count: > 0 }))
            {
                entry.Extents =
                [
                    new Extent
                    {
                        Start = 0,
                        End   = userSectors - 1
                    }
                ];
            }
        }

        if(hardware.Count > 0 && !_output.SetDumpHardware(hardware))
            ErrorMessage?.Invoke(string.Format(UI.Error_0_setting_dump_hardware, _output.ErrorMessage));

        // What the input's metadata holds, as how each floppy track read when it was dumped
        if(_input.AaruMetadata is { } metadata && !_output.SetMetadata(metadata))
            ErrorMessage?.Invoke(string.Format(UI.Error_0_setting_metadata, _output.ErrorMessage));
    }
}

/// <summary>
///     A track decoded in memory by <see cref="Decode.DecodeTracks" /> or <see cref="Decode.DecodeBitstreamTracks" />
/// </summary>
/// <param name="Head">Physical head</param>
/// <param name="Track">Physical track</param>
/// <param name="SubTrack">Quarter or half step, 0 normally</param>
/// <param name="Floppy">Its sectors, <c>null</c> if no decoder read the track</param>
/// <param name="Cells">Cells of the track's bitstream from index to index, 0 if it has none</param>
/// <param name="Reconstructed">
///     By sector of <paramref name="Floppy" />, whether the recovery engine voted, spliced or repaired it; <c>null</c>
///     when decoded from a bitstream, which tells nothing of it
/// </param>
public sealed record DecodedTrack(
    uint        Head,
    ushort      Track,
    byte        SubTrack,
    FloppyTrack Floppy,
    uint        Cells,
    bool[]      Reconstructed);