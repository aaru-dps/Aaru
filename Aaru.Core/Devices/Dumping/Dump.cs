// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Dump.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Dumps media from devices.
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
// Copyright © 2020-2026 Rebecca Wallander
// ****************************************************************************/

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Aaru.CommonTypes;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Extents;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Metadata;
using Aaru.Core.Logging;
using Aaru.Database;
using Aaru.Devices;
using Aaru.Devices.Greaseweazle;
using Aaru.Logging;
using Humanizer;
using File = System.IO.File;

namespace Aaru.Core.Devices.Dumping;

/// <summary>Subchannel requested to dump</summary>
public enum DumpSubchannel
{
    /// <summary>Any available subchannel, in order: raw P to W, PQ, none</summary>
    Any,
    /// <summary>Raw P to W</summary>
    Rw,
    /// <summary>Raw P to W or PQ if not possible</summary>
    RwOrPq,
    /// <summary>PQ</summary>
    Pq,
    /// <summary>None</summary>
    None
}

/// <summary>Handler of the event raised after a floppy track is dumped</summary>
/// <param name="head">Physical head</param>
/// <param name="track">Physical track</param>
/// <param name="resolution">Picoseconds per tick of the index pulses and the flux</param>
/// <param name="captures">Every capture of the track: its index pulses and its flux, as stored</param>
public delegate void TrackDumpedHandler(uint head, ushort track, ulong resolution,
                                        IReadOnlyList<(byte[] index, byte[] data)> captures);

public partial class Dump
{
    /// <summary>
    ///     Builds the sector status array for a failed read followed by a skip: the sectors that were attempted and
    ///     errored are marked <see cref="SectorStatus.Errored" />, while the skipped tail that was never attempted is
    ///     marked <see cref="SectorStatus.NotDumped" />.
    /// </summary>
    /// <param name="attempted">Number of sectors the failed read command covered</param>
    /// <param name="total">Total number of sectors being written (attempted plus skipped)</param>
    static SectorStatus[] ErroredThenSkippedStatuses(uint attempted, uint total)
    {
        if(attempted > total) attempted = total;

        return Enumerable.Repeat(SectorStatus.Errored, (int)attempted)
                         .Concat(Enumerable.Repeat(SectorStatus.NotDumped, (int)(total - attempted)))
                         .ToArray();
    }

    /// <summary>
    ///     Adds the blocks that could not be read while probing the medium to the bad blocks list, so they are trimmed,
    ///     retried or reported as errors, unless the dump already got them or has not reached them yet. Every block
    ///     from the start of the probed range up to the first readable one is added, not only the probed ones, so no
    ///     holes are left between probes.
    /// </summary>
    /// <param name="failedBlocks">Blocks that failed while probing the medium</param>
    /// <param name="start">First block of the probed range</param>
    /// <param name="readableBlock">First block that was readable while probing the medium</param>
    /// <param name="extents">Extents of dumped blocks</param>
    /// <returns><c>true</c> if any block was added to the bad blocks list</returns>
    bool AddFailedProbeBlocks(IEnumerable<ulong> failedBlocks, ulong start, ulong readableBlock, ExtentsULong extents)
    {
        if(failedBlocks is null || extents is null || _resume is null) return false;

        List<ulong> failed    = failedBlocks.ToList();
        ulong       ladderEnd = start + Reader.ProbeOffsets[^1];

        List<ulong> failedInLadder = failed.Where(b => b >= start && b <= ladderEnd).ToList();

        // End of the range of blocks considered unreadable, exclusive
        ulong end = start;

        if(failedInLadder.Count > 0)
        {
            end = readableBlock > start && readableBlock <= ladderEnd && readableBlock > failedInLadder.Min()
                      ? readableBlock
                      : failedInLadder.Max() + 1;
        }

        var added = false;

        foreach(ulong block in failed.Where(b => b < start || b >= end))
            added |= AddFailedProbeBlock(block, extents);

        for(ulong block = start; block < end; block++) added |= AddFailedProbeBlock(block, extents);

        return added;
    }

    bool AddFailedProbeBlock(ulong block, ExtentsULong extents)
    {
        if(block >= _resume.NextBlock || extents.Contains(block) || _resume.BadBlocks.Contains(block)) return false;

        _resume.BadBlocks.Add(block);

        return true;
    }

