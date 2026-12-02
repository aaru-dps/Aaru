// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Scrambled.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : CompactDisc dumping.
//
// --[ Description ] ----------------------------------------------------------
//
//     Reads scrambled CompactDisc sectors with OmniDrive, Plextor's READ CD-DA
//     or reading them as audio with READ CD.
//
// --[ License ] --------------------------------------------------------------
//
//     This program is free software: you can redistribute it and/or modify
//     it under the terms of the GNU General Public License as
//     published by the Free Software Foundation, either version 3 of the
//     License, or (at your option) any later version.
//
//     This program is distributed in the hope that it will be useful,
//     but WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//     GNU General Public License for more details.
//
//     You should have received a copy of the GNU General Public License
//     along with this program.  If not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;
using Aaru.Devices;
using Aaru.Logging;
using Track = Aaru.CommonTypes.Structs.Track;

namespace Aaru.Core.Devices.Dumping;

partial class Dump
{
    /// <summary>
    ///     Reads scrambled sectors, with subchannel, from an OmniDrive or, in raw mode, using Plextor's D8h READ CD-DA
    ///     command or reading them as audio with READ CD. All return the 2352 bytes of the main channel followed by the
    ///     subchannel for each sector.
    /// </summary>
    /// <param name="cmdBuf">Data buffer</param>
    /// <param name="senseBuf">Sense buffer</param>
    /// <param name="firstSectorToRead">First sector to read</param>
    /// <param name="blocksToRead">How many sectors to read</param>
    /// <param name="blockSize">Sector size in bytes, including subchannel</param>
    /// <param name="cmdDuration">Time spent sending commands to the drive</param>
    /// <returns><c>true</c> if an error occured, <c>false</c> otherwise</returns>
    bool ReadCdScrambled(out byte[] cmdBuf, out ReadOnlySpan<byte> senseBuf, uint firstSectorToRead, uint blocksToRead,
                         uint       blockSize, out double cmdDuration)
    {
        if(_omnidrive)
        {
            return _dev.OmniDriveReadCd(out cmdBuf,
                                        out senseBuf,
                                        firstSectorToRead,
                                        blocksToRead,
                                        _dev.Timeout,
                                        out cmdDuration);
        }

        if(_readCdRaw)
        {
            return ReadCdAsAudio(out cmdBuf,
                                 out senseBuf,
                                 firstSectorToRead,
                                 blocksToRead,
                                 blockSize,
                                 MmcErrorField.None,
                                 out cmdDuration);
        }

        return ReadPlextorWithSubchannel(out cmdBuf,
                                         out senseBuf,
                                         firstSectorToRead,
                                         blockSize,
                                         blocksToRead,
                                         _plextorRawSubchannel,
                                         out cmdDuration);
    }

    /// <summary>
    ///     Reads scrambled sectors with C2 error pointers and subchannel, in the layout probed by
    ///     <see cref="DetectC2Layout" />. Only an OmniDrive and READ CD can return C2 pointers.
    /// </summary>
    /// <param name="cmdBuf">Data buffer</param>
    /// <param name="senseBuf">Sense buffer</param>
    /// <param name="firstSectorToRead">First sector to read</param>
    /// <param name="blocksToRead">How many sectors to read</param>
    /// <param name="fua">Force reading from the disc instead of the cache, when the drive supports it</param>
    /// <param name="cmdDuration">Time spent sending commands to the drive</param>
    /// <returns><c>true</c> if an error occured or C2 cannot be read, <c>false</c> otherwise</returns>
    bool ReadCdScrambledWithC2(out byte[] cmdBuf, out ReadOnlySpan<byte> senseBuf, uint firstSectorToRead,
                               uint       blocksToRead, bool fua, out double cmdDuration)
    {
        if(_omnidrive)
        {
            return _dev.OmniDriveReadCdWithC2(out cmdBuf,
                                              out senseBuf,
                                              firstSectorToRead,
                                              blocksToRead,
                                              _dev.Timeout,
                                              out cmdDuration,
                                              fua);
        }

        if(_readCdRaw && _c2Supported)
        {
            return ReadCdAsAudio(out cmdBuf,
                                 out senseBuf,
                                 firstSectorToRead,
                                 blocksToRead,
                                 _c2BlockSize,
                                 MmcErrorField.C2Pointers,
                                 out cmdDuration);
        }

        cmdBuf      = null;
        senseBuf    = null;
        cmdDuration = 0;

        return true;
    }

