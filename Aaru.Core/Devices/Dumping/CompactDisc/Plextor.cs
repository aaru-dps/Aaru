// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Plextor.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : CompactDisc dumping.
//
// --[ Description ] ----------------------------------------------------------
//
//     Enables reading subchannel using Plextor vendor command.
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
using Track = Aaru.CommonTypes.Structs.Track;

namespace Aaru.Core.Devices.Dumping;

partial class Dump
{
    /// <summary>Reads a sector using Plextor's D8h READ CDDA command with subchannel</summary>
    /// <param name="cmdBuf">Data buffer</param>
    /// <param name="senseBuf">Sense buffer</param>
    /// <param name="firstSectorToRead">Fix sector to read</param>
    /// <param name="blockSize">Sector size in bytes</param>
    /// <param name="blocksToRead">How many sectors to read</param>
    /// <param name="supportedPlextorSubchannel">Supported subchannel type</param>
    /// <param name="cmdDuration">Time spent sending commands to the drive</param>
    /// <returns><c>true</c> if an error occured, <c>false</c> otherwise</returns>
    bool ReadPlextorWithSubchannel(out byte[] cmdBuf, out ReadOnlySpan<byte> senseBuf, uint firstSectorToRead,
                                   uint blockSize, uint blocksToRead, PlextorSubchannel supportedPlextorSubchannel,
                                   out double cmdDuration)
    {
        bool sense;
        cmdBuf = null;

        if(supportedPlextorSubchannel == PlextorSubchannel.None)
        {
            sense = _dev.PlextorReadCdDa(out cmdBuf,
                                         out senseBuf,
                                         firstSectorToRead,
                                         blockSize,
                                         blocksToRead,
                                         supportedPlextorSubchannel,
                                         0,
                                         out cmdDuration);

            if(!sense) return false;

            // As a workaround for some firmware bugs, seek far away.
            _dev.PlextorReadCdDa(out _,
                                 out senseBuf,
                                 firstSectorToRead - 32,
                                 blockSize,
                                 blocksToRead,
                                 supportedPlextorSubchannel,
                                 0,
                                 out _);

            sense = _dev.PlextorReadCdDa(out cmdBuf,
                                         out senseBuf,
                                         firstSectorToRead,
                                         blockSize,
                                         blocksToRead,
                                         supportedPlextorSubchannel,
                                         _dev.Timeout,
                                         out cmdDuration);

            return sense;
        }

        uint subSize = supportedPlextorSubchannel == PlextorSubchannel.Q16 ? 16u : 96u;

        if(supportedPlextorSubchannel is PlextorSubchannel.Q16 or PlextorSubchannel.Pack)
        {
            sense = _dev.PlextorReadCdDa(out cmdBuf,
                                         out senseBuf,
                                         firstSectorToRead,
                                         2352 + subSize,
                                         blocksToRead,
                                         supportedPlextorSubchannel,
                                         _dev.Timeout,
                                         out cmdDuration);

            if(!sense) return false;
        }

        // As a workaround for some firmware bugs, seek far away.
        _dev.PlextorReadCdDa(out _,
                             out senseBuf,
                             firstSectorToRead - 32,
                             blockSize,
                             blocksToRead,
                             supportedPlextorSubchannel,
                             0,
                             out _);

        sense = _dev.PlextorReadCdDa(out byte[] dataBuf,
                                     out senseBuf,
                                     firstSectorToRead,
                                     2352,
                                     blocksToRead,
                                     PlextorSubchannel.None,
                                     0,
                                     out cmdDuration);

        if(sense) return true;

        sense = _dev.PlextorReadCdDa(out byte[] subBuf,
                                     out senseBuf,
                                     firstSectorToRead,
                                     subSize,
                                     blocksToRead,
                                     supportedPlextorSubchannel == PlextorSubchannel.Pack
                                         ? PlextorSubchannel.All
                                         : supportedPlextorSubchannel,
                                     0,
                                     out cmdDuration);

        if(sense) return true;

        cmdBuf = new byte[2352 * blocksToRead + subSize * blocksToRead];

        for(var b = 0; b < blocksToRead; b++)
        {
            Array.Copy(dataBuf, 2352    * b, cmdBuf, (2352 + subSize) * b,        2352);
            Array.Copy(subBuf,  subSize * b, cmdBuf, (2352 + subSize) * b + 2352, subSize);
        }

        return false;
    }

    /// <summary>
    ///     Checks that the drive returns data sectors scrambled when read with Plextor's D8h READ CD-DA command, as
    ///     required to dump them raw
    /// </summary>
    /// <param name="dataTrack">A data track of the disc</param>
    /// <returns><c>true</c> if a scrambled data sector was found where expected, <c>false</c> otherwise</returns>
    bool ProbePlextorScrambled(Track dataTrack)
    {
        const uint sectorSize = 2352;
        const uint probeCount = 3;

        // Ensure to be out of the pregap, or multi-session discs give funny values
        var wantedLba = (uint)(dataTrack.StartSector + 151);

        bool sense = _dev.PlextorReadCdDa(out byte[] cmdBuf,
                                          out _,
                                          wantedLba,
                                          sectorSize,
                                          probeCount,
                                          PlextorSubchannel.None,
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

    /// <summary>
    ///     Reads scrambled sectors, with subchannel, from an OmniDrive or, in raw mode, using Plextor's D8h READ CD-DA
    ///     command. Both return the 2352 bytes of the main channel followed by the subchannel for each sector.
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

        return ReadPlextorWithSubchannel(out cmdBuf,
                                         out senseBuf,
                                         firstSectorToRead,
                                         blockSize,
                                         blocksToRead,
                                         _plextorRawSubchannel,
                                         out cmdDuration);
    }
}