    const           string                     PREGAP_MODULE_NAME = "Pregap calculator";
    const           string                     MODULE_NAME        = "Media dumping";
    static readonly TimeSpan                   _oneSecond         = 1.Seconds();
    readonly        bool                       _bypassWiiDecryption;
    readonly        bool                       _createGraph;
    readonly        bool                       _cureParanoia;
    readonly        bool                       _debug;
    readonly        Device                     _dev;
    /// <summary>Board a floppy is dumped through, <c>null</c> for every other device</summary>
    readonly        Connection                 _board;
    /// <summary>What a floppy dump reads</summary>
    readonly        FloppyDumpOptions          _floppy;
    /// <summary>The floppy drive behind a board, as the user described it: it can not describe itself</summary>
    readonly (string Manufacturer, string Model, string Serial, FloppyDriveType Type) _drive;
    /// <summary>Whether the density line is driven high for a floppy dump, as the probe chose</summary>
    bool                                       _densityHigh;
    /// <summary>Heads a floppy dump reads, as asked or as the probe found the disk recorded</summary>
    byte                                       _heads;
    /// <summary>Whether the floppy was recorded on every other track, as the probe found</summary>
    bool                                       _doubleStepped;
    readonly        string                     _devicePath;
    readonly        uint                       _dimensions;
    readonly        bool                       _doResume;
    readonly        bool                       _dumpRaw;
    readonly        Stopwatch                  _dumpStopwatch;
    readonly        Encoding                   _encoding;
    readonly        ErrorLog                   _errorLog;
    readonly        int                        _errorRecovery;
    readonly        bool                       _fixSubchannel;
    readonly        bool                       _fixSubchannelCrc;
    readonly        bool                       _fixSubchannelPosition;
    readonly        bool                       _force;
    readonly        Dictionary<string, string> _formatOptions;
    readonly        bool                       _generateSubchannels;
    readonly        bool                       _hyperSpeed;
    readonly        uint                       _ignoreCdrRunOuts;
    /// <summary>CD-R run-out sectors that could not be read and were written empty, so they cannot be re-read</summary>
    readonly        ExtentsULong               _cdrRunOutSectors = new();
    readonly        Stopwatch                  _imageCloseStopwatch;
    /// <summary>Time the whole dump takes, from start to closing the image</summary>
    readonly        Stopwatch                  _totalStopwatch;
    readonly        bool                       _leadout;
    readonly        bool                       _ludicrousSpeed;
    readonly        bool                       _metadata;
    readonly        string                     _outputPath;
    readonly        IBaseWritableImage         _outputPlugin;
    readonly        string                     _outputPrefix;
    readonly        bool                       _paranoia;
    readonly        bool                       _persistent;
    readonly        Metadata                   _preSidecar;
    readonly        bool                       _private;
    readonly        ushort?                    _retryPasses;
    readonly        ushort                     _maxRetryPasses;
    readonly        ushort                     _retryMinutesPerSector;
    readonly        bool                       _retrySubchannel;
    readonly        Stopwatch                  _sidecarStopwatch;
    readonly        List<(ulong Start, ulong End)> _noRetrySectors;
    readonly        bool                       _c2Repair;
    readonly        bool                       _dpm;
    readonly        bool                       _cdText;
    readonly        bool                       _rereadVerify;
    readonly        Stopwatch                  _speedStopwatch;
    readonly        bool                       _startReverse;
    readonly        bool                       _stopOnError;
    readonly        bool                       _storeEncrypted;
    readonly        DumpSubchannel             _subchannel;
    readonly        bool                       _titleKeys;
    readonly        bool                       _trim;
    readonly        Stopwatch                  _trimStopwatch;
    readonly        Stopwatch                  _writeStopwatch;
    volatile        bool                       _aborted;
    AbortReason                                _abortReason;
    int                                        _correctSectors;
    ulong                                      _dumpedBytes;
    ulong?                                     _lastCrashSector;
    bool                                       _c2Supported;    // Drive returns C2 pointers alongside subchannel
    uint                                       _c2BlockSize;    // Block size when reading data + C2 + subchannel
    int                                        _c2Offset;       // Byte offset of the 294-byte C2 region in a C2 block
    int                                        _c2SubOffset;    // Byte offset of the subchannel region in a C2 block
    HashSet<ulong>                             _c2SuspectAudio; // Audio sectors the drive flagged with C2 (concealed)
    AaruContext                                _ctx;            // Main database context
    Database.Models.Device                     _dbDev;          // Device database entry
    bool                                       _dumpFirstTrackPregap;
    bool                                       _fixOffset;
    int                                        _fixedSectors;
    uint                                       _maximumReadable; // Maximum number of sectors drive can read at once
    IMediaGraph                                _mediaGraph;
    bool                                       _missingTitleKeysDirty;
    HashSet<ulong>                             _missingTitleKeysLookup;
    bool                                       _omnidrive;
    bool                                       _plextorRaw; // Dumping scrambled sectors with Plextor READ CD-DA
    PlextorSubchannel                          _plextorRawSubchannel;
    bool                                       _readCdRaw; // Dumping scrambled sectors reading them as audio
    bool                                       _rwPacksDetected; // Subchannel read has CD+G, CD+EG or CD+MIDI packs
    MmcSubchannel                              _readCdRawSubchannel;
    long                                       _cdLastSector;     // Last user area sector, to choose where to evict
    uint                                       _scrambledSubSize; // Subchannel bytes returned by scrambled reads
    Resume                                     _resume;
    Sidecar                                    _sidecarClass;
    uint                                       _skip;
    bool                                       _skipCdireadyHole;
    int                                        _speed;
    ushort                                     _speedCapKbps; // Effective KiB/s cap from user speed; 0xFFFF = drive max
    int                                        _speedMultiplier;
    bool                                       _supportsPlextorD8;
    bool                                       _useBufferedReads;

