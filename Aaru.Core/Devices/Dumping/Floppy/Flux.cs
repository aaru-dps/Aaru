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
using System.Linq;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Devices.Greaseweazle;
using Aaru.Flux;
using Aaru.Localization;
using Aaru.Logging;

namespace Aaru.Core.Devices.Dumping;

/// <summary>What a floppy dump reads: drive, tracks, heads and revolutions</summary>
/// <param name="Unit">Drive, as the PC cable numbers them</param>
/// <param name="FirstTrack">First physical track</param>
/// <param name="LastTrack">Last physical track</param>
/// <param name="Heads">Heads read, 1 or 2; 0 to read as many as the disk is recorded on</param>
/// <param name="Revolutions">Revolutions captured of each track</param>
/// <param name="Tries">Reads tried of a track whose flux came faster than the computer took it</param>
public sealed record FloppyDumpOptions(
    byte   Unit,
    ushort FirstTrack,
    ushort LastTrack,
    byte   Heads,
    ushort Revolutions,
    ushort Tries);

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

        if(_board.GetFirmwareInfo(out FirmwareInfo firmware) != ErrorNumber.NoError)
        {
            StoppingErrorMessage?.Invoke(string.Format(Localization.Core.Error_0_reading_track_1_of_head_2_WithMarkup,
                                                       ErrorNumber.InOutError, _floppy.FirstTrack, 0));

            return;
        }

        // Picoseconds per sample tick, as images keep it
        ulong resolution = (ulong)Math.Round(1e12 / firmware.SampleFrequency);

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

        // What the disk is, before anything is written
        if(!ProbeDisk(resolution))
        {
            Stop();

            return;
        }

        if(!_outputPlugin.Create(_outputPath, MediaType.Unknown, _formatOptions, 0, 0, 0, 512))
        {
            StoppingErrorMessage?.Invoke(Localization.Core.Error_creating_output_image_not_continuing);
            StoppingErrorMessage?.Invoke(_outputPlugin.ErrorMessage);
            Stop();

            return;
        }

        _dumpStopwatch.Restart();

        int tracks = (_floppy.LastTrack - _floppy.FirstTrack + 1) * _heads;
        int done   = 0;

        InitProgress?.Invoke();

        for(ushort track = _floppy.FirstTrack; track <= _floppy.LastTrack && !_aborted; track++)
        {
            if(_board.Seek((byte)track, out Ack seek) != ErrorNumber.NoError || seek != Ack.Okay)
            {
                ErrorMessage?.Invoke(string.Format(Localization.Core.Error_0_reading_track_1_of_head_2_WithMarkup,
                                                   seek, track,
                                                   0));

                break;
            }

            for(byte head = 0; head < _heads && !_aborted; head++)
            {
                UpdateProgress?.Invoke(string.Format(Localization.Core.Reading_track_0_of_head_1_WithMarkup,
                                                     track, head),
                                       done++,
                                       tracks);

                _board.Do(Command.Head, [head], out _);

                if(ReadTrack(track, head, out byte[] index, out byte[] data) is not { } captured) continue;

                if(captured == 0) continue;

                ErrorNumber written = output.WriteFluxCapture(resolution, resolution, index, data, head, track, 0, 0);

                if(written != ErrorNumber.NoError)
                {
                    string message = Localization.Core.Error_0_writing_flux_of_track_1_of_head_2_WithMarkup;

                    StoppingErrorMessage?.Invoke(string.Format(message, output.ErrorMessage ?? written.ToString(),
                                                               track, head));
                    _aborted     = true;
                    _abortReason = AbortReason.FatalError;
                }
            }
        }

        EndProgress?.Invoke();
        _dumpStopwatch.Stop();

        Stop();

        UpdateStatus?.Invoke(Localization.Core.Closing_output_file);
        _imageCloseStopwatch.Restart();
        _outputPlugin.Close();
        _imageCloseStopwatch.Stop();
    }

    /// <summary>Reads a track, retrying a read the computer did not keep up with</summary>
    /// <returns>Revolutions captured, 0 if none; <c>null</c> if the track could not be read</returns>
    int? ReadTrack(ushort track, byte head, out byte[] index, out byte[] data)
    {
        index = null;
        data  = null;

        for(int attempt = 1; attempt <= _floppy.Tries && !_aborted; attempt++)
        {
            // One index pulse more than revolutions: the first starts the first revolution
            ErrorNumber errno =
                _board.ReadFlux(0, (ushort)(_floppy.Revolutions + 1), out byte[] stream, out Ack status);

            if(errno != ErrorNumber.NoError)
            {
                ErrorMessage?.Invoke(string.Format(Localization.Core.Error_0_reading_track_1_of_head_2_WithMarkup,
                                                   errno, track,
                                                   head));

                return null;
            }

            AaruLogging.Debug(MODULE_NAME, "Track {0} head {1}, try {2}: {3}, {4} bytes", track, head, attempt, status,
                              stream.Length);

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

            FluxStream.Decode(stream, out List<uint> flux, out List<ulong> indexes);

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

        ErrorMessage?.Invoke(string.Format(Localization.Core.Track_0_of_head_1_overflowed_2_tries_WithMarkup,
                                           track, head,
                                           _floppy.Tries));

        return null;
    }

    /// <summary>Leaves every drive stopped and deselected</summary>
    void Stop()
    {
        _board.Motor(_floppy.Unit, false, out _);
        _board.Deselect();
        _board.SetBusType(BusType.None, out _);
    }
}