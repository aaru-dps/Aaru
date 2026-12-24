// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : KryoFlux.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Manages KryoFlux STREAM images.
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
using System.Linq;
using System.Diagnostics.CodeAnalysis;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;

namespace Aaru.Images;

/// <inheritdoc cref="IFluxImage" />
/// <summary>Implements reading KryoFlux flux images</summary>
[SuppressMessage("ReSharper", "InconsistentNaming")]
public sealed partial class KryoFlux : IWritableFluxImage
{
    const string MODULE_NAME = "KryoFlux plugin";

    SortedDictionary<byte, IFilter> _tracks;

    /// <summary>
    ///     What the KFInfo blocks of the set say: the device's and the host's, the first value of each key
    /// </summary>
    Dictionary<string, string> _kfInfo;

    List<(uint head, ushort track, List<string> problems)> _damaged;

    /// <summary>
    ///     Captures the device or the stream say are damaged: flux lost to buffering, no index, a stream that does not
    ///     add up, or clocks that disagree; each with what is wrong with it
    /// </summary>
    public IReadOnlyList<(uint head, ushort track, IReadOnlyList<string> problems)> DamagedCaptures =>
        _damaged?.Select(static d => (d.head, d.track, (IReadOnlyList<string>)d.problems)).ToList() ?? [];

    /// <summary>The stream files of the set, by track and then head</summary>
    public IReadOnlyList<string> StreamFiles { get; private set; } = [];

    /// <summary>
    ///     Name of the set, as its files are named: their common prefix and <c>*.raw</c>, or the folder that holds them
    /// </summary>
    public string SetName { get; private set; }

    List<TrackCapture> _trackCaptures;

    /// <summary>Path and name of the files of the set being written, up to the track number</summary>
    string _writingPrefix;

    /// <summary>The stream of each capture given to write, by track, head and capture</summary>
    SortedDictionary<(ushort track, uint head, uint capture), StreamToWrite> _streamsToWrite;

    /// <summary>What was given of the image being written, for the information blocks of its files</summary>
    ImageInfo _writingInfo;

    /// <summary>The hardware that read the image being written, for the information blocks of its files</summary>
    List<DumpHardware> _writingHardware;

    public KryoFlux() => _imageInfo = new ImageInfo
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
}