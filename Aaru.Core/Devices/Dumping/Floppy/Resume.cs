// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Resume.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Resumes a floppy dump: the tracks already in the image are kept, the
//     others are read the way the disk was read before.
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
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Aaru.CommonTypes;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Metadata;
using Aaru.CommonTypes.Structs;
using Aaru.Devices.Greaseweazle;
using Aaru.Images;
using Aaru.Logging;
using Directory = System.IO.Directory;
using File = System.IO.File;
using MediaType = Aaru.CommonTypes.MediaType;

namespace Aaru.Core.Devices.Dumping;

partial class Dump
{
    /// <summary>Physical tracks whose flux is in the image, from earlier dump tries and this one</summary>
    readonly HashSet<(uint head, ushort track, byte subTrack)> _floppyDumped = [];

    /// <summary>Physical tracks that could not be read, with the reads tried of each over every dump try</summary>
    readonly Dictionary<(uint head, ushort track, byte subTrack), uint> _floppyFailed = [];

    /// <summary>Tracks that could not be read in earlier dump tries: retried after the others</summary>
    readonly HashSet<(uint head, ushort track, byte subTrack)> _floppyFailedBefore = [];

    /// <summary>What the probe measured of the first track, for the resume file</summary>
    TrackSample _probed;

    /// <summary>A partial image of another format than AaruFormat, moved aside to be copied forward</summary>
    string _copyForwardPath;

    /// <summary>The floppy part of the resume file, if this dump is resumed or keeps one</summary>
    FloppyResume FloppyResumed => _doResume ? _resume?.Floppy : null;

    /// <summary>Whether the dump resumes one stopped before, with tracks in the image already</summary>
    bool ResumingFloppy => FloppyResumed is { } floppy &&
                           (floppy.Dumped is { Count: > 0 } || floppy.Failed is { Count: > 0 }) &&
                           DumpedImagePath() is not null;

    /// <summary>
    ///     Whether the output is a set of stream files, one a track, named from the output path as a prefix, as
    ///     KryoFlux's and Pauline's: written track by track, so a resumed dump adds to the files there
    /// </summary>
    bool StreamSetOutput => _outputPlugin is Images.KryoFlux or HxCStream;

    /// <summary>
    ///     The image the dump writes, as it is on disk: the output file, or for a set of stream files the first of
    ///     them; <c>null</c> if there is none yet
    /// </summary>
    string DumpedImagePath()
    {
        if(File.Exists(_outputPath)) return _outputPath;

        if(!StreamSetOutput) return null;

        // The prefix as the set's writer takes it: a folder gets "track"; a path loses its extension and any track
        // and side it ends in
        string folder = _outputPath;
        string name   = "";

        if(!Directory.Exists(_outputPath))
        {
            folder = Path.GetDirectoryName(_outputPath) ?? "";
            name   = Path.GetFileName(_outputPath);
            name   = Regex.Replace(name, @"\.(raw|hxcstream)$", "", RegexOptions.IgnoreCase);
            name   = Regex.Replace(name, @"\d{2,3}\.[01]$", "");
        }

        if(name.Length == 0) name = "track";

        if(!Directory.Exists(folder.Length > 0 ? folder : ".")) return null;

        Regex file = new("^" + Regex.Escape(name) + @"\d{2,3}\.[01](\.\d+)?\.(raw|hxcstream)$",
                         RegexOptions.IgnoreCase);

        return Directory.EnumerateFiles(folder.Length > 0 ? folder : ".")
                        .Where(f => file.IsMatch(Path.GetFileName(f)))
                        .Order(StringComparer.Ordinal)
                        .FirstOrDefault();
    }

