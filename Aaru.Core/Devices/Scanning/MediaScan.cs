// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : MediaScan.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Scans media from devices.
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
using System.Diagnostics;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.Core.Devices.Dumping;
using Aaru.Devices;
using Humanizer;

namespace Aaru.Core.Devices.Scanning;

public sealed partial class MediaScan
{
    const           string    MODULE_NAME = "Media scanning";
    static readonly TimeSpan  _oneSecond  = 1.Seconds();
    readonly        Device    _dev;
    readonly        string    _devicePath;
    readonly        string    _ibgLogPath;
    readonly        string    _mhddLogPath;
    readonly        Stopwatch _scanStopwatch;
    readonly        bool      _seekTest;
    readonly        Stopwatch _speedStopwatch;
    readonly        bool      _useBufferedReads;
    ulong                     _scannedBytes;
    volatile        bool      _aborted;

    /// <summary>Initializes a media scan</summary>
    /// <param name="mhddLogPath">Path to a MHDD log file</param>
    /// <param name="ibgLogPath">Path to a IMGBurn log file</param>
    /// <param name="devicePath">Device path</param>
    /// <param name="dev">Device</param>
    /// <param name="seekTest">Enable seek test</param>
    /// <param name="useBufferedReads">
    ///     If MMC/SD does not support CMD23, use OS buffered reads instead of multiple single block
    ///     commands
    /// </param>
    public MediaScan(string mhddLogPath, string ibgLogPath, string devicePath, Device dev, bool useBufferedReads,
                     bool   seekTest = true)
    {
        _mhddLogPath      = mhddLogPath;
        _ibgLogPath       = ibgLogPath;
        _devicePath       = devicePath;
        _dev              = dev;
        _aborted          = false;
        _seekTest         = seekTest;
        _useBufferedReads = useBufferedReads;
        _scanStopwatch    = new Stopwatch();
        _speedStopwatch   = new Stopwatch();
    }

    /// <summary>Starts a media scan</summary>
    /// <returns>Media scan results</returns>
    /// <exception cref="NotSupportedException">Unknown device type</exception>
    public ScanResults Scan()
    {
        // A remote device can lose its connection at any command, abort the scan gracefully when it does
        _dev.ConnectionLost += AbortForConnectionLost;

        if(_dev.IsConnectionLost) AbortForConnectionLost();

        ScanResults results;

        try
        {
            results = _dev.Type switch
                      {
                          DeviceType.ATA => Ata(),
                          DeviceType.MMC or DeviceType.SecureDigital => SecureDigital(),
                          DeviceType.NVMe => Nvme(),
                          DeviceType.ATAPI or DeviceType.SCSI => Scsi(),
                          _ => throw new NotSupportedException(Localization.Core.Unknown_device_type)
                      };
        }
        finally
        {
            _dev.ConnectionLost -= AbortForConnectionLost;
        }

        if(_aborted && !_dev.IsConnectionLost) UpdateStatus?.Invoke(Localization.Core.Operation_aborted_by_user);

        return results;
    }

    /// <summary>Aborts the scan because the connection to the remote device has been lost</summary>
    void AbortForConnectionLost()
    {
        if(_aborted) return;

        StoppingErrorMessage?.Invoke(Localization.Core.Connection_to_remote_lost_operation_aborted);
        _aborted = true;
    }

    /// <summary>Updates the speed, and the bytes this scan has read, after a read</summary>
    /// <param name="meter">Speed meter</param>
    /// <param name="bytes">Bytes requested by the read</param>
    /// <param name="speed">Set to the speed in MiB/s when a new value is available, otherwise left unchanged</param>
    /// <param name="failed">The read failed, so its time counts but none of its bytes do</param>
    /// <returns><c>true</c> if <paramref name="speed" /> was updated</returns>
    bool UpdateSpeed(SpeedMeter meter, ulong bytes, ref double speed, bool failed)
    {
        if(failed) bytes = 0;

        _scannedBytes += bytes;

        return meter.Update(bytes, ref speed);
    }

    /// <summary>Aborts the running media scan</summary>
    public void Abort() => _aborted = true;

    /// <summary>Set when the scan has been aborted and the results are partial</summary>
    public bool Aborted => _aborted;

    /// <summary>Event raised when the progress bar is not longer needed</summary>
    public event EndProgressHandler EndProgress;

    /// <summary>Event raised when a progress bar is needed</summary>
    public event InitProgressHandler InitProgress;

    /// <summary>Event raised to report status updates</summary>
    public event UpdateStatusHandler UpdateStatus;

    /// <summary>Event raised to report a fatal error that stops the dumping operation and should call user's attention</summary>
    public event ErrorMessageHandler StoppingErrorMessage;

    /// <summary>Event raised to update the values of a determinate progress bar</summary>
    public event UpdateProgressHandler UpdateProgress;

    /// <summary>Event raised to update the status of an indeterminate progress bar</summary>
    public event PulseProgressHandler PulseProgress;

    /// <summary>Updates lists of time taken on scanning from the specified sector</summary>
    public event ScanTimeHandler ScanTime;

    /// <summary>Specified a number of blocks could not be read on scan</summary>
    public event ScanUnreadableHandler ScanUnreadable;

    /// <summary>Initializes a block map that's going to be filled with a media scan</summary>
    public event InitBlockMapHandler InitBlockMap;

    /// <summary>Sends the speed of scanning a specific sector</summary>
    public event ScanSpeedHandler ScanSpeed;
}