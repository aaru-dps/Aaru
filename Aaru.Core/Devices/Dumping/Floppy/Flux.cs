// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Flux.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Dumps floppy disks as flux, through a board that speaks the Greaseweazle protocol.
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
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Aaru.CommonTypes;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Interop;
using Aaru.CommonTypes.Structs;
using Aaru.Devices.Greaseweazle;
using Aaru.Flux;
using Aaru.Flux.Decoders;
using Aaru.Flux.Recovery;
using Aaru.Images;
using Aaru.Localization;
using Aaru.Logging;
using Humanizer;
using Version = Aaru.CommonTypes.Interop.Version;

namespace Aaru.Core.Devices.Dumping;

/// <summary>What a floppy dump reads: drive, tracks, heads and revolutions</summary>
/// <param name="Unit">Drive, as the PC cable numbers them</param>
/// <param name="FirstTrack">First physical track</param>
/// <param name="LastTrack">Last physical track</param>
/// <param name="Heads">Heads read, 1 or 2; 0 to read as many as the disk is recorded on</param>
/// <param name="Revolutions">Revolutions captured of each track</param>
/// <param name="Tries">Reads tried of a track whose flux came faster than the computer took it</param>
/// <param name="FindLastTrack">
///     Go on past <paramref name="LastTrack" /> while the tracks after it hold sectors of their own, as disks with more
///     cylinders than the standard do
/// </param>
/// <param name="DecodeBitstreams">Decode the flux into bitstreams, as it is dumped, in the same image</param>
/// <param name="DecodeSectors">Decode the flux into sectors, as it is dumped, in the same image</param>
/// <param name="Recovery">Switches of the recovery engine, for decoding</param>
/// <param name="Step">How the head steps: every track, every other one, or every track telling which</param>
/// <param name="Density">Level of the density line, or chosen from reads at both</param>
/// <param name="Packing">When the board sends the flux in Ma'at's packed encoding</param>
/// <param name="Retries">
///     Reads tried again of a track whose sectors do not all read right; <c>null</c> to go on until two in a row read
///     nothing more, at most <paramref name="MaxRetries" />
/// </param>
/// <param name="MaxRetries">Most reads tried again of a track when <paramref name="Retries" /> is left to Aaru</param>
public sealed record FloppyDumpOptions(
    byte            Unit,
    ushort          FirstTrack,
    ushort          LastTrack,
    byte            Heads,
    ushort          Revolutions,
    ushort          Tries,
    bool            FindLastTrack    = false,
    bool            DecodeBitstreams = false,
    bool              DecodeSectors    = false,
    RecoveryOptions   Recovery         = null,
    FloppyStepping    Step             = FloppyStepping.Auto,
    FloppyDensityLine Density          = FloppyDensityLine.Auto,
    FloppyFluxPacking Packing          = FloppyFluxPacking.Auto,
    ushort?           Retries          = null,
    ushort            MaxRetries       = 5);

partial class Dump
{
    /// <summary>
    ///     Dumps a floppy disk as flux: every track of every head, the revolutions asked for, from index pulse to index
    ///     pulse. Nothing is written to the disk.
    /// </summary>
    void Floppy()
    {
        if(_outputPlugin is not IWritableFluxImage output)
        {
            StoppingErrorMessage?.Invoke(UI.Decode_output_cannot_hold_flux);

            return;
        }

        // Only AaruFormat holds the flux with bitstreams and sectors: any other would need more images
        if(FloppyDecodeAsked && _outputPlugin is not AaruFormat)
        {
            StoppingErrorMessage?.Invoke(UI.Dump_decode_needs_AaruFormat_WithMarkup);

            return;
        }

        if(_board.GetSampleFrequency(out uint sampleFrequency) != ErrorNumber.NoError)
        {
            StoppingErrorMessage?.Invoke(string.Format(Localization.Core.Error_0_reading_track_1_of_head_2_WithMarkup,
                                                       ErrorNumber.InOutError, _floppy.FirstTrack, 0));

            return;
        }

        _packable = _board.HasPackedEncoding();

        if(_floppy.Packing == FloppyFluxPacking.On && !_packable)
        {
            StoppingErrorMessage?.Invoke(Localization.Core.Device_has_no_packed_flux_encoding_WithMarkup);

            return;
        }

        // Picoseconds per sample tick, as images keep it
        ulong resolution = (ulong)Math.Round(1e12 / sampleFrequency);
        _sampleClock = sampleFrequency;

        _board.SetBusType(BusType.IbmPc, out _);
        _board.Select(_floppy.Unit, out _);

        // A drive steps its head to track 0 and says so
        if(_board.Seek(0, out Ack track0) != ErrorNumber.NoError || track0 != Ack.Okay)
        {
            StoppingErrorMessage?.Invoke(string.Format(Localization.Core.No_drive_answers_as_drive_0_WithMarkup,
                                                       _floppy.Unit));
            Stop();

            return;
        }

        _board.Motor(_floppy.Unit, true, out _);

        LoadFloppyResume();
        bool resuming = ResumingFloppy;

        // A resume file whose image is not there, as a set of stream files whose writer was never closed, which writes
        // them only then: the tracks it says were dumped are not in any image, and are read again
        if(!resuming)
        {
            _floppyDumped.Clear();
            _floppyFailedBefore.Clear();
        }

        StartFloppyDecode();

        // What the disk is, before anything is written; a resumed dump reads it as it was read before
        if(resuming ? !ResumeProbe(resolution) : !ProbeDisk(resolution))
        {
            Stop();

            return;
        }

        SetFloppyResumeParameters();

        if(resuming
               ? !OpenFloppyResumedImage(output)
               : !_outputPlugin.Create(_outputPath, MediaType.Unknown, _formatOptions, 0, 0, 0, 512))
        {
            StoppingErrorMessage?.Invoke(Localization.Core.Error_creating_output_image_not_continuing);
            StoppingErrorMessage?.Invoke(_outputPlugin.ErrorMessage);
            Stop();

            return;
        }

        TimeSpan probing = _totalStopwatch.Elapsed;
        _dumpStopwatch.Restart();

        // A drive behind a board can not say what it is: only the user can
        if(string.IsNullOrEmpty(_drive.Manufacturer) || string.IsNullOrEmpty(_drive.Model) ||
           string.IsNullOrEmpty(_drive.Serial)       || _drive.Type == FloppyDriveType.Unknown)
            UpdateStatus?.Invoke(Localization.Core.Drive_not_described_consider_describing_it_WithMarkup);

        // Double stepped, found or asked for: every other physical track from the first, as the tracks between hold
        // nothing a 40-track drive could have written
        int step   = _doubleStepped ? 2 : 1;
        int tracks = ((_floppy.LastTrack - _floppy.FirstTrack) / step + 1) * _heads;
        int done   = 0;

        InitProgress?.Invoke();

        for(int track = _floppy.FirstTrack; track <= _floppy.LastTrack && !_aborted; track += step)
        {
            if(!DumpTrack(output, (ushort)track, resolution, ref done, tracks)) break;
        }

        if(_floppy.FindLastTrack && !_aborted) DumpExtraTracks(output, resolution, ref done, ref tracks);

        if(!_aborted) RetryFloppyFailed(output, resolution, ref done, ref tracks);

        EndProgress?.Invoke();
        _dumpStopwatch.Stop();

        Stop();

        // The tracks were decoded while they were dumped: what was decoded is written into the same image, which keeps
        // the flux whatever happens. A dump stopped keeps only its flux.
        ulong userSectors = 0;

        if(_floppyDecode is not null && !_aborted) userSectors = WriteFloppyDecoded();

        SetFloppyMetadata(userSectors);

        // Decoding gives the media type with everything else
        if(!FloppyDecodeAsked) SetFloppyMediaType();

        UpdateStatus?.Invoke(Localization.Core.Closing_output_file);
        _imageCloseStopwatch.Restart();
        bool closed = _outputPlugin.Close();
        _imageCloseStopwatch.Stop();

        RemoveCopiedForward(closed);

        WriteFloppyDiscView();

        // Decoding goes on while the dump does: its time is from the first track beginning to the last ending, and the
        // writing of what it made
        TimeSpan decodingTime = _floppyDecode is { } decode ? decode.DecodingTime + decode.WritingTime : TimeSpan.Zero;

        ReportFloppyDump(probing, decodingTime);
    }

