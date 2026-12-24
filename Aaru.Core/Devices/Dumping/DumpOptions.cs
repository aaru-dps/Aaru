// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DumpOptions.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     What a dump does.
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

using System.Collections.Generic;
using System.Text;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Metadata;
using Aaru.Core.Logging;

namespace Aaru.Core.Devices.Dumping;

/// <summary>What a dump does: every parameter of <see cref="Dump" /> but the device and the output image</summary>
public struct DumpOptions
{
    /// <summary>Creates the options with their defaults</summary>
    public DumpOptions() { }

    /// <summary>Should resume?</summary>
    public bool DoResume;

    /// <summary>Path to the device</summary>
    public string DevicePath;

    /// <summary>How many times to retry, <c>null</c> to decide automatically</summary>
    public ushort? RetryPasses;

    /// <summary>Maximum retry passes when deciding automatically</summary>
    public ushort MaxRetryPasses;

    /// <summary>
    ///     Most minutes of drive time worth spending to recover a sector when deciding the retry passes automatically,
    ///     0 to not consider drive time
    /// </summary>
    public ushort RetryMinutesPerSector;

    /// <summary>Force to continue dump whenever possible</summary>
    public bool Force;

    /// <summary>Dump long sectors</summary>
    public bool DumpRaw;

    /// <summary>Store whatever data the drive returned on error</summary>
    public bool Persistent;

    /// <summary>Stop dump on first error</summary>
    public bool StopOnError;

    /// <summary>Information for dump resuming</summary>
    public Resume Resume;

    /// <summary>Encoding to use when analyzing dump</summary>
    public Encoding Encoding;

    /// <summary>Prefix for output log files</summary>
    public string OutputPrefix;

    /// <summary>Path to output file</summary>
    public string OutputPath;

    /// <summary>Formats to pass to output file plugin</summary>
    public Dictionary<string, string> FormatOptions;

    /// <summary>Sidecar to store in dumped image</summary>
    public Metadata PreSidecar;

    /// <summary>How many sectors to skip reading on error</summary>
    public uint Skip;

    /// <summary>Create metadata sidecar after dump?</summary>
    public bool Metadata;

    /// <summary>Trim errors from skipped sectors</summary>
    public bool Trim;

    /// <summary>Try to read and dump as much first track pregap as possible</summary>
    public bool DumpFirstTrackPregap;

    /// <summary>Fix audio offset</summary>
    public bool FixOffset;

    /// <summary>Debug mode</summary>
    public bool Debug;

    /// <summary>Desired subchannel to save to image</summary>
    public DumpSubchannel Subchannel;

    /// <summary>Desired drive speed</summary>
    public int Speed;

    /// <summary>@private</summary>
    public bool Private;

    /// <summary>Fix subchannel position (save where it says it belongs)</summary>
    public bool FixSubchannelPosition;

    /// <summary>Retry reading incorrect or missing subchannels</summary>
    public bool RetrySubchannel;

    /// <summary>Try to fix subchannel errors (but not Q CRC)</summary>
    public bool FixSubchannel;

    /// <summary>Try to fix subchannel Q CRC errors</summary>
    public bool FixSubchannelCrc;

    /// <summary>Skip gap between CD-i Ready hidden track and track 1 audio</summary>
    public bool SkipCdireadyHole;

    /// <summary>Error log</summary>
    public ErrorLog ErrorLog;

    /// <summary>Generate missing subchannels</summary>
    public bool GenerateSubchannels;

    /// <summary>Number of maximum blocks to be read at once (can be overriden by database)</summary>
    public uint MaximumReadable;

    /// <summary>
    ///     If MMC/SD does not support CMD23, use OS buffered reads instead of multiple single block
    ///     commands
    /// </summary>
    public bool UseBufferedReads;

    /// <summary>Store encrypted data as is</summary>
    public bool StoreEncrypted;

    /// <summary>Dump DVD CSS title keys</summary>
    public bool TitleKeys;

    /// <summary>How many CD-R(W) run end sectors to ignore and regenerate</summary>
    public uint IgnoreCdrRunOuts;

    /// <summary>If set to <c>true</c> creates a graph of the dump.</summary>
    public bool CreateGraph;

    /// <summary>Dimensions of graph in pixels for a square</summary>
    public uint Dimensions;

    /// <summary>Check sectors integrity before writing to image</summary>
    public bool Paranoia;

    /// <summary>Try to fix sectors integrity</summary>
    public bool CureParanoia;

    /// <summary>When dumping Wii (WOD), skip partition AES decryption and store encrypted data</summary>
    public bool BypassWiiDecryption;

    /// <summary>Start error retrying in reverse</summary>
    public bool StartReverse;

    /// <summary>Error recovery level</summary>
    public int ErrorRecovery;

    /// <summary>Use hyper speed</summary>
    public bool HyperSpeed;

    /// <summary>Use ludicrous speed</summary>
    public bool LudicrousSpeed;

    /// <summary>Dump the lead-out</summary>
    public bool Leadout;

    /// <summary>Do not trim nor retry sectors 800 to 10000, typically used by SafeDisc</summary>
    public bool SkipSafedisc;

    /// <summary>Sector ranges, both ends included, that must not be trimmed nor retried</summary>
    public List<(ulong Start, ulong End)> NoRetrySectors;

    /// <summary>Repair audio sectors the drive concealed using C2 pointers</summary>
    public bool C2Repair = true;

    /// <summary>Measure Data Position Measurement of optical discs after dumping them</summary>
    public bool Dpm = true;

    /// <summary>Read the CD-TEXT from the lead-in of CDs</summary>
    public bool CdText = true;

    /// <summary>Re-read the source after dumping and compare it with the image</summary>
    public bool RereadVerify;

    /// <summary>What a floppy dump reads, when the device is a board that dumps floppy disks</summary>
    public FloppyDumpOptions Floppy;

    /// <summary>Manufacturer of the floppy drive behind a board, which can not report it</summary>
    public string DriveManufacturer;

    /// <summary>Model of the floppy drive behind a board</summary>
    public string DriveModel;

    /// <summary>Serial number of the floppy drive behind a board</summary>
    public string DriveSerial;

    /// <summary>Size of the floppy drive behind a board</summary>
    public FloppyDriveType DriveType;
}