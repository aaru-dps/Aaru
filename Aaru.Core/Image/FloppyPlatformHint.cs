// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FloppyPlatformHint.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Tells which machines a decoded floppy disk is of, from its filesystem.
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
using System.Linq;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Flux.Recovery;
using Aaru.Logging;

namespace Aaru.Core.Image;

/// <summary>
///     Which machines a decoded floppy disk is of, from the filesystem on it (plan R47): several machines use one
///     geometry, and the media type its geometry is known by may be another machine's
/// </summary>
public static class FloppyPlatformHint
{
    const string MODULE_NAME = "Floppy platform hint";

    /// <summary>Filesystems that are of some machines only, by plugin</summary>
    static readonly Dictionary<Guid, FloppyPlatform[]> _platforms = new()
    {
        // FAT: IBM PC, and the machines that took it for their disks
        [new Guid("33513B2C-0D26-0D2D-32C3-79D8611158E0")] =
        [
            FloppyPlatform.IbmPc, FloppyPlatform.Atari, FloppyPlatform.Nec, FloppyPlatform.Sharp
        ],

        // HPFS, HPOFS, NTFS, exFAT
        [new Guid("33513B2C-f590-4acb-8bf2-0b1d5e19dec5")] = [FloppyPlatform.IbmPc],
        [new Guid("1b72dcd5-d031-4757-8a9f-8d2fb18c59e2")] = [FloppyPlatform.IbmPc],
        [new Guid("33513B2C-1e6d-4d21-a660-0bbc789c3871")] = [FloppyPlatform.IbmPc],
        [new Guid("8271D088-1533-4CB3-AC28-D802B68BB95C")] = [FloppyPlatform.IbmPc],

        // Acorn ADFS
        [new Guid("BAFC1E50-9C64-4CD3-8400-80628CC27AFA")] = [FloppyPlatform.Acorn],

        // AmigaDOS, Smart File System, Professional File System, JXFS
        [new Guid("3c882400-208c-427d-a086-9119852a1bc7")] = [FloppyPlatform.Amiga],
        [new Guid("26550C19-3671-4A2D-BC2F-F20CEB7F48DC")] = [FloppyPlatform.Amiga],
        [new Guid("68DE769E-D957-406A-8AE4-3781CA8CDA77")] = [FloppyPlatform.Amiga],
        [new Guid("8E0A3C55-2F6B-4D1E-9A47-6C1B0F5D3E21")] = [FloppyPlatform.Amiga],

        // Commodore DOS
        [new Guid("D104744E-A376-450C-BAC0-1347C93F983B")] = [FloppyPlatform.Commodore],

        // Apple DOS, ProDOS, UCSD Pascal, MFS, HFS, HFS+, Lisa
        [new Guid("8658A1E9-B2E7-4BCC-9638-157A31B0A700")] = [FloppyPlatform.Apple],
        [new Guid("43874265-7B8A-4739-BCF7-07F80D5932BF")] = [FloppyPlatform.Apple],
        [new Guid("B0AC2CB5-72AA-473A-9200-270B5A2C2D53")] = [FloppyPlatform.Apple],
        [new Guid("36405F8D-0D26-4066-6538-5DBF5D065C3A")] = [FloppyPlatform.Apple],
        [new Guid("36405F8D-0D26-6ECC-0BBB-1D5225FF404F")] = [FloppyPlatform.Apple],
        [new Guid("36405F8D-0D26-6EBE-436F-62F0586B4F08")] = [FloppyPlatform.Apple],
        [new Guid("7E6034D1-D823-4248-A54D-239742B28391")] = [FloppyPlatform.Apple],

        // RT-11, Files-11
        [new Guid("DB3E2F98-8F98-463C-8126-E937843DA024")] = [FloppyPlatform.Dec],
        [new Guid("de20633c-8021-4384-aeb0-83b0df14491f")] = [FloppyPlatform.Dec],

        // CP/M is not here: it ran on almost any machine, and is found by guessing at its directory, which other
        // disks' sectors pass now and then (a Thomson disk did)

        // HP's Logical Interchange Format
        [new Guid("41535647-77A5-477B-9206-DA727ACDC704")] = [FloppyPlatform.Hp],

        // Coleco Adam's Elementary Operating System
        [new Guid("F661AC0D-B8B4-45E3-BB63-687F515D6DB4")] = [FloppyPlatform.Coleco],

        // MicroDOS (Electronika BK), Agat DOS: machines with no media types of their own
        [new Guid("9F9A364A-1A27-48A3-B730-7A7122000324")] = [FloppyPlatform.Generic],
        [new Guid("668E5039-9DDD-442A-BE1B-A315D6E38E26")] = [FloppyPlatform.Generic]
    };

    /// <summary>
    ///     The machines the filesystems found on a decoded floppy are of, the likeliest first; <c>null</c> if none is
    ///     found, or none tells a machine
    /// </summary>
    /// <param name="layout">The decoded disk, completed</param>
    /// <returns>The machines</returns>
    public static IReadOnlyCollection<FloppyPlatform> Of(FloppyLayout layout)
    {
        if(layout.UserSectors == 0 || layout.SectorSize == 0) return null;

        var image = new FloppyLayoutImage(layout);

        var partition = new CommonTypes.Partition
        {
            Start  = 0,
            Length = layout.UserSectors,
            Size   = layout.UserSectors * layout.SectorSize
        };

        List<string> found;

        try
        {
            Filesystems.Identify(image, out found, partition, true);
        }
        catch(Exception ex)
        {
            AaruLogging.Exception(ex, Localization.Core.Error_0, ex.Message);

            return null;
        }

        List<FloppyPlatform> platforms = [];

        foreach(string id in found)
        {
            if(!Guid.TryParse(id, out Guid guid) || !_platforms.TryGetValue(guid, out FloppyPlatform[] of)) continue;

            foreach(FloppyPlatform platform in of.Where(p => !platforms.Contains(p))) platforms.Add(platform);
        }

        AaruLogging.Debug(MODULE_NAME, "Filesystems {0}: {1}", string.Join(", ", found), string.Join(", ", platforms));

        return platforms.Count > 0 ? platforms : null;
    }

