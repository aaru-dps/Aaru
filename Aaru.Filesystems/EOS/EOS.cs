// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : EOS.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Coleco Adam Elementary Operating System filesystem plugin.
//
// --[ Description ] ----------------------------------------------------------
//
//     Constructors and common variables for the Coleco Adam EOS filesystem plugin.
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
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the GNU
//     Lesser General Public License for more details.
//
//     You should have received a copy of the GNU Lesser General Public
//     License along with this library; if not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/


using System;
using System.Collections.Generic;
using System.Text;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Partition = Aaru.CommonTypes.Partition;

namespace Aaru.Filesystems;

// Information from the ADAM Technical Reference Manual (Coleco, 1984), the ADAM E.O.S. Programmer's Manual (updated
// by Eric Pearson) and the description of the Coleco Adam disk images in MAME (src/lib/formats/adam_dsk.cpp)
/// <inheritdoc />
/// <summary>Implements the filesystem of the Elementary Operating System (EOS) of the Coleco Adam</summary>
public sealed partial class EOS : IReadOnlyFilesystem
{
    const string MODULE_NAME = "EOS plugin";

    /// <summary>The end of the directory, telling the free space</summary>
    DirectoryEntry? _blocksLeft;
    Encoding _encoding;
    /// <summary>The files in the directory, by the name they are shown with, in directory order</summary>
    Dictionary<string, DirectoryEntry> _files;
    IMediaImage    _imagePlugin;
    BlockMapping   _mapping;
    bool           _mounted;
    Partition      _partition;
    FileSystemInfo _statFs;
    VolumeRecord   _volume;

    /// <inheritdoc />
    public FileSystem Metadata { get; private set; }

    /// <inheritdoc />
    public IEnumerable<(string name, Type type, string description)> SupportedOptions => [];

    /// <inheritdoc />
    public Dictionary<string, string> Namespaces => [];

#region IFilesystem Members

    /// <inheritdoc />
    public string Name => Localization.EOS_Name;

    /// <inheritdoc />
    public Guid Id => new("F661AC0D-B8B4-45E3-BB63-687F515D6DB4");

    /// <inheritdoc />
    public string Author => Authors.NataliaPortillo;

#endregion
}