    /// <summary>Tracks dumped that hold nothing recorded</summary>
    int _unformattedTracks;

    /// <summary>
    ///     Sectors of the tracks dumped: read right, seen, weak, not read, and longer than their track or written over,
    ///     as the sectors 2M and 2MGUI write longer than their track on purpose
    /// </summary>
    (int read, int seen, int weak, int unread, int longer) _sectorsDumped;

    /// <summary>Tells how the dump went, as the other dumpers do: its times, the tracks and the sectors</summary>
    void ReportFloppyDump(TimeSpan probing, TimeSpan decoding)
    {
        UpdateStatus?.Invoke(string.Format(_aborted
                                               ? Localization.Core.Dump_aborted_after_0
                                               : Localization.Core.Dump_finished_in_0,
                                           _dumpStopwatch.Elapsed.Humanize(minUnit: TimeUnit.Second)));

        UpdateStatus?.Invoke(string.Format(Localization.Core.Closed_in_0,
                                           _imageCloseStopwatch.Elapsed.Humanize(minUnit: TimeUnit.Second)));

        if(decoding > TimeSpan.Zero)
        {
            UpdateStatus?.Invoke(string.Format(Localization.Core.Decoded_in_0_WithMarkup,
                                               decoding.Humanize(minUnit: TimeUnit.Second)));
        }

        UpdateStatus?.Invoke(string.Format(Localization.Core.Floppy_0_tracks_dumped_1_unformatted_2_not_read_WithMarkup,
                                           _dumpedTracks.Count, _unformattedTracks, _floppyFailed.Count));

        // Sectors longer than their track, as 2M and 2MGUI write on purpose, are told apart from those not read
        string sectorsLine = _sectorsDumped.longer > 0
                                 ? Localization.Core.Floppy_sectors_0_of_1_read_2_longer_3_weak_4_not_read_WithMarkup
                                 : Localization.Core.Floppy_sectors_0_of_1_read_2_weak_3_not_read_WithMarkup;

        UpdateStatus?.Invoke(_sectorsDumped.longer > 0
                                 ? string.Format(sectorsLine, _sectorsDumped.read, _sectorsDumped.seen,
                                                 _sectorsDumped.longer, _sectorsDumped.weak, _sectorsDumped.unread)
                                 : string.Format(sectorsLine, _sectorsDumped.read, _sectorsDumped.seen,
                                                 _sectorsDumped.weak, _sectorsDumped.unread));

        UpdateStatus?.Invoke(string.Format(Localization.Core.Took_0_1_probing_2_dumping_3_closing_4_decoding_WithMarkup,
                                           _totalStopwatch.Elapsed.Humanize(minUnit: TimeUnit.Second),
                                           probing.Humanize(minUnit: TimeUnit.Second),
                                           _dumpStopwatch.Elapsed.Humanize(minUnit: TimeUnit.Second),
                                           _imageCloseStopwatch.Elapsed.Humanize(minUnit: TimeUnit.Second),
                                           decoding.Humanize(minUnit: TimeUnit.Second)));
    }

    /// <summary>Sector layouts of the tracks written, decoded as they are dumped, for the media type</summary>
    readonly List<Task<FloppyTrack>> _layoutTracks = [];

    /// <summary>
    ///     Decodes a track just dumped, in the background, for its sectors' layout: the media type is known by them.
    ///     Nothing decoded is written, and only an AaruFormat image records the media type of a flux dump.
    /// </summary>
    void LayoutTrack(uint head, ushort track, ulong resolution, List<(byte[] index, byte[] data)> captures)
    {
        if(FloppyDecodeAsked || _outputPlugin is not AaruFormat) return;

        _layoutTracks.Add(Task.Run(() =>
        {
            List<Revolution> revolutions = [];

            foreach((byte[] index, byte[] data) in captures) revolutions.AddRange(Revolutions(resolution, index, data));

            TrackRecoveryResult result = TrackRecovery.Recover(revolutions,
                                                               FloppyDecoders.All(),
                                                               new RecoveryOptions
                                                               {
                                                                   ParallelRevolutions = false
                                                               });

            return FloppyTrackBuilder.Build(result, head, track, 0, revolutions);
        }));
    }

