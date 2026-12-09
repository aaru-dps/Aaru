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
    /// <param name="doResume">Should resume?</param>
    /// <param name="dev">Device</param>
    /// <param name="devicePath">Path to the device</param>
    /// <param name="outputPlugin">Plugin for output file</param>
    /// <param name="retryPasses">How many times to retry, <c>null</c> to decide automatically</param>
    /// <param name="maxRetryPasses">Maximum retry passes when deciding automatically</param>
    /// <param name="retryMinutesPerSector">
    ///     Most minutes of drive time worth spending to recover a sector when deciding the retry passes automatically,
    ///     0 to not consider drive time
    /// </param>
    /// <param name="force">Force to continue dump whenever possible</param>
    /// <param name="dumpRaw">Dump long sectors</param>
    /// <param name="persistent">Store whatever data the drive returned on error</param>
    /// <param name="stopOnError">Stop dump on first error</param>
    /// <param name="resume">Information for dump resuming</param>
    /// <param name="encoding">Encoding to use when analyzing dump</param>
    /// <param name="outputPrefix">Prefix for output log files</param>
    /// <param name="outputPath">Path to output file</param>
    /// <param name="formatOptions">Formats to pass to output file plugin</param>
    /// <param name="preSidecar">Sidecar to store in dumped image</param>
    /// <param name="skip">How many sectors to skip reading on error</param>
    /// <param name="metadata">Create metadata sidecar after dump?</param>
    /// <param name="trim">Trim errors from skipped sectors</param>
    /// <param name="dumpFirstTrackPregap">Try to read and dump as much first track pregap as possible</param>
    /// <param name="fixOffset">Fix audio offset</param>
    /// <param name="debug">Debug mode</param>
    /// <param name="subchannel">Desired subchannel to save to image</param>
    /// <param name="speed">Desired drive speed</param>
    /// <param name="private">Disable saving paths or serial numbers in images and logs</param>
    /// <param name="fixSubchannelPosition">Fix subchannel position (save where it says it belongs)</param>
    /// <param name="retrySubchannel">Retry reading incorrect or missing subchannels</param>
    /// <param name="fixSubchannel">Try to fix subchannel errors (but not Q CRC)</param>
    /// <param name="fixSubchannelCrc">Try to fix subchannel Q CRC errors</param>
    /// <param name="skipCdireadyHole">Skip gap between CD-i Ready hidden track and track 1 audio</param>
    /// <param name="errorLog">Error log</param>
    /// <param name="generateSubchannels">Generate missing subchannels</param>
    /// <param name="maximumReadable">Number of maximum blocks to be read at once (can be overriden by database)</param>
    /// <param name="useBufferedReads">
    ///     If MMC/SD does not support CMD23, use OS buffered reads instead of multiple single block
    ///     commands
    /// </param>
    /// <param name="storeEncrypted">Store encrypted data as is</param>
    /// <param name="titleKeys">Dump DVD CSS title keys</param>
    /// <param name="ignoreCdrRunOuts">How many CD-R(W) run end sectors to ignore and regenerate</param>
    /// <param name="createGraph">If set to <c>true</c> creates a graph of the dump.</param>
    /// <param name="dimensions">Dimensions of graph in pixels for a square</param>
    /// <param name="paranoia">Check sectors integrity before writing to image</param>
    /// <param name="cureParanoia">Try to fix sectors integrity</param>
    /// <param name="bypassWiiDecryption">When dumping Wii (WOD), skip partition AES decryption and store encrypted data</param>
    /// <param name="startReverse">Start error retrying in reverse</param>
    /// <param name="errorRecovery">Error recovery level</param>
    /// <param name="hyperSpeed">Use hyper speed</param>
    /// <param name="ludicrousSpeed">Use ludicrous speed</param>
    /// <param name="leadout">Dump the lead-out</param>
    /// <param name="skipSafedisc">Do not trim nor retry sectors 800 to 10000, typically used by SafeDisc</param>
    /// <param name="noRetrySectors">Sector ranges, both ends included, that must not be trimmed nor retried</param>
    /// <param name="c2Repair">Repair audio sectors the drive concealed using C2 pointers</param>
    /// <param name="dpm">Measure Data Position Measurement of optical discs after dumping them</param>
    /// <param name="cdText">Read the CD-TEXT from the lead-in of CDs</param>
    /// <param name="rereadVerify">Re-read the source after dumping and compare it with the image</param>
    public Dump(bool doResume, Device dev, string devicePath, IBaseWritableImage outputPlugin, ushort? retryPasses,
                ushort maxRetryPasses, ushort retryMinutesPerSector, bool force, bool dumpRaw, bool persistent,
                bool stopOnError, Resume resume, Encoding encoding, string outputPrefix, string outputPath,
                Dictionary<string, string> formatOptions,
                Metadata preSidecar, uint skip, bool metadata, bool trim, bool dumpFirstTrackPregap, bool fixOffset,
                bool debug,
                DumpSubchannel subchannel, int speed, bool @private, bool fixSubchannelPosition, bool retrySubchannel,
                bool fixSubchannel, bool fixSubchannelCrc, bool skipCdireadyHole, ErrorLog errorLog,
                bool generateSubchannels, uint maximumReadable, bool useBufferedReads, bool storeEncrypted,
                bool titleKeys, uint ignoreCdrRunOuts, bool createGraph, uint dimensions, bool paranoia,
                bool cureParanoia, bool bypassWiiDecryption, bool startReverse, int errorRecovery, bool hyperSpeed,
                bool ludicrousSpeed, bool leadout, bool skipSafedisc, List<(ulong Start, ulong End)> noRetrySectors,
                bool c2Repair = true, bool dpm = true, bool cdText = true, bool rereadVerify = false)
    {
        _doResume              = doResume;
        _dev                   = dev;
        _devicePath            = devicePath;
        _outputPlugin          = outputPlugin;
        _retryPasses           = retryPasses;
        _maxRetryPasses        = maxRetryPasses;
        _retryMinutesPerSector = retryMinutesPerSector;
        _force                 = force;
        _dumpRaw               = dumpRaw;
        _persistent            = persistent;
        _stopOnError           = stopOnError;
        _resume                = resume;
        _encoding              = encoding;
        _outputPrefix          = outputPrefix;
        _outputPath            = outputPath;
        _formatOptions         = formatOptions;
        _preSidecar            = preSidecar;
        _skip                  = skip;
        _metadata              = metadata;
        _trim                  = trim;
        _dumpFirstTrackPregap  = dumpFirstTrackPregap;
        _aborted               = false;
        _abortReason           = AbortReason.None;
        _fixOffset             = fixOffset;
        _debug                 = debug;
        _maximumReadable       = maximumReadable;
        _subchannel            = subchannel;
        _speedMultiplier       = -1;
        _speed                 = speed;
        _speedCapKbps          = 0xFFFF;
        _private               = @private;
        _fixSubchannelPosition = fixSubchannelPosition;
        _retrySubchannel       = retrySubchannel;
        _fixSubchannel         = fixSubchannel;
        _fixSubchannelCrc      = fixSubchannelCrc;
        _skipCdireadyHole      = skipCdireadyHole;
        _errorLog              = errorLog;
        _generateSubchannels   = generateSubchannels;
        _useBufferedReads      = useBufferedReads;
        _storeEncrypted        = storeEncrypted;
        _titleKeys             = titleKeys;
        _ignoreCdrRunOuts      = ignoreCdrRunOuts;
        _createGraph           = createGraph;
        _dimensions            = dimensions;
        _paranoia              = paranoia;
        _cureParanoia          = cureParanoia;
        _bypassWiiDecryption   = bypassWiiDecryption;
        _startReverse          = startReverse;
        _errorRecovery         = errorRecovery;
        _hyperSpeed            = hyperSpeed;
        _ludicrousSpeed        = ludicrousSpeed;
        _leadout               = leadout;
        _noRetrySectors        = noRetrySectors ?? [];
        _c2Repair              = c2Repair;
        _dpm                   = dpm;
        _cdText                = cdText;
        _rereadVerify          = rereadVerify;
        _dumpStopwatch         = new Stopwatch();
        _sidecarStopwatch      = new Stopwatch();
        _speedStopwatch        = new Stopwatch();
        _trimStopwatch         = new Stopwatch();
        _writeStopwatch        = new Stopwatch();
        _imageCloseStopwatch   = new Stopwatch();
        _totalStopwatch        = new Stopwatch();

        if(skipSafedisc) _noRetrySectors.Add((800, 10000));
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

        if(File.Exists(_outputPrefix + ".resume.xml")) File.Delete(_outputPrefix + ".resume.xml");

        if(File.Exists(_outputPrefix + ".resume.json")) File.Delete(_outputPrefix + ".resume.json");

        var fs = new FileStream(_outputPrefix + ".resume.json", FileMode.Create, FileAccess.ReadWrite);

        JsonSerializer.Serialize(fs,
                                 new ResumeJson
                                 {
                                     Resume = _resume
                                 },
                                 typeof(ResumeJson),
                                 ResumeJsonContext.Default);

        fs.Close();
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
}