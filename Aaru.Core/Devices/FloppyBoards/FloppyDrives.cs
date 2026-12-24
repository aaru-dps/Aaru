// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FloppyDrives.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Devices.
//
// --[ Description ] ----------------------------------------------------------
//
//     Which drive of a floppy board to dump, and the limits of a floppy dump's options.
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

using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.Core.Devices.KryoFlux;
using Aaru.Devices.Greaseweazle;
using Aaru.Localization;

namespace Aaru.Core.Devices.FloppyBoards;

/// <summary>Which drive of a floppy board to dump, and the limits of a floppy dump's options</summary>
public static class FloppyDrives
{
    /// <summary>Most revolutions a floppy dump captures of a track</summary>
    public const int MAX_REVOLUTIONS = 50;

    /// <summary>Most reads tried of a floppy track whose flux comes too fast</summary>
    public const int MAX_FLOPPY_TRIES = 20;

    /// <summary>
    ///     Last track of a standard 80-track disk: past it, the dump goes on while the tracks hold sectors
    /// </summary>
    public const int STANDARD_LAST_TRACK = 79;

    /// <summary>
    ///     The drive to dump when none is given (plan R46): the one holding a disk; when both do, the user is asked,
    ///     or told to give it when nobody can be asked; when none does, the user is told why
    /// </summary>
    /// <param name="connection">Connection to the board</param>
    /// <param name="user">Whoever is told why there is none, and asked which of two</param>
    /// <returns>The drive, -1 if there is none to dump</returns>
    public static int Choose(IFloppyBoard connection, IFloppyBoardUser user)
    {
        if(connection.GetSampleFrequency(out uint sampleFrequency) != ErrorNumber.NoError) return -1;

        DriveProbe[] drives = Drives.Probe(connection, sampleFrequency);

        byte[] withDisk = drives.Where(static d => d is { Answers: true, Rpm: not null })
                                .Select(static d => d.Unit)
                                .ToArray();

        switch(withDisk.Length)
        {
            case 1:
                return withDisk[0];
            case 0:
                user.Error(drives.Any(static d => d.RevolutionTooLong)
                               ? UI.Floppy_revolution_too_long_for_board_WithMarkup
                               : drives.Any(static d => d.Answers)
                                   ? UI.Floppy_no_disk_in_drives_WithMarkup
                                   : UI.Floppy_no_drive_answers_WithMarkup);

                return -1;
        }

        return user.ChooseDrive(withDisk);
    }
}