    /// <summary>
    ///     Reads sectors as audio with READ CD, so drives that support it return data sectors scrambled. A data sector
    ///     still in the drive cache from a data mode read comes back descrambled instead, so when that happens the
    ///     cache is evicted and the sectors read again.
    /// </summary>
    /// <param name="cmdBuf">Data buffer</param>
    /// <param name="senseBuf">Sense buffer</param>
    /// <param name="firstSectorToRead">First sector to read</param>
    /// <param name="blocksToRead">How many sectors to read</param>
    /// <param name="blockSize">Sector size in bytes, including C2 pointers and subchannel</param>
    /// <param name="errorField">Whether to return C2 pointers</param>
    /// <param name="cmdDuration">Time spent sending commands to the drive</param>
    /// <returns><c>true</c> if an error occured, <c>false</c> otherwise</returns>
    bool ReadCdAsAudio(out byte[] cmdBuf, out ReadOnlySpan<byte> senseBuf, uint firstSectorToRead, uint blocksToRead,
                       uint       blockSize, MmcErrorField errorField, out double cmdDuration)
    {
        bool sense = _dev.ReadCd(out cmdBuf,
                                 out senseBuf,
                                 firstSectorToRead,
                                 blockSize,
                                 blocksToRead,
                                 MmcSectorTypes.Cdda,
                                 false,
                                 false,
                                 false,
                                 MmcHeaderCodes.None,
                                 true,
                                 false,
                                 errorField,
                                 _readCdRawSubchannel,
                                 _dev.Timeout,
                                 out cmdDuration);

        if(sense || _dev.Error || !HasCachedDataSectors(cmdBuf, blocksToRead, blockSize)) return sense;

        AaruLogging.Debug(MODULE_NAME, Localization.Core.Sectors_from_0_returned_from_cache_evicting, firstSectorToRead);

        EvictCachedFar(firstSectorToRead);

        sense = _dev.ReadCd(out cmdBuf,
                            out senseBuf,
                            firstSectorToRead,
                            blockSize,
                            blocksToRead,
                            MmcSectorTypes.Cdda,
                            false,
                            false,
                            false,
                            MmcHeaderCodes.None,
                            true,
                            false,
                            errorField,
                            _readCdRawSubchannel,
                            _dev.Timeout,
                            out double secondDuration);

        cmdDuration += secondDuration;

        return sense;
    }

    /// <summary>
    ///     Checks if any sector read as audio came back as descrambled data, meaning it was returned from the drive
    ///     cache instead of being read from the disc
    /// </summary>
    /// <param name="cmdBuf">Data buffer</param>
    /// <param name="blocks">How many sectors are in the buffer</param>
    /// <param name="blockSize">Sector size in bytes, including C2 pointers and subchannel</param>
    /// <returns><c>true</c> if a descrambled data sector was found, <c>false</c> otherwise</returns>
    static bool HasCachedDataSectors(byte[] cmdBuf, uint blocks, uint blockSize)
    {
        if(cmdBuf is null) return false;

        var sector = new byte[2352];

        for(uint b = 0; b < blocks; b++)
        {
            if((b + 1) * blockSize > cmdBuf.Length) break;

            Array.Copy(cmdBuf, b * blockSize, sector, 0, 2352);

            if(IsData(sector)) return true;
        }

        return false;
    }

    /// <summary>
    ///     Evicts the drive cache reading in data mode at the end of the disc farthest from the specified sector, so the
    ///     sectors read to evict it have long left the cache when the dump reaches them
    /// </summary>
    /// <param name="lba">Sector that is going to be read scrambled</param>
    void EvictCachedFar(uint lba)
    {
        const long evictedSectors = 1008;

        // Sectors before 0 are addressed wrapping around, treat them as the start of the disc
        long position = lba >= 0xFFFF0000 ? 0 : lba;
        long start    = position < _cdLastSector / 2 ? Math.Max(0, _cdLastSector + 1 - evictedSectors) : 0;

        Media.Info.CompactDisc.EvictCdCache(_dev, (uint)start);
    }

    /// <summary>
    ///     Checks that the drive returns data sectors scrambled when reading them as audio with READ CD, as required to
    ///     dump them raw
    /// </summary>
    /// <param name="dataTrack">A data track of the disc</param>
    /// <returns><c>true</c> if a scrambled data sector was found where expected, <c>false</c> otherwise</returns>
    bool ProbeReadCdScrambled(Track dataTrack)
    {
        const uint sectorSize = 2352;
        const uint probeCount = 3;

        // Ensure to be out of the pregap, or multi-session discs give funny values
        var wantedLba = (uint)(dataTrack.StartSector + 151);

        // The sectors may have just been read in data mode to calculate the offset
        EvictCachedFar(wantedLba);

        bool sense = _dev.ReadCd(out byte[] cmdBuf,
                                 out _,
                                 wantedLba,
                                 sectorSize,
                                 probeCount,
                                 MmcSectorTypes.Cdda,
                                 false,
                                 false,
                                 false,
                                 MmcHeaderCodes.None,
                                 true,
                                 false,
                                 MmcErrorField.None,
                                 MmcSubchannel.None,
                                 _dev.Timeout,
                                 out _);

        if(sense || _dev.Error || cmdBuf is null || cmdBuf.Length < sectorSize * probeCount) return false;

        var sector = new byte[sectorSize];

        for(uint i = 0; i < probeCount; i++)
        {
            Array.Copy(cmdBuf, sectorSize * i, sector, 0, sectorSize);

            if(IsScrambledData(sector, (int)(wantedLba + i), out _)) return true;
        }

        return false;
    }
}