// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Backing.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Reads the backing file of differencing QEMU Enhanced Disk images.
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

using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Logging;

namespace Aaru.Images;

public sealed partial class Qed
{
    /// <summary>Opens the backing file of a differencing image, as QEMU's bdrv_qed_do_open does</summary>
    /// <param name="imageFilter">Filter of this image, backing filenames are relative to its folder</param>
    /// <param name="stream">Stream of this image</param>
    ErrorNumber OpenBackingFile(IFilter imageFilter, System.IO.Stream stream)
    {
        if((ulong)_qHdr.backing_filename_offset + _qHdr.backing_filename_size >
           (ulong)_qHdr.cluster_size * _qHdr.header_size)
        {
            AaruLogging.Error(Localization.Backing_filename_is_outside_the_header);

            return ErrorNumber.InvalidArgument;
        }

        if(_qHdr.backing_filename_size >= MAX_BACKING_FILENAME)
        {
            AaruLogging.Error(Localization.Backing_filename_is_too_long);

            return ErrorNumber.InvalidArgument;
        }

        string backingFilename =
            QemuBackingFile.ReadFilename(stream, _qHdr.backing_filename_offset, _qHdr.backing_filename_size);

        AaruLogging.Debug(MODULE_NAME, Localization.Backing_file_0, backingFilename);

        // QED_F_BACKING_FORMAT_NO_PROBE means the backing file is raw, otherwise QEMU probes its format
        return QemuBackingFile.Open(imageFilter,
                                    backingFilename,
                                    (_qHdr.features & QED_FEATURE_RAW_BACKING) == QED_FEATURE_RAW_BACKING,
                                    out _backing);
    }
}