    /// <summary>
    ///     Sets the media type of an AaruFormat flux dump, from the sectors decoded of its tracks and the size of the
    ///     drive, once dumped: it is not known before
    /// </summary>
    void SetFloppyMediaType()
    {
        if(_outputPlugin is not AaruFormat aaruFormat || _layoutTracks.Count == 0) return;

        FloppyLayout layout = new();

        foreach(Task<FloppyTrack> task in _layoutTracks)
        {
            FloppyTrack floppy;

            try
            {
                floppy = task.Result;
            }
            catch(AggregateException ex)
            {
                AaruLogging.Exception(ex.InnerException ?? ex, Localization.Core.Error_0, ex.Message);

                continue;
            }

            if(floppy is null) continue;

            layout.AddTrack(floppy.Info);

            foreach(FloppySectorInfo sector in floppy.Sectors)
            {
                layout.AddSector(floppy.Info.Head, floppy.Info.Track, floppy.Info.SubTrack, sector,
                                 floppy.Data.AsSpan((int)sector.Offset, (int)sector.Length).ToArray());
            }
        }

        layout.Complete();

        IEnumerable<FloppyTrack> decoded = _layoutTracks.Where(static t => t.IsCompletedSuccessfully)
                                                        .Select(static t => t.Result);

        MediaType mediaType = layout.GuessMediaType(_drive.Type, Image.FloppyPlatformHint.Of(layout, decoded));

        if(mediaType == MediaType.Unknown) return;

        UpdateStatus?.Invoke(string.Format(Localization.Core.Media_identified_as_0, mediaType.Humanize()));

        if(!aaruFormat.SetMediaType(mediaType))
            ErrorMessage?.Invoke(string.Format(UI.Error_0_setting_metadata, aaruFormat.ErrorMessage));
    }

    /// <summary>Tracks written to the image, as head, cylinder and subtrack</summary>
    readonly List<(uint head, ushort cylinder, byte subTrack)> _dumpedTracks = [];

    /// <summary>
    ///     Records the drive the floppy was read by, as the user described it, with the tracks it read and this program
    ///     as the software that read them
    /// </summary>
    /// <param name="userSectors">User sectors decoded into the image, 0 if none</param>
    void SetFloppyMetadata(ulong userSectors)
    {
        CommonTypes.Structs.ImageInfo info = new()
        {
            Application        = "Aaru",
            ApplicationVersion = Version.GetInformationalVersion(),
            DriveManufacturer  = _drive.Manufacturer,
            DriveModel         = _drive.Model,
            DriveSerialNumber  = _drive.Serial
        };

        if(!_outputPlugin.SetImageInfo(info))
            ErrorMessage?.Invoke(string.Format(UI.Error_0_setting_metadata, _outputPlugin.ErrorMessage));

        DumpHardware current = new()
        {
                Manufacturer = _drive.Manufacturer,
                Model        = _drive.Model,
                Serial       = _drive.Serial,
                DriveType    = _drive.Type == FloppyDriveType.Unknown ? null : _drive.Type,
                Tracks       = TrackExtent.FromTracks(_dumpedTracks),
                SampleClock  = _sampleClock > 0 ? _sampleClock : null,
                Software = new Software
                {
                    Name            = "Aaru",
                    Version         = Version.GetInformationalVersion(),
                    OperatingSystem = DetectOS.GetRealPlatformID().ToString()
                }
        };

        // Each dump try is an entry, with the tracks it read
        List<DumpHardware> hardware = FloppyResumed is null ? [] : [.._resume.Tries];
        hardware.Add(current);

        if(FloppyResumed is not null && _dumpedTracks.Count > 0)
        {
            _resume.Tries.Add(current);
            WriteResumeFile();
        }

        SetFloppyMeasurements(hardware);

        SetDecodedExtents(hardware, userSectors);

        // As the other dumpers: formats that keep no dump hardware refuse it
        _outputPlugin.SetDumpHardware(hardware);
    }

    /// <summary>
    ///     Records how each track read (plan R48), with the dump hardware, in the image's metadata where the format
    ///     keeps it, and in the metadata sidecar next to it. A resumed dump keeps the tracks the sidecar has of the
    ///     dump tries before.
    /// </summary>
    void SetFloppyMeasurements(List<DumpHardware> hardware)
    {
        string sidecarPath = _outputPrefix + ".metadata.json";

        SortedDictionary<(uint head, ushort track), BlockFloppyTrack> tracks = new(_measured);

        if(FloppyResumed is not null && System.IO.File.Exists(sidecarPath))
        {
            try
            {
                using FileStream read = System.IO.File.OpenRead(sidecarPath);

                var before = (MetadataJson)JsonSerializer.Deserialize(read, typeof(MetadataJson),
                                                                     MetadataJsonContext.Default);

                foreach(BlockFloppyTrack track in before?.AaruMetadata?.BlockMedias?.FirstOrDefault()?.FloppyTracks ??
                                                  [])
                    tracks.TryAdd((track.Head, (ushort)track.Cylinder), track);
            }
            catch(Exception ex)
            {
                AaruLogging.Exception(ex, Localization.Core.Error_0, ex.Message);
            }
        }

        if(tracks.Count == 0) return;

        Metadata metadata = new()
        {
            BlockMedias =
            [
                new BlockMedia
                {
                    FloppyTracks = tracks.Values.ToList(),
                    DumpHardware = hardware
                }
            ]
        };

        // Formats that keep no metadata refuse it: the sidecar has it
        _outputPlugin.SetMetadata(metadata);

        try
        {
            using FileStream write = new(sidecarPath, FileMode.Create);

            JsonSerializer.Serialize(write, new MetadataJson
            {
                AaruMetadata = metadata
            }, typeof(MetadataJson), MetadataJsonContext.Default);
        }
        catch(Exception ex)
        {
            AaruLogging.Exception(ex, Localization.Core.Error_0, ex.Message);
        }
    }

    /// <summary>Most physical tracks there can be: the board steps to 255 at most</summary>
    const ushort MAX_TRACK = 255;

    /// <summary>Most revolutions a read of a track captures, as `media dump` takes them</summary>
    const ushort MAX_REVOLUTIONS = 50;

    /// <summary>Dumps every head of a track, but those dumped already or retried later</summary>
    /// <returns><c>false</c> if the head could not be moved there</returns>
    bool DumpTrack(IWritableFluxImage output, ushort track, ulong resolution, ref int done, int tracks)
    {
        // Dumped before, or not read before and retried once the others are
        bool Skipped(byte head) => _floppyDumped.Contains((head, track, 0)) ||
                                   _floppyFailedBefore.Contains((head, track, 0));

        if(Enumerable.Range(0, _heads).All(h => Skipped((byte)h)))
        {
            done += _heads;

            return true;
        }

        if(_board.Seek((byte)track, out Ack seek) != ErrorNumber.NoError || seek != Ack.Okay)
        {
            ErrorMessage?.Invoke(string.Format(Localization.Core.Error_0_reading_track_1_of_head_2_WithMarkup, seek,
                                               track, 0));

            return false;
        }

        for(byte head = 0; head < _heads && !_aborted; head++)
        {
            if(Skipped(head))
            {
                done++;

                continue;
            }

            DumpHead(output, track, head, resolution, ref done, tracks);
        }

        return !_headStopped;
    }