    /// <summary>Whether CD sectors are read scrambled (OmniDrive, or Plextor or READ CD audio in raw mode)</summary>
    bool ScrambledReads => _omnidrive || _plextorRaw || _readCdRaw;

    /// <summary>Initializes dumpers</summary>
    /// <param name="dev">Device</param>
    /// <param name="outputPlugin">Plugin for output file</param>
    /// <param name="options">What the dump does</param>
    public Dump(Device dev, IBaseWritableImage outputPlugin, DumpOptions options)
    {
        _doResume              = options.DoResume;
        _dev                   = dev;
        _devicePath            = options.DevicePath;
        _outputPlugin          = outputPlugin;
        _retryPasses           = options.RetryPasses;
        _maxRetryPasses        = options.MaxRetryPasses;
        _retryMinutesPerSector = options.RetryMinutesPerSector;
        _force                 = options.Force;
        _dumpRaw               = options.DumpRaw;
        _persistent            = options.Persistent;
        _stopOnError           = options.StopOnError;
        _resume                = options.Resume;
        _encoding              = options.Encoding;
        _outputPrefix          = options.OutputPrefix;
        _outputPath            = options.OutputPath;
        _formatOptions         = options.FormatOptions;
        _preSidecar            = options.PreSidecar;
        _skip                  = options.Skip;
        _metadata              = options.Metadata;
        _trim                  = options.Trim;
        _dumpFirstTrackPregap  = options.DumpFirstTrackPregap;
        _aborted               = false;
        _abortReason           = AbortReason.None;
        _fixOffset             = options.FixOffset;
        _debug                 = options.Debug;
        _maximumReadable       = options.MaximumReadable;
        _subchannel            = options.Subchannel;
        _speedMultiplier       = -1;
        _speed                 = options.Speed;
        _speedCapKbps          = 0xFFFF;
        _private               = options.Private;
        _fixSubchannelPosition = options.FixSubchannelPosition;
        _retrySubchannel       = options.RetrySubchannel;
        _fixSubchannel         = options.FixSubchannel;
        _fixSubchannelCrc      = options.FixSubchannelCrc;
        _skipCdireadyHole      = options.SkipCdireadyHole;
        _errorLog              = options.ErrorLog;
        _generateSubchannels   = options.GenerateSubchannels;
        _useBufferedReads      = options.UseBufferedReads;
        _storeEncrypted        = options.StoreEncrypted;
        _titleKeys             = options.TitleKeys;
        _ignoreCdrRunOuts      = options.IgnoreCdrRunOuts;
        _createGraph           = options.CreateGraph;
        _dimensions            = options.Dimensions;
        _paranoia              = options.Paranoia;
        _cureParanoia          = options.CureParanoia;
        _bypassWiiDecryption   = options.BypassWiiDecryption;
        _startReverse          = options.StartReverse;
        _errorRecovery         = options.ErrorRecovery;
        _hyperSpeed            = options.HyperSpeed;
        _ludicrousSpeed        = options.LudicrousSpeed;
        _leadout               = options.Leadout;
        _noRetrySectors        = options.NoRetrySectors ?? [];
        _c2Repair              = options.C2Repair;
        _dpm                   = options.Dpm;
        _cdText                = options.CdText;
        _rereadVerify          = options.RereadVerify;
        _dumpStopwatch         = new Stopwatch();
        _sidecarStopwatch      = new Stopwatch();
        _speedStopwatch        = new Stopwatch();
        _trimStopwatch         = new Stopwatch();
        _writeStopwatch        = new Stopwatch();
        _imageCloseStopwatch   = new Stopwatch();
        _totalStopwatch        = new Stopwatch();

        if(options.SkipSafedisc) _noRetrySectors.Add((800, 10000));
    }

