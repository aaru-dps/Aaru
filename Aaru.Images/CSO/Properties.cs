// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Properties.cs
// Author(s)      : Ricardo Escobar <348416+REscobar@users.noreply.github.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains properties for Cso and Zso compressed disc images.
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

using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Structs;
using System;
using System.Collections.Generic;
using Track = Aaru.CommonTypes.Structs.Track;
using Partition = Aaru.CommonTypes.Partition;

namespace Aaru.Images;

public partial class Cso
{
    #region IOpticalMediaImage Members

    private string _name = string.Empty;
    private string _format = string.Empty;

    /// <inheritdoc />
    // ReSharper disable once ConvertToAutoProperty
    public ImageInfo Info => _imageInfo;

    /// <inheritdoc />
    public string Name => _name ?? "CSO/ZSO compressed disc image";

    /// <inheritdoc />
    public Guid Id => new("B4E9E655-8B6D-4957-A0B0-95DE9A637548");

    /// <inheritdoc />
    public string Author => Authors.RicardoEscobar;

    /// <inheritdoc />
    public string Format => _format;

    /// <inheritdoc />
    public List<Partition> Partitions { get; private set; }

    /// <inheritdoc />
    public List<Track> Tracks { get; private set; }

    /// <inheritdoc />
    public List<Session> Sessions { get; private set; }

    /// <inheritdoc />
    public List<DumpHardware> DumpHardware => null;

    /// <inheritdoc />
    public Metadata AaruMetadata => null;

    #endregion
}