    /// <summary>Whether the drive's head was found to go no further: the tracks after its last read the same</summary>
    bool _headStopped;

    /// <summary>
    ///     Cylinders the IDs of the last track of head 0 said, and how many tracks in a row said the same
    /// </summary>
    (int[] cylinders, int repeats) _lastCylinders = ([], 0);

    /// <summary>Tracks from which a head that goes no further is told: a 40-track drive stops past its 40th</summary>
    const ushort HEAD_STOP_FROM = 40;

    /// <summary>
    ///     Tells a drive whose head goes no further, as a 40-track one stepped past its last track (plan R46): the
    ///     tracks after it read the same cylinders as it does. Two in a row are needed, as a disk may repeat a track's
    ///     IDs on the next; then the dump stops, rather than step the head against its stop for the rest of the disk.
    /// </summary>
    void HeadStops(ushort track, int[] cylinders)
    {
        bool same = cylinders.Length > 0 && cylinders.SequenceEqual(_lastCylinders.cylinders);

        _lastCylinders = (cylinders, same ? _lastCylinders.repeats + 1 : 0);

        if(track < HEAD_STOP_FROM || _lastCylinders.repeats < 2) return;

        int step = _doubleStepped ? 2 : 1;
        _headStopped = true;

        UpdateStatus?.Invoke(string.Format(Localization.Core.Floppy_head_stops_at_track_0_WithMarkup,
                                           track - _lastCylinders.repeats * step));
    }

    /// <summary>
    ///     Dumps one head of the track the head is on, and records it in the resume file, read or not; its reads have
    ///     a progress bar of their own
    /// </summary>
    void DumpHead(IWritableFluxImage output, ushort track, byte head, ulong resolution, ref int done, int tracks)
    {
        UpdateProgress?.Invoke(string.Format(Localization.Core.Reading_track_0_of_head_1_WithMarkup, track, head),
                               done++,
                               tracks);

        InitProgress2?.Invoke();

        try
        {
            ReadHead(output, track, head, resolution);
        }
        finally
        {
            // Reads after it, as the probe's, have no bar to follow
            _readRevolutions = 0;
            EndProgress2?.Invoke();
        }
    }

    /// <summary>Most times a track is read: once, and as many tries as asked for, or Aaru's most</summary>
    int MostReads => 1 + (_floppy.Retries ?? _floppy.MaxRetries);

    /// <summary>Which read of the track is being made: 1 for the first, more for retries</summary>
    int _readNumber;

    /// <summary>Revolutions the read being made asks for; 0 when no track is being dumped</summary>
    ushort _readRevolutions;

    /// <summary>Tells a read of the track is starting: whether a retry, of how many, and its revolutions</summary>
    void ReadStarting(int read, ushort revolutions)
    {
        _readNumber      = read;
        _readRevolutions = revolutions;

        RevolutionsRead(0);
    }

    /// <summary>Tells how many revolutions of the read being made have come</summary>
    void RevolutionsRead(int done)
    {
        done = Math.Clamp(done, 0, _readRevolutions);

        int current = Math.Min(done + 1, (int)_readRevolutions);

        string text = _readNumber <= 1
                          ? string.Format(Localization.Core.Floppy_revolution_0_of_1_WithMarkup, current,
                                          _readRevolutions)
                          : string.Format(Localization.Core.Floppy_retry_0_of_1_revolution_2_of_3_WithMarkup,
                                          _readNumber - 1, MostReads - 1, current, _readRevolutions);

        UpdateProgress2?.Invoke(text, done, _readRevolutions);
    }

    /// <summary>
    ///     An index pulse of the read being made came: the first starts the first revolution, each after ends one
    /// </summary>
    void PulseCame(int pulses)
    {
        // Only the reads of a track being dumped have a bar
        if(_readRevolutions == 0) return;

        RevolutionsRead(pulses - 1);
    }

    /// <summary>Reads one head of the track the head is on, again while sectors are not read</summary>
    void ReadHead(IWritableFluxImage output, ushort track, byte head, ulong resolution)
    {
        _board.Head(head, out _);

        ReadStarting(1, _floppy.Revolutions);

        int? captured = ReadTrack(track, head, out byte[] index, out byte[] data);

        if(captured is null)
        {
            if(_aborted) return;

            // Unformatted: not read, as nothing could be, but not failed either, as no retry reads more
            if(_overrun)
            {
                UpdateStatus?.Invoke(string.Format(Localization.Core.Track_0_of_head_1_transitions_too_close_WithMarkup,
                                                   track, head));

                return;
            }

            FloppyTrackTried(head, track, false);

            return;
        }

        if(captured == 0) return;

        if(!WriteCapture(output, resolution, index, data, head, track, 0)) return;

        List<(byte[] index, byte[] data)> captures = [(index, data)];

        (int unread, int seen, int[] cylinders) = RetryTrack(output, resolution, head, track, captures);

        if(_aborted) return;

        if(head == 0) HeadStops(track, cylinders);

        // Tracks that read well, then one that does not (plan R45)
        if(unread > 0 && seen > 0 && _readingWell)
        {
            _failingStarts++;

            if(_failingStarts == 1)
                (unread, seen) = ProbeDensityAgain(output, resolution, head, track, captures);
            else if(!_askedAboutClogging) AskAboutClogging(track, head);
        }

        if(seen > 0) _readingWell = unread == 0;

        if(_aborted) return;

        ReportTrack(track, head, resolution, captures);
        _dumpedTracks.Add((head, track, 0));
        LayoutTrack(head, track, resolution, captures);
        DecodeFloppyTrack(head, track, resolution, captures);
        TrackDumped?.Invoke(head, track, resolution, captures);
        FloppyTrackTried(head, track, true);
    }

