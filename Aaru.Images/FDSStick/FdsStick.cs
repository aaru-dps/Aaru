// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FdsStick.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Manages FDSStick flux dumps of Famicom Disk System disks.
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

using System.Collections.Generic;
using System.IO;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;

namespace Aaru.Images;

/// <inheritdoc cref="Aaru.CommonTypes.Interfaces.IFluxImage" />
/// <summary>
///     Implements reading the flux dumps of Famicom Disk System disks made with loopy's FDSStick and the
///     devices of its family: one file per side, named with the side's letter. A <c>.raw</c> file holds each interval
///     between flux transitions in one byte, in ticks of the device's sample clock, 6 MHz (its 48 MHz clock) or 9 MHz
///     (72 MHz); a raw03 file holds the same intervals sorted into the three lengths of the code, four in a byte. A
///     side is read once from its start to its end: each is a capture whose index marks its start and its end.
/// </summary>
public sealed partial class FdsStick : IFluxImage
{
    const string MODULE_NAME = "FDSStick plugin";
    ImageInfo    _imageInfo;

    /// <summary>Sides read, by side number</summary>
    SortedDictionary<int, SideCapture> _sides;

    public FdsStick() => _imageInfo = new ImageInfo
    {
        ReadableSectorTags    = [],
        ReadableMediaTags     = [],
        HasPartitions         = false,
        HasSessions           = false,
        Version               = null,
        Application           = null,
        ApplicationVersion    = null,
        Creator               = null,
        Comments              = null,
        MediaManufacturer     = null,
        MediaModel            = null,
        MediaSerialNumber     = null,
        MediaBarcode          = null,
        MediaPartNumber       = null,
        MediaSequence         = 0,
        LastMediaSequence     = 0,
        DriveManufacturer     = null,
        DriveModel            = null,
        DriveSerialNumber     = null,
        DriveFirmwareRevision = null
    };

    /// <summary>The flux of a side</summary>
    sealed class SideCapture
    {
        /// <summary>Picoseconds per tick</summary>
        public ulong Resolution;
        /// <summary>Intervals between transitions, in ticks</summary>
        public uint[] Ticks;
    }
}