    /// <summary>
    ///     Reads the floppy part of the resume file: the tracks already dumped are not read again, and those that
    ///     could not be are retried after the others
    /// </summary>
    void LoadFloppyResume()
    {
        if(!_doResume) return;

        _resume ??= new Resume
        {
            CreationDate = DateTime.UtcNow,
            Removable    = true,
            BadBlocks    = [],
            Tries        = []
        };

        _resume.BadBlocks ??= [];
        _resume.Tries     ??= [];
        _resume.Floppy    ??= new FloppyResume();
        _resume.Floppy.Dumped ??= [];
        _resume.Floppy.Failed ??= [];

        foreach(TrackExtent extent in _resume.Floppy.Dumped)
        {
            for(uint head = extent.StartHead; head <= extent.EndHead; head++)
            {
                for(ushort track = extent.StartCylinder; track <= extent.EndCylinder; track++)
                {
                    for(byte subTrack = extent.StartSubTrack; subTrack <= extent.EndSubTrack; subTrack++)
                        _floppyDumped.Add((head, track, subTrack));
                }
            }
        }

        foreach(FloppyFailedTrack failed in _resume.Floppy.Failed)
        {
            (uint head, ushort track, byte subTrack) key = (failed.Head, failed.Track, failed.SubTrack);

            if(_floppyDumped.Contains(key)) continue;

            _floppyFailed[key] = failed.Tries;
            _floppyFailedBefore.Add(key);
        }
    }

    /// <summary>
    ///     Reads the disk the way it was read before the dump stopped: the density line, sides, double stepping and
    ///     packed encoding the probe found then, not measured again, so the whole dump is read the same. Only checks
    ///     that a disk turns in the drive.
    /// </summary>
    /// <returns><c>false</c> if there is no disk to dump</returns>
    bool ResumeProbe(ulong resolution)
    {
        FloppyResumeParameters saved = _resume.Floppy.Parameters;

        _densityHigh   = saved.DensityHigh;
        _densityReason = DensityReason.Resumed;
        _heads         = saved.Heads;
        _doubleStepped = saved.DoubleStep;
        _board.SetPin(Pins.DENSITY, _densityHigh, out _);

        if(saved.PackingWidth > 0)
        {
            // Read packed before, through a board that had it: this one can not read the same way
            if(!_packable)
            {
                StoppingErrorMessage?.Invoke(Localization.Core.Floppy_resume_packed_no_packed_encoding_WithMarkup);

                return false;
            }

            if(_board.SetFluxEncoding((saved.PackingWidth, saved.PackingBase), out Ack set) != ErrorNumber.NoError ||
               set != Ack.Okay)
            {
                StoppingErrorMessage?.Invoke(Localization.Core.Floppy_resume_packing_not_set_WithMarkup);

                return false;
            }
        }

        FloppyTrackPosition last = _resume.Floppy.LastTried;

        if(Sample(last.Track, 0, _densityHigh, resolution, out _, out _) is not { } sample)
        {
            StoppingErrorMessage?.Invoke(string.Format(Localization.Core
                                                                   .No_index_on_track_0_of_head_1_no_disk_WithMarkup,
                                                       last.Track, 0));

            return false;
        }

        _probed = sample;

        // What the probe told when the dump started, told again: measured now where it can be, else as it was found
        TellWriteProtection();
        TellRotation(sample.Rpm);

        string line = _densityHigh ? Localization.Core.Density_high : Localization.Core.Density_low;

        UpdateStatus?.Invoke(string.Format(Localization.Core.Density_line_0_as_when_dump_started_WithMarkup, line));

        TellRecording(sample);

        UpdateStatus?.Invoke(_heads > 1
                                 ? Localization.Core.Recorded_on_both_sides_WithMarkup
                                 : Localization.Core.Dumping_one_side_as_when_dump_started_WithMarkup);

        if(_doubleStepped) UpdateStatus?.Invoke(Localization.Core.Disk_recorded_on_every_other_track_WithMarkup);

        UpdateStatus?.Invoke(string.Format(Localization.Core.Floppy_resuming_at_track_0_of_head_1_2_dumped_WithMarkup,
                                           last.Track, last.Head, _floppyDumped.Count));

        // Another disk, or the same one turning at another speed
        if(saved.Rpm > 0 && Math.Abs(sample.Rpm - saved.Rpm) / saved.Rpm > 0.05)
        {
            ErrorMessage?.Invoke(string.Format(Localization.Core.Floppy_resume_rotates_at_0_was_1_WithMarkup,
                                               sample.Rpm, saved.Rpm));
        }

        return true;
    }

