// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Drives.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Finds the drives connected to a KryoFlux board running Ma'at.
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

using System.Collections.Generic;
using Aaru.CommonTypes.Enums;
using Aaru.Devices.Greaseweazle;
using Aaru.Logging;

namespace Aaru.Core.Devices.KryoFlux;

/// <summary>What a drive select line of the board answers</summary>
/// <param name="Unit">Drive, as the PC cable numbers them</param>
/// <param name="Answers">Whether a drive answers: it found track 0</param>
/// <param name="WriteProtected">Whether the disk in it is write protected, <c>null</c> if no drive answers</param>
/// <param name="Rpm">Rotation speed measured from its index pulses, <c>null</c> if none came (no disk in it)</param>
/// <param name="Overflowed">
///     Whether the read ended because the computer did not take the flux as fast as it came: some USB ports are too
///     slow
/// </param>
/// <param name="RevolutionTooLong">
///     Whether flux came but no index pulse in the time the board waits for one: its revolution is longer than the board
///     can time, as a 150 rpm drive's on a SuperCard Pro
/// </param>
public readonly record struct DriveProbe(byte Unit, bool Answers, bool? WriteProtected, double? Rpm, bool Overflowed,
                                         bool RevolutionTooLong = false);

/// <summary>Finds the drives connected to a board, and what they hold (plan R7)</summary>
public static class Drives
{
    const string MODULE_NAME = "KryoFlux drives";

    /// <summary>Drives on a PC cable</summary>
    const byte PC_UNITS = 2;

    /// <summary>Index pulses read to time the rotation: one starts it, the others end a revolution each</summary>
    const ushort INDEXES = 4;

    /// <summary>Probes each drive select line of a PC cable: never writes, and leaves every drive stopped</summary>
    /// <param name="connection">Connection to the board</param>
    /// <param name="sampleFrequency">Frequency the board samples flux at, in hertz</param>
    /// <returns>What each line answers</returns>
    public static DriveProbe[] Probe(IFloppyBoard connection, uint sampleFrequency)
    {
        List<DriveProbe> drives = [];

        if(connection.SetBusType(BusType.IbmPc, out Ack bus) != ErrorNumber.NoError || bus != Ack.Okay) return [];

        for(byte unit = 0; unit < PC_UNITS; unit++)
        {
            if(connection.Select(unit, out Ack selected) != ErrorNumber.NoError || selected != Ack.Okay) continue;

            // A drive steps its head to track 0 and says so; with none, the board gives up after 260 steps
            if(connection.Seek(0, out Ack seek) != ErrorNumber.NoError || seek != Ack.Okay)
            {
                drives.Add(new DriveProbe(unit, false, null, null, false));

                continue;
            }

            connection.GetPin(Pins.WRITE_PROTECT, out bool writable, out _);

            double? rpm        = null;
            bool    overflowed = false;
            bool    tooLong    = false;

            if(connection.Motor(unit, true, out Ack motor) == ErrorNumber.NoError && motor == Ack.Okay)
            {
                ErrorNumber errno = connection.ReadFlux(0, INDEXES, out List<uint> flux, out List<ulong> indexes,
                                                        out Ack read);

                overflowed = read == Ack.FluxOverflow;

                AaruLogging.Debug(MODULE_NAME, "Drive {0}: read {1}, {2}, {3} transitions, {4} index pulses", unit,
                                  errno, read, flux.Count, indexes.Count);

                // Two index pulses time a revolution, even if the read then ended early, as when flux comes faster than
                // the host takes it
                if(errno == ErrorNumber.NoError && read is Ack.Okay or Ack.FluxOverflow && indexes.Count >= 2)
                {
                    double ticks = (indexes[^1] - indexes[0]) / (double)(indexes.Count - 1);
                    rpm = 60.0 * sampleFrequency / ticks;
                }

                // A SuperCard Pro waits about 400 ms for an index pulse: a 150 rpm drive's comes later
                if(rpm is null && read == Ack.NoIndex && connection is Aaru.Devices.SuperCardPro.Connection scp)
                    tooLong = scp.FluxWithoutIndex();

                connection.Motor(unit, false, out _);
            }

            drives.Add(new DriveProbe(unit, true, !writable, rpm, overflowed, tooLong));
        }

        connection.Deselect();
        connection.SetBusType(BusType.None, out _);

        return drives.ToArray();
    }
}