    /// <summary>Writes a capture of a track; a write that fails stops the dump</summary>
    bool WriteCapture(IWritableFluxImage output, ulong resolution, byte[] index, byte[] data, byte head,
                      ushort track, uint capture)
    {
        ErrorNumber written = output.WriteFluxCapture(resolution, resolution, index, data, head, track, 0, capture);

        if(written == ErrorNumber.NoError) return true;

        string message = Localization.Core.Error_0_writing_flux_of_track_1_of_head_2_WithMarkup;

        StoppingErrorMessage?.Invoke(string.Format(message, output.ErrorMessage ?? written.ToString(), track, head));
        _aborted     = true;
        _abortReason = AbortReason.FatalError;

        return false;
    }

    /// <summary>
    ///     Sectors the tracks before on each head held, read right or not, and the bytes they hold: what a track may
    ///     lack
    /// </summary>
    readonly Dictionary<byte, (int sectors, long bytes)> _fieldsBefore = [];

    /// <summary>
    ///     Reads a track again while sectors of it are not read right, or it lacks sectors the track before on its head
    ///     had (plan R44): with twice the revolutions, then after seeking away and back, from either side in turn, so
    ///     the head comes to the track from elsewhere. Every read is kept, as another capture of the track, and the
    ///     sectors are judged on all of them at once, as decoding later reads them. Weak sectors are not read again:
    ///     no read is more right than another. As many tries as asked for, or, left to Aaru, until two in a row read
    ///     nothing more, at most the most retry passes.
    /// </summary>
    (int unread, int seen, int[] cylinders) RetryTrack(IWritableFluxImage output, ulong resolution, byte head,
                                                       ushort track, List<(byte[] index, byte[] data)> captures)
    {
        List<Revolution> revolutions = [];

        foreach((byte[] index, byte[] data) in captures) revolutions.AddRange(Revolutions(resolution, index, data));

        int estimated = revolutions.Count(static r => r.IndexEstimated);

        if(estimated > 0)
        {
            string missed = Localization.Core.Track_0_of_head_1_missed_index_pulses_2_revolutions_estimated_WithMarkup;

            UpdateStatus?.Invoke(string.Format(missed, track, head, estimated));
        }

        (int missing, int seen, long seenBytes, bool recorded, int[] cylinders, TrackRecoveryResult judged) =
            Judge(revolutions);

        (int sectors, long bytes) fieldsBefore = _fieldsBefore.GetValueOrDefault(head);
        int                       lacking      = Lacking(fieldsBefore, seen, seenBytes, recorded);
        int unread       = missing + lacking;
        int tries        = _floppy.Retries ?? _floppy.MaxRetries;
        int fruitless    = 0;
        int tried        = 0;

        for(int attempt = 1; unread > 0 && attempt <= tries && !_aborted; attempt++)
        {
            if(_floppy.Retries is null && fruitless >= 2) break;

            string retrying = Localization.Core.Track_0_of_head_1_2_sectors_not_read_reading_again_3_WithMarkup;

            UpdateStatus?.Invoke(string.Format(retrying, track, head, unread, attempt));

            ushort asked = _floppy.Revolutions;

            // Odd tries read more revolutions; even ones come back to the track from another one first
            if(attempt % 2 == 1)
                asked = (ushort)Math.Min(_floppy.Revolutions * 2, MAX_REVOLUTIONS);
            else
                SeekAwayAndBack(track, head, attempt / 2 % 2 == 1);

            ReadStarting(attempt + 1, asked);

            if(ReadTrack(track, head, out byte[] index, out byte[] data, asked) is not > 0) continue;

            tried++;

            if(!WriteCapture(output, resolution, index, data, head, track, (uint)captures.Count))
                return (unread, seen, cylinders);

            captures.Add((index, data));
            revolutions.AddRange(Revolutions(resolution, index, data));

            (missing, seen, seenBytes, recorded, cylinders, judged) = Judge(revolutions);

            int now = missing + Lacking(fieldsBefore, seen, seenBytes, recorded);

            fruitless = now < unread ? 0 : fruitless + 1;
            unread    = now;
        }

        if(tried > 0)
        {
            string read    = Localization.Core.Track_0_of_head_1_read_after_2_more_reads_WithMarkup;
            string notRead = Localization.Core.Track_0_of_head_1_2_sectors_still_not_read_after_3_more_reads_WithMarkup;

            UpdateStatus?.Invoke(unread == 0
                                     ? string.Format(read,    track, head, tried)
                                     : string.Format(notRead, track, head, unread, tried));
        }

        if(seen > 0) _fieldsBefore[head] = (seen, seenBytes);

        Measure(head, track, captures.Count, judged);

        return (unread, seen, cylinders);
    }

    /// <summary>Frequency the board samples flux at, in hertz</summary>
    uint _sampleClock;

    /// <summary>Why the density line is at its level</summary>
    DensityReason _densityReason;

    /// <summary>How each track read, by head and track: its measurements for the metadata (plan R48)</summary>
    readonly SortedDictionary<(uint head, ushort track), BlockFloppyTrack> _measured = [];

    /// <summary>
    ///     Records what a track's reads measured: rotation, cell time, signal, encoding, density line, decoder
    /// </summary>
    void Measure(byte head, ushort track, int captures, TrackRecoveryResult result)
    {
        _lastJudged = result;
        Type decoder = result.Decoder?.GetType();

        _measured[(head, track)] = new BlockFloppyTrack
        {
            Head          = head,
            Cylinder      = track,
            SubTrack      = 0,
            Captures      = (uint)captures,
            Rpm           = result.Statistics.Rpm > 0 ? Math.Round(result.Statistics.Rpm, 2) : null,
            CellTime      = result.CellTime > 0 ? (ulong)Math.Round(result.CellTime * 1000) : null,
            SignalQuality = Math.Round(result.Statistics.BandFit, 4),
            Encoding = result.Decoder?.Encodings.FirstOrDefault().ToString() ?? result.Statistics.Family.ToString(),
            DensityLine    = _densityHigh ? nameof(FloppyDensityLine.High) : nameof(FloppyDensityLine.Low),
            DensityReason  = _densityReason.ToString(),
            Decoder        = decoder?.Name,
            DecoderVersion = decoder?.Assembly.GetName().Version?.ToString()
        };
    }

    /// <summary>What the reads of the last track measured recovered, judged on all of them</summary>
    TrackRecoveryResult _lastJudged;