    /// <summary>Records how the disk is read, once probed, for a resume to read it the same way</summary>
    void SetFloppyResumeParameters()
    {
        if(FloppyResumed is not { } floppy) return;

        FloppyResumeParameters parameters = floppy.Parameters;

        // What the user asked for is what this dump try was given
        parameters.Unit          = _floppy.Unit;
        parameters.FirstTrack    = _floppy.FirstTrack;
        parameters.LastTrack     = _floppy.LastTrack;
        parameters.FindLastTrack = _floppy.FindLastTrack;
        parameters.Revolutions   = _floppy.Revolutions;
        parameters.SubTracks     = 1;
        parameters.Step          = _floppy.Step;
        parameters.DensityLine   = _floppy.Density;
        parameters.PackingMode   = _floppy.Packing;
        parameters.Tries         = _floppy.Tries;

        // What the probe measured is kept from the first dump try
        if(!ResumingFloppy)
        {
            parameters.Heads       = _heads;
            parameters.DoubleStep  = _doubleStepped;
            parameters.DensityHigh = _densityHigh;
            parameters.Rpm         = _probed.Rpm;
            parameters.RateKbps    = _probed.RateKbps;
            parameters.Encoding    = _probed.Family.ToString();
        }

        floppy.Parameters = parameters;
    }

    /// <summary>Records the packed flux encoding chosen during the dump, for a resume to ask for it again</summary>
    void SetFloppyResumePacking((byte Width, ushort Base) packing)
    {
        if(FloppyResumed is not { } floppy) return;

        FloppyResumeParameters parameters = floppy.Parameters;
        parameters.PackingWidth = packing.Width;
        parameters.PackingBase  = packing.Base;
        floppy.Parameters       = parameters;
    }

    /// <summary>Records a level of the density line chosen again during the dump, for a resume to read at it</summary>
    void SetFloppyResumeDensity(bool densityHigh)
    {
        if(FloppyResumed is not { } floppy) return;

        FloppyResumeParameters parameters = floppy.Parameters;
        parameters.DensityHigh = densityHigh;
        floppy.Parameters      = parameters;
    }

    /// <summary>
    ///     Opens the image to resume: AaruFormat appends to it, after its tracks are decoded for the media type; any
    ///     other format is moved aside, created again, and the flux it held copied forward into it
    /// </summary>
    /// <returns><c>false</c> if the image could not be opened or created</returns>
    bool OpenFloppyResumedImage(IWritableFluxImage output)
    {
        // A set of stream files is written a file a track: the files there stay, and those of the tracks dumped now
        // are added to them
        if(StreamSetOutput)
        {
            LoadDumpedTracks(DumpedImagePath());

            return _outputPlugin.Create(_outputPath, MediaType.Unknown, _formatOptions, 0, 0, 0, 512);
        }

        if(_outputPlugin is AaruFormat)
        {
            LoadDumpedTracks(_outputPath);

            return _outputPlugin.Create(_outputPath, MediaType.Unknown, _formatOptions, 0, 0, 0, 512);
        }

        _copyForwardPath = _outputPath + ".resume.tmp";

        if(File.Exists(_copyForwardPath))
        {
            StoppingErrorMessage?.Invoke(string.Format(Localization.Core.Floppy_resume_0_in_the_way_WithMarkup,
                                                       _copyForwardPath));

            return false;
        }

        File.Move(_outputPath, _copyForwardPath);

        if(!_outputPlugin.Create(_outputPath, MediaType.Unknown, _formatOptions, 0, 0, 0, 512))
        {
            File.Move(_copyForwardPath, _outputPath, true);

            return false;
        }

        UpdateStatus?.Invoke(Localization.Core.Floppy_resume_copying_flux_forward_WithMarkup);

        bool copied = ForEachCapture(_copyForwardPath, (capture, resolution, index, data) =>
                                         output.WriteFluxCapture(resolution, resolution, index, data, capture.Head,
                                                                 capture.Track, capture.SubTrack,
                                                                 capture.CaptureIndex) == ErrorNumber.NoError);

        if(copied) return true;

        StoppingErrorMessage?.Invoke(string.Format(Localization.Core.Floppy_resume_cannot_read_0_WithMarkup,
                                                   _copyForwardPath));

        return false;
    }

