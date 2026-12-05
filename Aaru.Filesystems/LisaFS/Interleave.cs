// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Interleave.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Apple Lisa filesystem plugin.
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
using Aaru.Decoders;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Filesystems;

public sealed partial class LisaFS
{
    /// <summary>
    ///     Where the Lisa OS puts each block of a 16-block track of a ProFile: its ProFile driver remaps the low 4 bits of
    ///     every block number (LDPROF's intertabl), the Widget driver does not
    /// </summary>
    static readonly byte[] _profileInterleave = [0, 5, 10, 15, 4, 9, 14, 3, 8, 13, 2, 7, 12, 1, 6, 11];

    /// <summary>Gets the device sector that holds a block of a volume interleaved as the Lisa OS does on a ProFile</summary>
    /// <param name="block">Block of the volume</param>
    /// <param name="sectors">Sectors in the device</param>
    /// <returns>Device sector</returns>
    static ulong InterleaveBlock(ulong block, ulong sectors)
    {
        ulong track = block & ~0xFUL;

        // A track that is not whole is never reached by the Lisa OS, leave it as is
        if(track + 16 > sectors) return block;

        return track | _profileInterleave[block & 0xF];
    }

    /// <summary>
    ///     Searches the MDDF in the first blocks of the device, as the Lisa OS does, first in device order and then in
    ///     the order the Lisa OS uses on a ProFile, and checks it
    /// </summary>
    /// <param name="image">Media image</param>
    /// <param name="tagType">Sector tag type the image reports the Lisa tags as</param>
    /// <param name="interleaved">Whether the volume is interleaved as on a ProFile</param>
    /// <param name="mddfBlock">Block where the MDDF is</param>
    /// <param name="volumePrefix">Blocks before the volume, -1 if there is no boot loader</param>
    /// <param name="mddfSector">Contents of the MDDF</param>
    /// <param name="tagSize">Size of the sector tags</param>
    /// <returns><c>true</c> if a correct MDDF was found, <c>false</c> otherwise</returns>
    static bool FindMddf(IMediaImage image, SectorTagType tagType, out bool interleaved, out ulong mddfBlock,
                         out int volumePrefix, out byte[] mddfSector, out int tagSize)
    {
        interleaved = false;

        if(FindMddf(image, tagType, false, out mddfBlock, out volumePrefix, out mddfSector, out tagSize)) return true;

        interleaved = true;

        return FindMddf(image, tagType, true, out mddfBlock, out volumePrefix, out mddfSector, out tagSize);
    }

    static bool FindMddf(IMediaImage image, SectorTagType tagType, bool interleaved, out ulong mddfBlock,
                         out int volumePrefix, out byte[] mddfSector, out int tagSize)
    {
        mddfBlock    = 0;
        volumePrefix = -1;
        mddfSector   = null;
        tagSize      = 0;

        AaruLogging.Debug(MODULE_NAME, "interleaved = {0}", interleaved);

        // LisaOS searches sectors until tag tells MDDF resides there, so we'll search 100 sectors
        for(ulong i = 0; i < 100; i++)
        {
            ulong       sector = interleaved ? InterleaveBlock(i, image.Info.Sectors) : i;
            ErrorNumber errno  = image.ReadSectorTag(sector, false, tagType, out byte[] tag);

            if(errno != ErrorNumber.NoError) continue;

            DecodeTag(tag, tagType, out LisaTag.PriamTag searchTag);

            AaruLogging.Debug(MODULE_NAME, Localization.Sector_0_file_ID_1, i, searchTag.FileId);

            if(volumePrefix == -1 && searchTag.FileId == FILEID_LOADER_SIGNED) volumePrefix = (int)i - 1;

            if(searchTag.FileId != FILEID_MDDF) continue;

            errno = image.ReadSector(sector, false, out byte[] data, out _);

            if(errno != ErrorNumber.NoError) continue;

            var mddf = new MDDF
            {
                mddf_block                   = BigEndianBitConverter.ToUInt32(data, 0x6C),
                volsize_minus_one            = BigEndianBitConverter.ToUInt32(data, 0x70),
                volsize_minus_mddf_minus_one = BigEndianBitConverter.ToUInt32(data, 0x74),
                vol_size                     = BigEndianBitConverter.ToUInt32(data, 0x78),
                blocksize                    = BigEndianBitConverter.ToUInt16(data, 0x7C),
                datasize                     = BigEndianBitConverter.ToUInt16(data, 0x7E)
            };

            AaruLogging.Debug(MODULE_NAME, Localization.Current_sector_0, i);
            AaruLogging.Debug(MODULE_NAME, "mddf.mddf_block = {0}",       mddf.mddf_block);
            AaruLogging.Debug(MODULE_NAME, "Disk size = {0} sectors",     image.Info.Sectors);
            AaruLogging.Debug(MODULE_NAME, "mddf.vol_size = {0} sectors", mddf.vol_size);
            AaruLogging.Debug(MODULE_NAME, "mddf.vol_size - 1 = {0}",     mddf.volsize_minus_one);

            AaruLogging.Debug(MODULE_NAME,
                              "mddf.vol_size - mddf.mddf_block -1 = {0}",
                              mddf.volsize_minus_mddf_minus_one);

            AaruLogging.Debug(MODULE_NAME, "Disk sector = {0} bytes",    image.Info.SectorSize);
            AaruLogging.Debug(MODULE_NAME, "mddf.blocksize = {0} bytes", mddf.blocksize);
            AaruLogging.Debug(MODULE_NAME, "mddf.datasize = {0} bytes",  mddf.datasize);

            if(mddf.mddf_block             != (long)i - volumePrefix                            ||
               mddf.vol_size               > image.Info.Sectors                                 ||
               mddf.vol_size - 1           != mddf.volsize_minus_one                            ||
               mddf.vol_size - (long)i - 1 != mddf.volsize_minus_mddf_minus_one - volumePrefix ||
               mddf.datasize               > mddf.blocksize                                     ||
               mddf.blocksize              < image.Info.SectorSize                              ||
               mddf.datasize               != image.Info.SectorSize)
            {
                AaruLogging.Debug(MODULE_NAME, Localization.Incorrect_MDDF_found);

                return false;
            }

            mddfBlock  = i;
            mddfSector = data;
            tagSize    = tag.Length;

            return true;
        }

        return false;
    }
}