    /// <summary>Tells how a track dumped read, in plain words (plan §4.3)</summary>
    void ReportTrack(ushort track, byte head, ulong resolution, List<(byte[] index, byte[] data)> captures)
    {
        if(_lastJudged is null) return;

        List<Revolution> revolutions = [];

        foreach((byte[] index, byte[] data) in captures) revolutions.AddRange(Revolutions(resolution, index, data));

        foreach(string line in FloppyTrackLine.Lines(track, head, _lastJudged, revolutions, captures.Count))
            UpdateStatus?.Invoke(line);

        if(_lastJudged.Signal.Content == TrackContent.NoRecordedData) _unformattedTracks++;

        FloppyTrackLine.TrackSectors sectors = FloppyTrackLine.Count(_lastJudged);

        _sectorsDumped = (_sectorsDumped.read   + sectors.Read.Count, _sectorsDumped.seen + sectors.Seen,
                          _sectorsDumped.weak   + sectors.Weak.Count,
                          _sectorsDumped.unread + sectors.Unread.Length,
                          _sectorsDumped.longer + sectors.Overwritten.Except(sectors.Weak).Count());

        _lastJudged = null;
    }

    /// <summary>Whether the last track with sectors read every one of them right</summary>
    bool _readingWell;

    /// <summary>Times tracks that read well were followed by one that did not</summary>
    int _failingStarts;

    /// <summary>Whether the user was asked about a clogging head: once a dump, user 2026-12-14</summary>
    bool _askedAboutClogging;

    /// <summary>
    ///     Probes the density line again on a track that reads worse than those before it, for disks that change
    ///     density (plan R45): read at both levels, as the probe does, and if the other level is better the dump goes
    ///     on at it and the track is read again there, that read kept too. A level asked for is not probed.
    /// </summary>
    /// <returns>The track's sectors not read, and seen, after it</returns>
    (int unread, int seen) ProbeDensityAgain(IWritableFluxImage output, ulong resolution, byte head, ushort track,
                                             List<(byte[] index, byte[] data)> captures)
    {
        List<Revolution> revolutions = [];

        foreach((byte[] index, byte[] data) in captures) revolutions.AddRange(Revolutions(resolution, index, data));

        (int missing, int seen, long seenBytes, bool recorded, _, _) = Judge(revolutions);
        int unread = missing + Lacking(_fieldsBefore.GetValueOrDefault(head), seen, seenBytes, recorded);

        if(_floppy.Density != FloppyDensityLine.Auto) return (unread, seen);

        string worse = Localization.Core.Track_0_of_head_1_reads_worse_density_probed_again_WithMarkup;

        UpdateStatus?.Invoke(string.Format(worse, track, head));

        List<TrackSample> low  = [];
        List<TrackSample> high = [];

        foreach(bool level in new[] { false, true })
        {
            _board.SetPin(Pins.DENSITY, level, out _);

            if(Sample(track, head, level, resolution, out _, out _) is { } sample) (level ? high : low).Add(sample);
        }

        bool densityHigh = low.Count > 0 && high.Count > 0 ? DensityProbe.Choose(low, high).High : _densityHigh;

        _board.SetPin(Pins.DENSITY, densityHigh, out _);
        _board.Seek((byte)track, out _);
        _board.Head(head, out _);

        string line = densityHigh ? Localization.Core.Density_high : Localization.Core.Density_low;

        if(densityHigh == _densityHigh)
        {
            UpdateStatus?.Invoke(string.Format(Localization.Core.Density_line_stays_0_WithMarkup, line));

            return (unread, seen);
        }

        _densityHigh   = densityHigh;
        _densityReason = DensityReason.ProbedAgain;
        SetFloppyResumeDensity(densityHigh);
        UpdateStatus?.Invoke(string.Format(Localization.Core.Density_line_now_0_track_read_again_WithMarkup, line));

        if(ReadTrack(track, head, out byte[] again, out byte[] againData) is not > 0) return (unread, seen);

        if(!WriteCapture(output, resolution, again, againData, head, track, (uint)captures.Count))
            return (unread, seen);

        captures.Add((again, againData));
        revolutions.AddRange(Revolutions(resolution, again, againData));

        TrackRecoveryResult judged;
        (missing, seen, seenBytes, recorded, _, judged) = Judge(revolutions);
        Measure(head, track, captures.Count, judged);

        return (missing + Lacking(_fieldsBefore.GetValueOrDefault(head), seen, seenBytes, recorded), seen);
    }

    /// <summary>
    ///     Tracks that read well failing a second time: the drive's head may be clogging with oxide the disk sheds,
    ///     and a clogged head can damage the disk beyond repair. The user is told and asked whether to stop to clean
    ///     it; the dump can be resumed after. With nobody to ask, the dump stops, unless forced. Asked once a dump
    ///     (user).
    /// </summary>
    void AskAboutClogging(ushort track, byte head)
    {
        _askedAboutClogging = true;

        ErrorMessage?.Invoke(string.Format(Localization.Core.Floppy_head_may_be_clogging_WithMarkup, track, head));

        bool? stop = Question?.Invoke(Localization.Core.Floppy_stop_to_clean_head_Q);

        if(stop is null)
        {
            if(_force) return;

            UpdateStatus?.Invoke(Localization.Core.Floppy_head_clogging_nobody_to_ask_WithMarkup);
            stop = true;
        }

        if(stop != true) return;

        UpdateStatus?.Invoke(Localization.Core.Floppy_dump_stopped_to_clean_head_WithMarkup);
        _aborted     = true;
        _abortReason = AbortReason.User;
    }

    /// <summary>
    ///     Sectors a track lacks of those the track before on its head had: none if nothing is recorded on it, or no
    ///     sector at all is, as an unformatted track or one of another format, which no read again makes better; and
    ///     none if its sectors hold as many bytes as those before, as XDF's few big sectors after a track of many small
    ///     ones
    /// </summary>
    /// <param name="before">Sectors the track before on the head held, and their bytes</param>
    /// <param name="seen">Sectors seen on this track</param>
    /// <param name="seenBytes">Bytes the sectors seen on this track hold</param>
    /// <param name="recorded">If anything is recorded on the track</param>
    /// <returns>Sectors the track lacks</returns>
    internal static int Lacking((int sectors, long bytes) before, int seen, long seenBytes, bool recorded) =>
        recorded && seen > 0 && seenBytes < before.bytes ? Math.Max(0, before.sectors - seen) : 0;