    /// <summary>
    ///     Gives the tracks an image already holds to the layout and to the decoding during the dump, as if dumped now:
    ///     the media type and the image's tracks are found from every track, not only those dumped after resuming
    /// </summary>
    /// <param name="path">Image, or a file of a set of stream files</param>
    void LoadDumpedTracks(string path)
    {
        // Every capture of a track at once, as tracks read again have several
        Dictionary<(uint head, ushort track, byte subTrack),
            (ulong resolution, List<(uint capture, byte[] index, byte[] data)> captures)> tracks = [];

        ForEachCapture(path, (capture, resolution, index, data) =>
        {
            (uint head, ushort track, byte subTrack) key = (capture.Head, capture.Track, capture.SubTrack);

            if(!tracks.TryGetValue(key,
                                   out (ulong resolution, List<(uint capture, byte[] index, byte[] data)> captures)
                                       held))
            {
                held        = (resolution, []);
                tracks[key] = held;
            }

            held.captures.Add((capture.CaptureIndex, index, data));

            return true;
        });

        // In the order of the disk, as image decode takes them: the first is decoded first
        foreach(KeyValuePair<(uint head, ushort track, byte subTrack),
                    (ulong resolution, List<(uint capture, byte[] index, byte[] data)> captures)> track in tracks
                   .OrderBy(static t => t.Key.track)
                   .ThenBy(static t => t.Key.head)
                   .ThenBy(static t => t.Key.subTrack))
        {
            List<(uint capture, byte[] index, byte[] data)> captures =
                track.Value.captures.OrderBy(static c => c.capture).ToList();

            if(track.Key.subTrack == 0)
            {
                LayoutTrack(track.Key.head, track.Key.track, track.Value.resolution,
                            captures.Select(static c => (c.index, c.data)).ToList());
            }

            _floppyDecode?.AddTrack(track.Key.head, track.Key.track, track.Key.subTrack, track.Value.resolution,
                                    captures);
        }
    }

    /// <summary>Reads every flux capture of an image, giving each to an action</summary>
    /// <returns><c>false</c> if the image could not be read, or the action failed</returns>
    bool ForEachCapture(string path, Func<FluxCapture, ulong, byte[], byte[], bool> action)
    {
        IFilter filter = PluginRegister.Singleton.GetFilter(path);

        if(filter is null || ImageFormat.Detect(filter) is not IFluxImage image) return false;

        try
        {
            if(image.Open(filter) != ErrorNumber.NoError                                                      ||
               image.GetAllFluxCaptures(out List<FluxCapture> captures) != ErrorNumber.NoError || captures is null)
                return false;

            foreach(FluxCapture capture in captures)
            {
                if(image.ReadFluxCapture(capture.Head, capture.Track, capture.SubTrack, capture.CaptureIndex,
                                         out _, out ulong resolution, out byte[] index, out byte[] data) !=
                   ErrorNumber.NoError ||
                   !action(capture, resolution, index, data))
                    return false;
            }

            return true;
        }
        catch(Exception ex)
        {
            AaruLogging.Exception(ex, Localization.Core.Error_0, ex.Message);

            return false;
        }
        finally
        {
            // Only AaruFormat keeps the image open after reading; other writers would write it again
            (image as AaruFormat)?.Close();
        }
    }

