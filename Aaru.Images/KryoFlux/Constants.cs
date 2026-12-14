// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Constants.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains constants for KryoFlux STREAM images.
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

using System.Diagnostics.CodeAnalysis;

namespace Aaru.Images;

[SuppressMessage("ReSharper", "UnusedMember.Local")]
public sealed partial class KryoFlux
{
    const string HOST_DATE  = "host_date";
    const string HOST_TIME  = "host_time";
    const string KF_NAME    = "name";
    const string KF_VERSION = "version";
    const string KF_DATE    = "date";
    const string KF_TIME    = "time";
    const string KF_HW_ID   = "hwid";
    const string KF_HW_RV   = "hwrv";
    const string KF_SCK     = "sck";
    const string KF_ICK     = "ick";

    // Per KryoFlux spec: Clock frequencies for current hardware
    // mck = Master Clock Frequency = ((18432000 * 73) / 14) / 2
    // sck = Sample Frequency = mck / 2
    // ick = Index Frequency = mck / 16
    const double MCK = (18432000.0 * 73.0 / 14.0) / 2.0;
    const double SCK = MCK / 2.0;
    const double ICK = MCK / 16.0;

    /// <summary>Stream end result: the stream was read whole</summary>
    const uint STREAM_END_OK = 0;
    /// <summary>Stream end result: the device could not send the flux fast enough, some was lost</summary>
    const uint STREAM_END_BUFFERING = 1;
    /// <summary>Stream end result: the device found no index pulse</summary>
    const uint STREAM_END_NO_INDEX = 2;

    /// <summary>Share by which a revolution's length may differ between the sample and the index clocks</summary>
    const double INDEX_CLOCK_TOLERANCE = 0.001;

    /// <summary>Tracks past the last one with sectors a dump may hold, looked through from the end</summary>
    const int MAX_BLANK_TRACKS = 8;

    /// <summary>Sample clock as DTC writes it in the KryoFlux information</summary>
    const string SCK_TEXT = "24027428.5714285";
    /// <summary>Index clock as DTC writes it in the KryoFlux information</summary>
    const string ICK_TEXT = "3003428.5714285625";

    /// <summary>
    ///     Bytes of stream the device sends in each transfer: the out-of-band blocks of index pulses and the stream
    ///     information follow each one
    /// </summary>
    const int TRANSFER_SIZE = 32756;

    /// <summary>
    ///     Bytes of a transfer flux blocks may start in: a block that starts in its last three bytes goes into the next
    ///     transfer, and a NOP fills the transfer after the last block, so none crosses into the out-of-band blocks
    /// </summary>
    const int TRANSFER_FLUX_SIZE = TRANSFER_SIZE - 3;

    /// <summary>Highest track number the two digits of a stream file name hold</summary>
    const int MAX_WRITABLE_TRACK = 99;
}