    /// <summary>Bytes the sectors of some field addresses, cylinder/head/sector/size code, hold</summary>
    /// <param name="addresses">The addresses</param>
    /// <returns>Their bytes</returns>
    internal static long Bytes(IEnumerable<string> addresses) =>
        addresses.Sum(static a => int.TryParse(a[(a.LastIndexOf('/') + 1)..], out int code)
                                      ? 128L << Math.Clamp(code, 0, 8)
                                      : 0L);

    /// <summary>The revolutions of a capture</summary>
    static List<Revolution> Revolutions(ulong resolution, byte[] index, byte[] data) =>
        FluxTrack.Revolutions(resolution, FluxCodec.Decode(data), resolution, FluxCodec.Decode(index));

    /// <summary>
    ///     How a track's revolutions read, quickly, as the probe reads tracks: sectors whose ID read right but whose
    ///     data did not, weak ones aside; sectors seen; whether anything is recorded on it; and the cylinders its IDs
    ///     say
    /// </summary>
    static (int missing, int seen, long seenBytes, bool recorded, int[] cylinders, TrackRecoveryResult result)
        Judge(List<Revolution> revolutions)
    {
        TrackRecoveryResult result = TrackRecovery.Recover(revolutions,
                                                           FloppyDecoders.All(),
                                                           new RecoveryOptions
                                                           {
                                                               SequenceDetection = false
                                                           });

        // Keys are cylinder/head/sector/size#copy: a sector is its address, read right if any copy of it was
        static string Address(string key) => key[..key.LastIndexOf('#')];

        HashSet<string> read = result.Fields.Keys.Select(Address).ToHashSet();
        HashSet<string> weak = result.Weak.Keys.Select(Address).ToHashSet();

        int missing = result.Failed.Select(Address)
                            .Where(a => !read.Contains(a) && !weak.Contains(a))
                            .Distinct()
                            .Count();

        string[] addresses = result.Fields.Keys.Concat(result.Failed)
                                   .Concat(result.Overwritten)
                                   .Concat(result.Weak.Keys)
                                   .Select(Address)
                                   .Distinct()
                                   .ToArray();

        int seen = addresses.Length;

        // Cylinders the IDs read right say the track is on
        int[] cylinders = result.Fields.Keys.Concat(result.Failed)
                                .Concat(result.Overwritten)
                                .Concat(result.Weak.Keys)
                                .Select(static k => int.TryParse(k[..k.IndexOf('/')], out int c) ? c : -1)
                                .Where(static c => c >= 0)
                                .Distinct()
                                .Order()
                                .ToArray();

        return (missing, seen, Bytes(addresses), result.Signal.Content != TrackContent.NoRecordedData, cylinders,
                result);
    }

    /// <summary>
    ///     Seeks two tracks away, above or below, and back, so the head comes to the track from elsewhere
    /// </summary>
    void SeekAwayAndBack(ushort track, byte head, bool above)
    {
        int away = above ? track + 2 : track - 2;

        if(away < 0) away = track + 2;

        if(away > MAX_TRACK) away = track - 2;

        _board.Seek((byte)away, out _);
        _board.Seek((byte)track, out _);
        _board.Head(head, out _);
    }

    /// <summary>
    ///     Dumps the tracks past the last asked for while each holds sectors whose IDs differ from the track before's.
    ///     A real drive's head stops at its last track: stepped past it, it reads the same track again, the IDs repeat,
    ///     and the dump stops there after one step against the stop, as drives take when they recalibrate. Tracks
    ///     past the last with nothing a decoder reads, or nothing recorded, end it too: use the last track option to
    ///     dump them.
    /// </summary>
    void DumpExtraTracks(IWritableFluxImage output, ulong resolution, ref int done, ref int tracks)
    {
        int step = _doubleStepped ? 2 : 1;

        // The last track dumped, on the step from the first: double stepped, the last asked for may be between two
        var last = (ushort)(_floppy.FirstTrack + (_floppy.LastTrack - _floppy.FirstTrack) / step * step);

        Sample(last, 0, _densityHigh, resolution, out _, out int[] previous);

        for(int next = last + step; next <= MAX_TRACK && !_aborted; next += step)
        {
            var track = (ushort)next;

            if(Sample(track, 0, _densityHigh, resolution, out _, out int[] cylinders) is null) break;

            if(cylinders.Length == 0 || cylinders.Order().SequenceEqual(previous.Order())) break;

            tracks += _heads;

            if(!DumpTrack(output, track, resolution, ref done, tracks)) break;

            last     = track;
            previous = cylinders;
        }

        if(last > _floppy.LastTrack)
            UpdateStatus?.Invoke(string.Format(Localization.Core.Tracks_past_0_hold_sectors_dumped_up_to_1_WithMarkup,
                                               _floppy.LastTrack, last));
    }

    /// <summary>Reads a track, retrying a read the computer did not keep up with</summary>
    /// <returns>Revolutions captured, 0 if none; <c>null</c> if the track could not be read</returns>
    int? ReadTrack(ushort track, byte head, out byte[] index, out byte[] data, ushort revolutions = 0)
    {
        index = null;
        data  = null;

        if(revolutions == 0) revolutions = _floppy.Revolutions;

        for(int attempt = 1; attempt <= _floppy.Tries && !_aborted; attempt++)
        {
            // One index pulse more than revolutions: the first starts the first revolution
            ErrorNumber errno = ReadFlux((ushort)(revolutions + 1), out List<uint> flux,
                                         out List<ulong> indexes, out Ack status);

            if(errno != ErrorNumber.NoError)
            {
                // A read cut short leaves the device half way through it: brought back, the track is read again
                if(attempt < _floppy.Tries && _board.Resynchronise() == ErrorNumber.NoError &&
                   _board.Seek((byte)track, out Ack seek) == ErrorNumber.NoError && seek == Ack.Okay)
                {
                    _board.Head(head, out _);

                    string again = Localization.Core.Error_0_reading_track_1_of_head_2_reading_again_WithMarkup;

                    UpdateStatus?.Invoke(string.Format(again, errno, track, head));

                    continue;
                }

                ErrorMessage?.Invoke(string.Format(Localization.Core.Error_0_reading_track_1_of_head_2_WithMarkup,
                                                   errno, track,
                                                   head));

                return null;
            }

            AaruLogging.Debug(MODULE_NAME, "Track {0} head {1}, try {2}: {3}, {4} transitions", track, head, attempt,
                              status, flux.Count);

            switch(status)
            {
                case Ack.FluxOverflow:
                    continue;
                case Ack.NoIndex:
                    ErrorMessage?.Invoke(string.Format(Localization.Core
                                                                   .No_index_on_track_0_of_head_1_no_disk_WithMarkup,
                                                       track, head));

                    return null;
                case not Ack.Okay:
                    ErrorMessage?.Invoke(string.Format(Localization.Core.Error_0_reading_track_1_of_head_2_WithMarkup,
                                                       status,
                                                       track, head));

                    return null;
            }

            // Images keep the time from each index pulse to the next, the first from the start of the read
            List<uint> pulses   = [];
            ulong      previous = 0;

            foreach(ulong pulse in indexes)
            {
                pulses.Add((uint)(pulse - previous));
                previous = pulse;
            }

            index = FluxCodec.Encode(pulses);
            data  = FluxCodec.Encode(flux);

            return Math.Max(0, indexes.Count - 1);
        }

        // Transitions too close on every try: told by the caller, as unformatted
        if(_overrun) return null;

        ErrorMessage?.Invoke(string.Format(OverflowMessage(_floppy.Packing, _packable), track, head, _floppy.Tries));

        return null;
    }