    /// <summary>Removes the partial image copied forward, once the image it was copied into is closed</summary>
    void RemoveCopiedForward(bool closed)
    {
        if(_copyForwardPath is null || !File.Exists(_copyForwardPath)) return;

        if(closed)
        {
            File.Delete(_copyForwardPath);

            return;
        }

        // The new image is not whole: the old one is still the dump
        ErrorMessage?.Invoke(string.Format(Localization.Core.Floppy_resume_partial_image_kept_at_0_WithMarkup,
                                           _copyForwardPath));
    }

    /// <summary>
    ///     Records a track tried, read or not, and writes the resume file, so a stop loses no more than that track
    /// </summary>
    void FloppyTrackTried(uint head, ushort track, bool read)
    {
        (uint head, ushort track, byte subTrack) key = (head, track, 0);

        if(read)
        {
            _floppyDumped.Add(key);
            _floppyFailed.Remove(key);
        }
        else
            _floppyFailed[key] = (_floppyFailed.TryGetValue(key, out uint tries) ? tries : 0) + _floppy.Tries;

        if(FloppyResumed is not { } floppy) return;

        floppy.LastTried = new FloppyTrackPosition
        {
            Head     = head,
            Track    = track,
            SubTrack = 0
        };

        floppy.Dumped = TrackExtent.FromTracks(_floppyDumped);

        floppy.Failed = _floppyFailed.Select(static f => new FloppyFailedTrack
                                      {
                                          Head     = f.Key.head,
                                          Track    = f.Key.track,
                                          SubTrack = f.Key.subTrack,
                                          Tries    = f.Value
                                      })
                                     .OrderBy(static f => f.Track)
                                     .ThenBy(static f => f.Head)
                                     .ToList();

        WriteResumeFile();
    }

    /// <summary>
    ///     Reads again, once the others are dumped, the tracks that could not be read: in earlier dump tries, which
    ///     this one skipped until now, and in this one
    /// </summary>
    void RetryFloppyFailed(IWritableFluxImage output, ulong resolution, ref int done, ref int tracks)
    {
        // Those not read by a dump before, skipped until now, and those this one could not read, read once more
        bool before = _floppyFailedBefore.Count > 0;

        List<(uint head, ushort track, byte subTrack)> retry = _floppyFailed.Keys.OrderBy(static t => t.track)
                                                                            .ThenBy(static t => t.head)
                                                                            .ToList();

        _floppyFailedBefore.Clear();

        if(retry.Count == 0) return;

        UpdateStatus?.Invoke(string.Format(before
                                               ? Localization.Core.Floppy_retrying_0_tracks_not_read_before_WithMarkup
                                               : Localization.Core.Floppy_retrying_0_tracks_not_read_WithMarkup,
                                           retry.Count));

        tracks += retry.Count;

        foreach((uint head, ushort track, byte _) in retry)
        {
            if(_aborted) break;

            if(_board.Seek((byte)track, out Ack seek) != ErrorNumber.NoError || seek != Ack.Okay) continue;

            DumpHead(output, track, (byte)head, resolution, ref done, tracks);
        }
    }

    /// <summary>Writes the resume file as it is now</summary>
    void WriteResumeFile()
    {
        if(_resume is null || !_doResume) return;

        _resume.LastWriteDate = DateTime.UtcNow;

        if(File.Exists(_outputPrefix + ".resume.xml")) File.Delete(_outputPrefix + ".resume.xml");

        using FileStream fs = new(_outputPrefix + ".resume.json", FileMode.Create, FileAccess.ReadWrite);

        JsonSerializer.Serialize(fs,
                                 new ResumeJson
                                 {
                                     Resume = _resume
                                 },
                                 typeof(ResumeJson),
                                 ResumeJsonContext.Default);
    }
}