    /// <summary>Initializes a dumper of a floppy disk, through a board that speaks the Greaseweazle protocol</summary>
    /// <param name="board">Connection to the board</param>
    /// <param name="outputPlugin">Output image, which must hold flux</param>
    /// <param name="options">What the dump does: <see cref="DumpOptions.Floppy" /> says what is read</param>
    public Dump(Connection board, IBaseWritableImage outputPlugin, DumpOptions options)
    {
        _board               = board;
        _devicePath          = options.DevicePath;
        _outputPlugin        = outputPlugin;
        _force               = options.Force;
        _outputPrefix        = options.OutputPrefix;
        _outputPath          = options.OutputPath;
        _formatOptions       = options.FormatOptions ?? [];
        _preSidecar          = options.PreSidecar;
        _errorLog            = options.ErrorLog;
        _floppy              = options.Floppy;
        _doResume            = options.DoResume;
        _resume              = options.Resume;
        _drive               = (options.DriveManufacturer, options.DriveModel, options.DriveSerial, options.DriveType);
        _createGraph         = options.CreateGraph;
        _dimensions          = options.Dimensions;
        _noRetrySectors      = [];
        _abortReason         = AbortReason.None;
        _dumpStopwatch       = new Stopwatch();
        _sidecarStopwatch    = new Stopwatch();
        _speedStopwatch      = new Stopwatch();
        _trimStopwatch       = new Stopwatch();
        _writeStopwatch      = new Stopwatch();
        _imageCloseStopwatch = new Stopwatch();
        _totalStopwatch      = new Stopwatch();
    }

    /// <summary>Computes the KiB/s cap from the user mandated speed and the media speed multiplier</summary>
    /// <returns>KiB/s cap, <c>0xFFFF</c> meaning drive maximum</returns>
    ushort ComputeSpeedCap()
    {
        if(_speed <= 0 || _speedMultiplier <= 0) return 0xFFFF;

        long kbps = (long)_speed * _speedMultiplier;

        return kbps is <= 0 or > 0xFFFF ? (ushort)0xFFFF : (ushort)kbps;
    }

    /// <summary>Sets the drive speed, clamped to the user mandated speed cap</summary>
    /// <param name="requestedKbps">Requested speed in KiB/s, <c>0xFFFF</c> meaning drive maximum</param>
    void SetCdSpeedClamped(ushort requestedKbps) => _dev.SetCdSpeed(out _,
                                                                    RotationalControl.ClvAndImpureCav,
                                                                    Math.Min(requestedKbps, _speedCapKbps),
                                                                    0,
                                                                    _dev.Timeout,
                                                                    out _);

    /// <summary>Bytes reserved per sector for the image indexes, deduplication tables and sector status</summary>
    const ulong INDEX_BYTES_PER_SECTOR = 16;
    /// <summary>Bytes reserved for image headers, media tags, metadata, logs and the sidecar</summary>
    const ulong FIXED_OVERHEAD_BYTES   = 64 * 1024 * 1024;

    /// <summary>
    ///     Calculates the maximum disk space a dump can need, as if nothing could be compressed nor deduplicated,
    ///     including the space for the image indexes, headers, metadata and logs.
    /// </summary>
    /// <param name="sectors">Number of sectors that will be written, including negative and overflow ones</param>
    /// <param name="bytesPerSector">Largest number of bytes stored for each sector, including tags</param>
    /// <returns>Maximum needed space in bytes</returns>
    internal static ulong MaximumNeededSpace(ulong sectors, uint bytesPerSector)
    {
        ulong perSector = bytesPerSector + INDEX_BYTES_PER_SECTOR;

        if(sectors > 0 && perSector > (ulong.MaxValue - FIXED_OVERHEAD_BYTES) / sectors) return ulong.MaxValue;

        return sectors * perSector + FIXED_OVERHEAD_BYTES;
    }