    /// <summary>
    ///     The machines a decoded floppy is of, from the filesystems on it and the data marks of its sectors: the user
    ///     defined marks F9 and FA, which only Western Digital's FM controllers write, are TRSDOS's, and tell a TRS-80
    ///     disk from a BBC Micro DFS one of the same geometry
    /// </summary>
    /// <param name="layout">The decoded disk, completed</param>
    /// <param name="tracks">Its tracks as decoded, with their sectors' tags</param>
    /// <returns>The machines, the likeliest first; <c>null</c> if nothing tells them</returns>
    public static IReadOnlyCollection<FloppyPlatform> Of(FloppyLayout layout, IEnumerable<FloppyTrack> tracks)
    {
        IReadOnlyCollection<FloppyPlatform> found = Of(layout);

        bool userMarks = tracks.Where(static t => t?.Tags is not null)
                               .SelectMany(static t => t.Tags.Values)
                               .Any(static tags => tags.TryGetValue(SectorTagType.FloppyDataMark, out byte[] mark) &&
                                                   mark is [USER_DATA_MARK_F9 or USER_DATA_MARK_FA]);

        if(!userMarks) return found;

        AaruLogging.Debug(MODULE_NAME, "User defined data marks: a TRS-80 disk");

        return [FloppyPlatform.Tandy, ..(found ?? []).Where(static p => p != FloppyPlatform.Tandy)];
    }

    /// <summary>User defined data marks of Western Digital's FM controllers, as TRSDOS writes</summary>
    const byte USER_DATA_MARK_F9 = 0xF9;

    /// <summary>User defined data mark, as <see cref="USER_DATA_MARK_F9" /></summary>
    const byte USER_DATA_MARK_FA = 0xFA;

    /// <summary>A floppy layout as an image filesystems can read: its user sectors, by address</summary>
    sealed class FloppyLayoutImage(FloppyLayout layout) : IMediaImage
    {
        /// <inheritdoc />
        public string Author => null;

        /// <inheritdoc />
        public CommonTypes.AaruMetadata.Metadata AaruMetadata => null;

        /// <inheritdoc />
        public List<CommonTypes.AaruMetadata.DumpHardware> DumpHardware => null;

        /// <inheritdoc />
        public string Format => "Floppy layout";

        /// <inheritdoc />
        public Guid Id => Guid.Empty;

        /// <inheritdoc />
        public CommonTypes.Structs.ImageInfo Info { get; } = new()
        {
            Sectors           = layout.UserSectors,
            SectorSize        = layout.SectorSize,
            MediaType         = MediaType.Unknown,
            MetadataMediaType = MetadataMediaType.BlockMedia
        };

        /// <inheritdoc />
        public string Name => "Floppy layout";

        /// <inheritdoc />
        public bool Identify(IFilter imageFilter) => false;

        /// <inheritdoc />
        public ErrorNumber Open(IFilter imageFilter) => ErrorNumber.NotSupported;

        /// <inheritdoc />
        public ErrorNumber ReadMediaTag(MediaTagType tag, out byte[] buffer)
        {
            buffer = null;

            return ErrorNumber.NotSupported;
        }

        /// <inheritdoc />
        public ErrorNumber ReadSector(ulong sectorAddress, bool negative, out byte[] buffer,
                                      out SectorStatus sectorStatus) =>
            layout.ReadSector(sectorAddress, negative, out buffer, out sectorStatus);

        /// <inheritdoc />
        public ErrorNumber ReadSectorLong(ulong sectorAddress, bool negative, out byte[] buffer,
                                          out SectorStatus sectorStatus) =>
            layout.ReadSectorLong(sectorAddress, negative, out buffer, out sectorStatus);

        /// <inheritdoc />
        public ErrorNumber ReadSectors(ulong              sectorAddress, bool negative, uint length, out byte[] buffer,
                                       out SectorStatus[] sectorStatus) =>
            layout.ReadSectors(sectorAddress, negative, length, out buffer, out sectorStatus);

        /// <inheritdoc />
        public ErrorNumber ReadSectorsLong(ulong              sectorAddress, bool negative, uint length,
                                           out byte[]         buffer,
                                           out SectorStatus[] sectorStatus) =>
            layout.ReadSectorsLong(sectorAddress, negative, length, out buffer, out sectorStatus);

        /// <inheritdoc />
        public ErrorNumber ReadSectorsTag(ulong      sectorAddress, bool negative, uint length, SectorTagType tag,
                                          out byte[] buffer) =>
            layout.ReadSectorsTag(sectorAddress, negative, length, tag, out buffer);

        /// <inheritdoc />
        public ErrorNumber ReadSectorTag(ulong sectorAddress, bool negative, SectorTagType tag, out byte[] buffer) =>
            layout.ReadSectorTag(sectorAddress, negative, tag, out buffer);
    }
}