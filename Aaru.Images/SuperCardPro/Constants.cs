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
//     Contains constants for SuperCardPro flux images.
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

namespace Aaru.Images;

public sealed partial class SuperCardPro
{
    /// <summary>Per SCP spec: extension footer revision, 1.6, the image format version that added it</summary>
    const byte FOOTER_REVISION = 0x16;
    /// <summary>SuperCardPro footer signature: "FPCS"</summary>
    const uint FOOTER_SIGNATURE = 0x53435046;

    /// <summary>
    ///     Sub-track of a half-track. Sub-tracks are quarter steps, as A2R gives them for Apple II disks, so
    ///     half-tracks convert between both formats.
    /// </summary>
    const byte HALF_TRACK_SUB_TRACK = 2;

    /// <summary>SuperCardPro device default capture resolution: 25 nanoseconds.</summary>
    const ushort DEFAULT_RESOLUTION = 25000;
    /// <summary>SuperCardPro format full (with track offsets) header length.</summary>
    const uint FULL_HEADER_OFFSET = 0x2b0;
    /// <summary>SuperCardPro format header length (without track offsets).</summary>
    const byte HEADER_OFFSET = 0x10;

    /// <summary>Per SCP spec: Extended mode TDH table offset (when FLAGS bit 6 is set)</summary>
    const uint EXTENDED_MODE_TDH_OFFSET = 0x80;

    /// <summary>Per SCP spec: Extended mode reserved bytes size (bytes 0x10-0x7F when FLAGS bit 6 is set)</summary>
    const uint EXTENDED_MODE_RESERVED_SIZE = 0x70;
    /// <summary>SuperCardPro header signature: "SCP"</summary>
    readonly byte[] _scpSignature = "SCP"u8.ToArray();
    /// <summary>SuperCardPro track header signature: "TRK"</summary>
    readonly byte[] _trkSignature = "TRK"u8.ToArray();
}