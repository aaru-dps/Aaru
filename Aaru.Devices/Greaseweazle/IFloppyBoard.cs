// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : IFloppyBoard.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Floppy flux boards.
//
// --[ Description ] ----------------------------------------------------------
//
//     What the floppy dumper needs of a board that reads floppy disks as flux.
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

using System;
using System.Collections.Generic;
using Aaru.CommonTypes.Enums;

namespace Aaru.Devices.Greaseweazle;

/// <summary>
///     A board that reads floppy disks as flux, as the floppy dumper drives it: drive select, motor, seek, head, the
///     density line and the pins it reads, and flux reads with their index pulses. Its answers are told in the
///     Greaseweazle protocol's terms, which Ma'at and Greaseweazles speak; a board with its own protocol, as the
///     SuperCard Pro, tells its answers in them too. Nothing here writes to a disk.
/// </summary>
public interface IFloppyBoard : IDisposable
{
    /// <summary>
    ///     How flux is sent: <c>null</c> for the board's own encoding, or the width and base of Ma'at's packed one, as
    ///     <see cref="SetFluxEncoding" /> last set it
    /// </summary>
    (byte Width, ushort Base)? Packing { get; }

    /// <summary>Frequency the board samples flux at</summary>
    /// <param name="frequency">The frequency, in hertz</param>
    /// <returns>Error number</returns>
    ErrorNumber GetSampleFrequency(out uint frequency);

    /// <summary>Whether the board can send flux in Ma'at's packed encoding</summary>
    /// <returns><c>true</c> if it can</returns>
    bool HasPackedEncoding();

    /// <summary>Chooses how flux is sent: Ma'at's packed encoding, or the board's own</summary>
    /// <param name="packing">Width and base of the packed encoding, <c>null</c> for the board's own</param>
    /// <param name="ack">The answer: <see cref="Ack.BadCommand" /> if the board refuses it</param>
    /// <returns>Error number of the transfer</returns>
    ErrorNumber SetFluxEncoding((byte Width, ushort Base)? packing, out Ack ack);

    /// <summary>How many capture overruns ended the last flux read</summary>
    /// <param name="overruns">Overruns, 0 if the board does not count them</param>
    /// <returns>Error number</returns>
    ErrorNumber GetOverruns(out uint overruns);

    /// <summary>Sets the floppy bus type</summary>
    /// <param name="bus">Bus type</param>
    /// <param name="ack">The answer</param>
    /// <returns>Error number of the transfer</returns>
    ErrorNumber SetBusType(BusType bus, out Ack ack);

    /// <summary>Selects a drive</summary>
    /// <param name="unit">Drive, as the bus type numbers them</param>
    /// <param name="ack">The answer: <see cref="Ack.BadUnit" /> if the bus has no such drive</param>
    /// <returns>Error number of the transfer</returns>
    ErrorNumber Select(byte unit, out Ack ack);

    /// <summary>Deselects every drive</summary>
    /// <returns>Error number of the transfer</returns>
    ErrorNumber Deselect();

    /// <summary>Turns a drive's motor on or off, waiting for it to spin up when turned on</summary>
    /// <param name="unit">Drive</param>
    /// <param name="on">On or off</param>
    /// <param name="ack">The answer</param>
    /// <returns>Error number of the transfer</returns>
    ErrorNumber Motor(byte unit, bool on, out Ack ack);

    /// <summary>Moves the head of the selected drive to a cylinder</summary>
    /// <param name="cylinder">Cylinder, 0 to 255</param>
    /// <param name="ack">The answer: <see cref="Ack.NoTrack0" /> if no drive finds track 0</param>
    /// <returns>Error number of the transfer</returns>
    ErrorNumber Seek(byte cylinder, out Ack ack);

    /// <summary>Selects the head of the selected drive that is read</summary>
    /// <param name="head">Head, 0 or 1</param>
    /// <param name="ack">The answer</param>
    /// <returns>Error number of the transfer</returns>
    ErrorNumber Head(byte head, out Ack ack);

    /// <summary>Drives a pin of the floppy cable: only the outputs the board allows, never a write line</summary>
    /// <param name="pin">Pin, as the cable numbers it (<see cref="Pins" />)</param>
    /// <param name="high">Whether to drive it high</param>
    /// <param name="ack">The answer: <see cref="Ack.BadPin" /> if the pin can not be driven</param>
    /// <returns>Error number of the transfer</returns>
    ErrorNumber SetPin(byte pin, bool high, out Ack ack);

    /// <summary>Reads a pin of the floppy cable</summary>
    /// <param name="pin">Pin, as the cable numbers it (<see cref="Pins" />)</param>
    /// <param name="high">Whether it is high: active-low signals are asserted when low</param>
    /// <param name="ack">The answer: <see cref="Ack.BadPin" /> if the pin can not be read</param>
    /// <returns>Error number of the transfer</returns>
    ErrorNumber GetPin(byte pin, out bool high, out Ack ack);

    /// <summary>Brings the board back to waiting for a command after a transfer failed half way</summary>
    /// <returns>Error number</returns>
    ErrorNumber Resynchronise();

    /// <summary>
    ///     Reads flux from the selected drive until a number of index pulses, or a number of ticks, have passed.
    ///     Whatever the read ends with, the flux read up to then is returned.
    /// </summary>
    /// <param name="ticks">Ticks to read, 0 for no limit</param>
    /// <param name="indexes">Index pulses to read up to, 0 for no limit</param>
    /// <param name="flux">Ticks between consecutive flux transitions, the first from the start of the read</param>
    /// <param name="pulses">Ticks from the start of the read to each index pulse</param>
    /// <param name="status">
    ///     How the read ended: <see cref="Ack.NoIndex" /> if no index pulse came, <see cref="Ack.FluxOverflow" /> if
    ///     the flux could not all be taken, and the read must be repeated
    /// </param>
    /// <param name="pulseCame">Called with the index pulses come so far, as each comes; <c>null</c> for none</param>
    /// <returns>Error number of the transfer</returns>
    ErrorNumber ReadFlux(uint ticks, ushort indexes, out List<uint> flux, out List<ulong> pulses, out Ack status,
                        Action<int> pulseCame = null);
}