    /// <summary>Gets the free space available where the output image will be written</summary>
    /// <param name="outputPath">Path to the output image</param>
    /// <returns>Free space in bytes, <c>null</c> if it cannot be determined</returns>
    static ulong? GetAvailableFreeSpace(string outputPath)
    {
        try
        {
            string directory = Path.GetDirectoryName(Path.GetFullPath(outputPath));

            if(string.IsNullOrEmpty(directory) || !System.IO.Directory.Exists(directory)) return null;

            var  drive     = new DriveInfo(directory);
            long available = drive.AvailableFreeSpace;

            return available < 0 ? null : (ulong)available;
        }
        catch(Exception ex)
        {
            AaruLogging.Debug(MODULE_NAME, "Could not get the free space for {0}: {1}", outputPath, ex.Message);

            return null;
        }
    }

    /// <summary>
    ///     Checks, before creating the output image, that there is enough free disk space for the worst case of the
    ///     dump, so it does not fail midway. When resuming, the space the image already takes is counted as available.
    /// </summary>
    /// <param name="sectors">Number of sectors that will be written, including negative and overflow ones</param>
    /// <param name="bytesPerSector">Largest number of bytes stored for each sector, including tags</param>
    /// <returns><c>false</c> if the dump must not continue</returns>
    bool CheckFreeSpace(ulong sectors, uint bytesPerSector)
    {
        ulong  needed    = MaximumNeededSpace(sectors, bytesPerSector);
        ulong? available = GetAvailableFreeSpace(_outputPath);

        if(available is null) return true;

        ulong existing = 0;

        try
        {
            if(File.Exists(_outputPath)) existing = (ulong)new FileInfo(_outputPath).Length;
        }
        catch(Exception ex)
        {
            AaruLogging.Debug(MODULE_NAME, "Could not get the size of {0}: {1}", _outputPath, ex.Message);
        }

        ulong usable = available.Value > ulong.MaxValue - existing ? ulong.MaxValue : available.Value + existing;

        AaruLogging.Debug(MODULE_NAME, "Maximum needed space is {0} bytes, {1} bytes are available", needed, usable);

        if(needed <= usable) return true;

        string neededText    = ByteSize.FromBytes(needed).Humanize();
        string availableText = ByteSize.FromBytes(usable).Humanize();

        if(_force)
        {
            ErrorMessage?.Invoke(string.Format(Localization.Core.Not_enough_free_space_0_needed_1_available_continuing,
                                               neededText,
                                               availableText));

            return true;
        }

        StoppingErrorMessage?.Invoke(string.Format(Localization.Core
                                                               .Not_enough_free_space_0_needed_1_available_not_continuing,
                                                   neededText,
                                                   availableText));

        return false;
    }

    /// <summary>Whether a previous run read anything, so its IBG and MHDD logs must be kept</summary>
    bool ResumingLogs => _resume?.NextBlock > 0;