    /// <summary>Why a track whose flux overflowed on every try could not be read, and what to do</summary>
    /// <param name="packing">When the packed encoding is used, as asked</param>
    /// <param name="packable">Whether the board has the packed encoding</param>
    /// <returns>The message, taking the track, the head and the tries</returns>
    internal static string OverflowMessage(FloppyFluxPacking packing, bool packable)
    {
        // A board without the packed encoding can only be given a faster port; with it turned off on a board that has
        // it, packing is the way, not another port
        if(!packable) return Localization.Core.Track_0_of_head_1_overflowed_2_tries_no_packing_WithMarkup;

        return packing == FloppyFluxPacking.Off
                   ? Localization.Core.Track_0_of_head_1_overflowed_2_tries_packing_off_WithMarkup
                   : Localization.Core.Track_0_of_head_1_overflowed_2_tries_WithMarkup;
    }

    /// <summary>
    ///     Packed encoding for flux whose intervals do not tell one, when it is asked for: high density's, which slower
    ///     flux fits with escapes
    /// </summary>
    static readonly (byte Width, ushort Base) _hdPacking = (6, 40);

    /// <summary>
    ///     Whether the board sends flux in Ma'at's packed encoding when asked: only Ma'at has it, a Greaseweazle does
    ///     not. Without it, no read switches to it, whatever <see cref="FloppyDumpOptions.Packing" /> says.
    /// </summary>
    bool _packable;

    /// <summary>Whether the last read ended because transitions came closer than the board can tell apart</summary>
    bool _overrun;

    /// <summary>
    ///     Reads flux, the index pulses asked for. A read whose flux came faster than the board could send it is tried
    ///     again in Ma'at's packed encoding, if the board has it and it is not in use yet (plan R11): its width and
    ///     base come from the intervals read before the overflow. Every read after is packed too.
    /// </summary>
    ErrorNumber ReadFlux(ushort indexes, out List<uint> flux, out List<ulong> pulses, out Ack status)
    {
        ErrorNumber errno = _board.ReadFlux(0, indexes, out flux, out pulses, out status, PulseCame);
        _overrun = false;

        // Packed from the first read, as asked: its width and base from the flux of this one
        if(errno == ErrorNumber.NoError && _floppy.Packing == FloppyFluxPacking.On && _board.Packing is null &&
           status is Ack.Okay or Ack.FluxOverflow)
        {
            (byte Width, ushort Base) asked = Packing(flux) ?? _hdPacking;

            if(_board.SetFluxEncoding(asked, out Ack accepted) != ErrorNumber.NoError || accepted != Ack.Okay)
            {
                StoppingErrorMessage?.Invoke(Localization.Core.Packed_flux_not_set_WithMarkup);
                _aborted     = true;
                _abortReason = AbortReason.FatalError;

                return ErrorNumber.InvalidArgument;
            }

            UpdateStatus?.Invoke(string.Format(Localization.Core
                                                           .Flux_sent_packed_as_asked_0_bits_from_1_ticks_WithMarkup,
                                               asked.Width, asked.Base));

            SetFloppyResumePacking(asked);

            return _board.ReadFlux(0, indexes, out flux, out pulses, out status, PulseCame);
        }

        if(errno != ErrorNumber.NoError || status != Ack.FluxOverflow || !_packable) return errno;

        // Transitions too close for the board to tell apart, as noise gives: no encoding helps
        if(_board.GetOverruns(out uint overruns) == ErrorNumber.NoError && overruns > 0)
        {
            _overrun = true;

            return errno;
        }

        if(_board.Packing is not null || _floppy.Packing == FloppyFluxPacking.Off) return errno;

        if(Packing(flux) is not { } packing                                                            ||
           _board.SetFluxEncoding(packing, out Ack set) != ErrorNumber.NoError || set != Ack.Okay)
            return errno;

        UpdateStatus?.Invoke(string.Format(Localization.Core.Flux_too_dense_sent_packed_0_bits_from_1_ticks_WithMarkup,
                                           packing.Width, packing.Base));

        SetFloppyResumePacking(packing);

        return _board.ReadFlux(0, indexes, out flux, out pulses, out status, PulseCame);
    }

    /// <summary>
    ///     Width and base of the packed encoding for flux, from its shortest common interval (Ma'at spec 5.6.6): 5 bits
    ///     from 20 ticks for extra density (24-tick intervals), 6 from 40 for high density (48); none for slower flux,
    ///     which the standard encoding keeps up with, and whose overflow is the computer's, not the encoding's;
    ///     none for noise
    /// </summary>
    /// <param name="flux">Intervals read, in ticks of 24 MHz</param>
    /// <returns>Width and base, <c>null</c> if packing would not help</returns>
    public static (byte Width, ushort Base)? Packing(IReadOnlyList<uint> flux)
    {
        if(flux.Count == 0) return null;

        uint[] sorted   = flux.Order().ToArray();
        uint   shortest = sorted[sorted.Length / 20];

        // Shorter than any encoding's shortest interval (extra density's is 24 ticks): noise, as unformatted tracks
        // give, which no encoding packs
        return shortest switch
               {
                   < 18 => null,
                   < 34 => (5, 20),
                   < 68 => (6, 40),
                   _    => null
               };
    }

    /// <summary>Leaves every drive stopped and deselected</summary>
    void Stop()
    {
        _board.Motor(_floppy.Unit, false, out _);
        _board.Deselect();
        _board.SetBusType(BusType.None, out _);
    }
}