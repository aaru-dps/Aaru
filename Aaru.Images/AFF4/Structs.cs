// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Structs.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains structures for AFF4 images.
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

namespace Aaru.Images;

public sealed partial class Aff4
{
    /// <summary>A member of the ZIP container</summary>
    struct ZipMember
    {
        public ushort Method;
        public ulong  CompressedSize;
        public ulong  UncompressedSize;
        public ulong  LocalHeaderOffset;
        /// <summary>Offset of the member data, found from the local header when first needed</summary>
        public long DataOffset;
    }

    /// <summary>A range of the image mapped to a range of a target</summary>
    readonly struct MapEntry
    {
        public readonly ulong MappedOffset;
        public readonly ulong Length;
        public readonly ulong TargetOffset;
        public readonly int   Target;

        public MapEntry(ulong mappedOffset, ulong length, ulong targetOffset, int target)
        {
            MappedOffset = mappedOffset;
            Length       = length;
            TargetOffset = targetOffset;
            Target       = target;
        }
    }

    /// <summary>Where the data of a map target comes from</summary>
    readonly struct Target
    {
        public readonly TargetKind Kind;
        /// <summary>Byte the target repeats, for <see cref="TargetKind.Repeat" /></summary>
        public readonly byte Fill;
        /// <summary>Index in <see cref="_imageStreams" />, for <see cref="TargetKind.Stream" /></summary>
        public readonly int Stream;

        public Target(TargetKind kind, byte fill, int stream)
        {
            Kind   = kind;
            Fill   = fill;
            Stream = stream;
        }
    }

    /// <summary>A stream of compressed chunks stored in bevies</summary>
    sealed class ImageStream
    {
        /// <summary>Chunk offsets and lengths of each loaded bevy, <c>null</c> when the bevy is missing</summary>
        public readonly Dictionary<ulong, (string member, ulong[] offsets, uint[] lengths)?> Bevies = [];
        public uint   ChunkSize;
        public uint   ChunksInSegment;
        public Codec  Codec;
        public ulong  Size;
        public string Urn;
        /// <summary>Hashes of the stream contents stored in the metadata</summary>
        public List<string> Hashes;
    }
}