    /// <summary>Starts dumping with the established fields and autodetecting the device type</summary>
    public void Start()
    {
        _totalStopwatch.Restart();

        // A floppy disk through a board: no storage device behind it
        if(_board is not null)
        {
            Floppy();
            Finish();

            return;
        }

        // Open main database
        _ctx = AaruContext.Create(Settings.Settings.MainDbPath);

        bool isRetrode = _dev.IsUsb && _dev.UsbVendorId == 0x0403 && _dev.UsbProductId == 0x97C1;

        // Search for device in main database
        _dbDev = _ctx.Devices.FirstOrDefault(d => d.Manufacturer == _dev.Manufacturer &&
                                                  d.Model        == _dev.Model        &&
                                                  d.Revision     == _dev.FirmwareRevision);

        // The Retrode is not a storage device, it cannot have a device report, so do not ask for one
        if(_dbDev is null)
        {
            if(!isRetrode) UpdateStatus?.Invoke(Localization.Core.Device_not_in_database);
        }
        else
        {
            UpdateStatus?.Invoke(string.Format(Localization.Core.Device_in_database_since_0, _dbDev.LastSynchronized));

            if(_dbDev.OptimalMultipleSectorsRead > 0) _maximumReadable = (uint)_dbDev.OptimalMultipleSectorsRead;
        }

        if(_noRetrySectors.Count > 0)
        {
            UpdateStatus?.Invoke(string.Format(Localization.Core.Not_trimming_or_retrying_sectors_0,
                                               FormatSectorRanges(_noRetrySectors)));
        }

        // A remote device can lose its connection at any command, abort the dump gracefully when it does
        _dev.ConnectionLost += AbortForConnectionLost;

        if(_dev.IsConnectionLost) AbortForConnectionLost();

        try
        {
            switch(_dev.IsUsb)
            {
                case true when _dev.UsbVendorId == 0x054C && _dev.UsbProductId is 0x01C8 or 0x01C9 or 0x02D2:
                    PlayStationPortable();

                    break;
                case true when isRetrode:
                    Retrode();

                    break;
                default:
                    switch(_dev.Type)
                    {
                        case DeviceType.ATA:
                            Ata();

                            break;
                        case DeviceType.MMC:
                        case DeviceType.SecureDigital:
                            SecureDigital();

                            break;
                        case DeviceType.NVMe:
                            NVMe();

                            break;
                        case DeviceType.ATAPI:
                        case DeviceType.SCSI:
                            Scsi();

                            break;
                        default:
                            StoppingErrorMessage?.Invoke(Localization.Core.Unknown_device_type);

                            return;
                    }

                    break;
            }
        }
        finally
        {
            _dev.ConnectionLost -= AbortForConnectionLost;
        }

        Finish();
    }

    /// <summary>Reports how the dump ended, closes the error log and writes the resume file</summary>
    void Finish()
    {
        // A lost connection has already been reported when it happened
        if(_aborted)
        {
            switch(_abortReason)
            {
                case AbortReason.User:
                    UpdateStatus?.Invoke(Localization.Core.Operation_aborted_by_user);

                    break;
                case AbortReason.FatalError:
                    UpdateStatus?.Invoke(Localization.Core.Dump_aborted_due_to_fatal_error);

                    break;
            }
        }

        _errorLog.Close();

        if(_resume == null || !_doResume) return;

        _resume.LastWriteDate = DateTime.UtcNow;
        SyncMissingTitleKeysToResume();
        SyncLeadSectorsToResume();
        _resume.BadBlocks.Sort();

        if(_createGraph && _mediaGraph is not null)
        {
            _mediaGraph?.PaintSectorsBad(_resume.BadBlocks);
            _mediaGraph?.WriteTo($"{_outputPrefix}.graph.png");
        }

        WriteResumeFile();
    }

    /// <summary>Aborts the dump because the connection to the remote device has been lost</summary>
    void AbortForConnectionLost()
    {
        if(_aborted) return;

        StoppingErrorMessage?.Invoke(Localization.Core.Connection_to_remote_lost_operation_aborted);
        _abortReason = AbortReason.ConnectionLost;
        _aborted     = true;
        _sidecarClass?.Abort();
    }

    /// <summary>Aborts the dump in progress</summary>
    public void Abort()
    {
        // Keep the reason of an abort already in progress, so it is not reported as aborted by the user
        if(_abortReason == AbortReason.None) _abortReason = AbortReason.User;

        _aborted = true;
        _sidecarClass?.Abort();
        _dpmMeasurement?.Abort();
        _floppyDecode?.Abort();
    }

    /// <summary>Updates the speed, and the bytes this run has read, after a read</summary>
    /// <param name="meter">Speed meter</param>
    /// <param name="bytes">Bytes requested by the read</param>
    /// <param name="speed">Set to the speed in MiB/s when a new value is available, otherwise left unchanged</param>
    /// <param name="failed">The read failed, so its time counts but none of its bytes do</param>
    /// <returns><c>true</c> if <paramref name="speed" /> was updated</returns>
    bool UpdateSpeed(SpeedMeter meter, ulong bytes, ref double speed, bool failed = false)
    {
        if(failed) bytes = 0;

        _dumpedBytes += bytes;

        return meter.Update(bytes, ref speed);
    }

    /// <summary>Reports an average speed of the bytes read during this run, if there were any</summary>
    /// <param name="format">Localized message, with the speed as its only argument</param>
    /// <param name="time">Time to average over</param>
    void ReportAverageSpeed(string format, TimeSpan time)
    {
        if(_dumpedBytes == 0 || time <= TimeSpan.Zero) return;

        UpdateStatus?.Invoke(string.Format(format, ByteSize.FromBytes(_dumpedBytes).Per(time).Humanize()));
    }

    /// <summary>
    ///     Reports how long the whole dump took, from the start to closing the image, including trimming, retrying and the
    ///     Data Position Measurement, naming the time the latter took if it ran
    /// </summary>
    /// <param name="commandsMs">Milliseconds processing commands</param>
    /// <param name="checksumMs">Milliseconds checksumming</param>
    /// <param name="writeSeconds">Seconds writing</param>
    void ReportTotalTime(double commandsMs, double checksumMs, double writeSeconds)
    {
        if(!_dpmRan)
        {
            UpdateStatus?.Invoke(string.Format(Localization.Core
                                                           .Took_a_total_of_0_1_processing_commands_2_checksumming_3_writing_4_closing,
                                               _totalStopwatch.Elapsed.Humanize(minUnit: TimeUnit.Second),
                                               commandsMs.Milliseconds().Humanize(minUnit: TimeUnit.Second),
                                               checksumMs.Milliseconds().Humanize(minUnit: TimeUnit.Second),
                                               writeSeconds.Seconds().Humanize(minUnit: TimeUnit.Second),
                                               _imageCloseStopwatch.Elapsed.Humanize(minUnit: TimeUnit.Second)));

            return;
        }

        UpdateStatus?.Invoke(string.Format(Localization.Core
                                                       .Took_a_total_of_0_1_processing_commands_2_checksumming_3_writing_4_closing_5_DPM,
                                           _totalStopwatch.Elapsed.Humanize(minUnit: TimeUnit.Second),
                                           commandsMs.Milliseconds().Humanize(minUnit: TimeUnit.Second),
                                           checksumMs.Milliseconds().Humanize(minUnit: TimeUnit.Second),
                                           writeSeconds.Seconds().Humanize(minUnit: TimeUnit.Second),
                                           _imageCloseStopwatch.Elapsed.Humanize(minUnit: TimeUnit.Second),
                                           _dpmStopwatch.Elapsed.Humanize(minUnit: TimeUnit.Second)));
    }

    /// <summary>Why the dump in progress was aborted</summary>
    enum AbortReason
    {
        None,
        User,
        FatalError,
        ConnectionLost
    }

    /// <summary>Event raised when the progress bar is not longer needed</summary>
    public event EndProgressHandler EndProgress;

    /// <summary>Event raised when a progress bar is needed</summary>
    public event InitProgressHandler InitProgress;

    /// <summary>Event raised to ask the user a question, which the dump waits on</summary>
    public event QuestionHandler Question;

    /// <summary>Event raised to report status updates</summary>
    public event UpdateStatusHandler UpdateStatus;

    /// <summary>Event raised to report a non-fatal error</summary>
    public event ErrorMessageHandler ErrorMessage;

    /// <summary>Event raised to report a fatal error that stops the dumping operation and should call user's attention</summary>
    public event ErrorMessageHandler StoppingErrorMessage;

    /// <summary>Event raised to update the values of a determinate progress bar</summary>
    public event UpdateProgressHandler UpdateProgress;

    /// <summary>Event raised to update the status of an undeterminate progress bar</summary>
    public event PulseProgressHandler PulseProgress;

    /// <summary>Event raised when the progress bar is not longer needed</summary>
    public event EndProgressHandler2 EndProgress2;

    /// <summary>Event raised when a progress bar is needed</summary>
    public event InitProgressHandler2 InitProgress2;

    /// <summary>Event raised to update the values of a determinate progress bar</summary>
    public event UpdateProgressHandler2 UpdateProgress2;

    /// <summary>
    ///     Event raised by the floppy dumper, from the dumping thread, after each track is dumped, with every capture
    ///     of it. Nothing is written by it: it tells a view what the track holds as it arrives.
    /// </summary>
    public event TrackDumpedHandler TrackDumped;

    /// <summary>
    ///     Event raised by the floppy dumper, from any thread, as each track dumped is decoded in the background, when
    ///     decoding is asked for: tracks may be decoded many at a time, in any order, and again at the end
    /// </summary>
    public event Action<Image.DecodedTrack> TrackDecoded;
}