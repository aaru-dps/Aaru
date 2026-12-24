// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : RemoteFloppyBoard.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru Remote.
//
// --[ Description ] ----------------------------------------------------------
//
//     A floppy board on an Aaru Remote server.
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
using Aaru.Devices.Greaseweazle;

namespace Aaru.Devices.Remote;

/// <summary>
///     A floppy board attached to an aaruremote server, driven through it: the server speaks the board's protocol,
///     and sends what it answers and the flux it reads, as the local boards give them. Each board has its own
///     connection to the server.
/// </summary>
public sealed class RemoteFloppyBoard : IFloppyBoard
{
    readonly string _authority;

    RemoteFloppyBoard(Remote remote, string authority, RemoteFloppyBoardEntry entry)
    {
        Remote     = remote;
        _authority = authority;
        SetEntry(entry);
    }

    /// <summary>The connection to the server</summary>
    public Remote Remote { get; }

    /// <summary>
    ///     The board, as the server told when it was opened, or when firmware was uploaded into it; its packing as the
    ///     last change of encoding left it
    /// </summary>
    public RemoteFloppyBoardEntry Entry { get; private set; }

    /// <summary>The board's URI, <c>aaru://host/path</c></summary>
    public string Path => RemoteFloppyBoards.BoardUri(_authority, Entry.Fixed.path);

    /// <summary>USB port the board is plugged into on the server, which stays through uploads and resets</summary>
    public string UsbPort => Entry.Fixed.usb_port;

#region IFloppyBoard Members

    /// <inheritdoc />
    public (byte Width, ushort Base)? Packing { get; private set; }

    /// <inheritdoc />
    /// <remarks>Floppy board closed and the connection to the server ended</remarks>
    public void Dispose()
    {
        if(!Remote.ConnectionLost) Remote.FloppyCommand(AaruFloppyOperation.Close, 0, 0, 0, 0, 0, out _, out _, out _);

        Remote.Disconnect();
    }

    /// <inheritdoc />
    /// <remarks>As the server told when the board was opened, without asking it again</remarks>
    public ErrorNumber GetSampleFrequency(out uint frequency)
    {
        frequency = Entry.Fixed.sample_frequency;

        return Entry.Fixed.queried != 0 && frequency != 0 ? ErrorNumber.NoError : ErrorNumber.InOutError;
    }

    /// <inheritdoc />
    public bool HasPackedEncoding()
    {
        return (Entry.Fixed.capabilities & AaruFloppyCapabilities.PackedEncoding) != 0;
    }

    /// <inheritdoc />
    public ErrorNumber SetFluxEncoding((byte Width, ushort Base)? packing, out Ack ack)
    {
        ack = Ack.BadCommand;

        // A width or a base the board does not take is refused as it would refuse it
        if(packing is { } packed &&
           (!HasPackedEncoding()                                ||
            packed.Width                                   >= 8 ||
            (Entry.Fixed.packed_widths >> packed.Width & 1) == 0 ||
            packed.Base                                    > Entry.Fixed.packed_max_base))
            return ErrorNumber.NoError;

        ErrorNumber errno = Remote.FloppyCommand(AaruFloppyOperation.SetFluxEncoding,
                                                 0,
                                                 packing is null ? (byte)0 : (byte)1,
                                                 packing?.Width ?? 0,
                                                 packing?.Base  ?? 0,
                                                 0,
                                                 out ack,
                                                 out _,
                                                 out _);

        if(errno == ErrorNumber.NoError && ack == Ack.Okay) Packing = packing;

        return errno;
    }

    /// <inheritdoc />
    public ErrorNumber GetOverruns(out uint overruns)
    {
        ErrorNumber errno = Remote.FloppyCommand(AaruFloppyOperation.GetOverruns, 0, 0, 0, 0, 0, out Ack ack,
                                                 out overruns, out _);

        if(errno != ErrorNumber.NoError || ack != Ack.Okay) overruns = 0;

        return errno;
    }

    /// <inheritdoc />
    public ErrorNumber SetBusType(BusType bus, out Ack ack)
    {
        return Remote.FloppyCommand(AaruFloppyOperation.SetBusType, 0, (byte)bus, 0, 0, 0, out ack, out _, out _);
    }

    /// <inheritdoc />
    public ErrorNumber Select(byte unit, out Ack ack)
    {
        return Remote.FloppyCommand(AaruFloppyOperation.Select, unit, 0, 0, 0, 0, out ack, out _, out _);
    }

    /// <inheritdoc />
    public ErrorNumber Deselect()
    {
        return Remote.FloppyCommand(AaruFloppyOperation.Deselect, 0, 0, 0, 0, 0, out _, out _, out _);
    }

    /// <inheritdoc />
    public ErrorNumber Motor(byte unit, bool on, out Ack ack)
    {
        return Remote.FloppyCommand(AaruFloppyOperation.Motor, unit, on ? (byte)1 : (byte)0, 0, 0, 0, out ack,
                                    out _, out _);
    }

    /// <inheritdoc />
    public ErrorNumber Seek(byte cylinder, out Ack ack)
    {
        return Remote.FloppyCommand(AaruFloppyOperation.Seek, 0, 0, 0, cylinder, 0, out ack, out _, out _);
    }

    /// <inheritdoc />
    public ErrorNumber Head(byte head, out Ack ack)
    {
        return Remote.FloppyCommand(AaruFloppyOperation.Head, 0, head, 0, 0, 0, out ack, out _, out _);
    }

    /// <inheritdoc />
    public ErrorNumber SetPin(byte pin, bool high, out Ack ack)
    {
        return Remote.FloppyCommand(AaruFloppyOperation.SetPin, 0, pin, high ? (byte)1 : (byte)0, 0, 0, out ack,
                                    out _, out _);
    }

    /// <inheritdoc />
    public ErrorNumber GetPin(byte pin, out bool high, out Ack ack)
    {
        ErrorNumber errno = Remote.FloppyCommand(AaruFloppyOperation.GetPin, 0, pin, 0, 0, 0, out ack,
                                                 out uint level, out _);

        high = errno == ErrorNumber.NoError && ack == Ack.Okay && level != 0;

        return errno;
    }

    /// <inheritdoc />
    public ErrorNumber Resynchronise()
    {
        ErrorNumber errno = Remote.FloppyCommand(AaruFloppyOperation.Resynchronise, 0, 0, 0, 0, 0, out Ack ack,
                                                 out _, out _);

        return errno == ErrorNumber.NoError && ack != Ack.Okay ? ErrorNumber.InOutError : errno;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFlux(uint ticks, ushort indexes, out List<uint> flux, out List<ulong> pulses,
                                out Ack status, Action<int> pulseCame = null)
    {
        ErrorNumber errno = Remote.FloppyReadFlux(ticks, indexes, AaruFloppyFluxEncoding.Var, 0, pulseCame,
                                                  out status, out flux, out pulses, out uint frequency);

        // Ticks of another clock than the board's would be timed wrong
        if(errno == ErrorNumber.NoError && frequency != Entry.Fixed.sample_frequency) return ErrorNumber.InOutError;

        return errno;
    }

#endregion

    /// <summary>
    ///     Connects to a server and opens a floppy board on it. A board the server can not open is still described,
    ///     as far as the server knows it, so the user can be told why.
    /// </summary>
    /// <param name="uri">The board's URI, <c>aaru://host/path</c></param>
    /// <param name="type">Kind of board expected, <see cref="AaruFloppyBoardType.Any" /> for any</param>
    /// <param name="board">The board, <c>null</c> on error</param>
    /// <param name="entry">The board, as the server described it</param>
    /// <returns>
    ///     Error number: <see cref="ErrorNumber.NotImplemented" /> if the server does not speak the protocol of floppy
    ///     boards, <see cref="ErrorNumber.NoSuchDeviceOrAddress" /> if it can not be reached
    /// </returns>
    public static ErrorNumber Open(string uri, AaruFloppyBoardType type, out RemoteFloppyBoard board,
                                   out RemoteFloppyBoardEntry entry)
    {
        board = null;
        entry = default(RemoteFloppyBoardEntry);

        if(!RemoteFloppyBoards.TryParseUri(uri, out Uri aaruUri, out string path))
            return ErrorNumber.InvalidArgument;

        Remote remote;

        try
        {
            remote = new Remote(aaruUri);
        }
        catch(Exception)
        {
            return ErrorNumber.NoSuchDeviceOrAddress;
        }

        return Open(remote, aaruUri.Authority, path, type, out board, out entry);
    }

    /// <summary>Opens a floppy board on a server already connected to, which the board then owns</summary>
    /// <param name="remote">The connection to the server</param>
    /// <param name="authority">Host, and port if not the default, the server was reached at</param>
    /// <param name="path">Path of the board on the server, as listed</param>
    /// <param name="type">Kind of board expected, <see cref="AaruFloppyBoardType.Any" /> for any</param>
    /// <param name="board">The board, <c>null</c> on error; the connection is closed then</param>
    /// <param name="entry">The board, as the server described it</param>
    /// <returns>Error number</returns>
    public static ErrorNumber Open(Remote remote, string authority, string path, AaruFloppyBoardType type,
                                   out RemoteFloppyBoard board, out RemoteFloppyBoardEntry entry)
    {
        board = null;

        ErrorNumber errno = remote.FloppyOpen(path, type, out entry);

        if(errno != ErrorNumber.NoError)
        {
            remote.Disconnect();

            return errno;
        }

        board = new RemoteFloppyBoard(remote, authority, entry);

        return ErrorNumber.NoError;
    }

    /// <summary>
    ///     Identifies the chip of a KryoFlux board in its boot ROM, without writing to it: a KryoFlux is built on an
    ///     AT91SAM7S256
    /// </summary>
    /// <param name="chipId">Its chip ID</param>
    /// <param name="isKryoFluxChip">Whether the chip is a KryoFlux's</param>
    /// <param name="bootRomVersion">Version the boot ROM tells</param>
    /// <returns>Error number</returns>
    public ErrorNumber IdentifyBootRom(out uint chipId, out bool isKryoFluxChip, out string bootRomVersion)
    {
        return Remote.FloppyIdentifyBootRom(out chipId, out isKryoFluxChip, out bootRomVersion);
    }

    /// <summary>
    ///     Uploads Ma'at into a KryoFlux board in its boot ROM; the server starts it, waits for it and opens it, and
    ///     the board is from then on the one running Ma'at
    /// </summary>
    /// <param name="image">Ma'at's image, its serial number written in</param>
    /// <param name="stage">Where it failed</param>
    /// <returns>Error number</returns>
    public ErrorNumber UploadMaat(byte[] image, out AaruFloppyUploadStage stage)
    {
        ErrorNumber errno = Remote.FloppyUploadFirmware(AaruFloppyFirmware.Maat, image, out stage, out _, out _,
                                                        out RemoteFloppyBoardEntry entry);

        // The board is as far as the server knows it, even when the upload failed
        if(entry.Values is not null) SetEntry(entry);

        return errno;
    }

    /// <summary>
    ///     Sends a board running Ma'at back to its boot ROM, as it is left at the end of a session; only
    ///     <see cref="Dispose" /> works after it
    /// </summary>
    /// <returns>Error number</returns>
    public ErrorNumber Release()
    {
        ErrorNumber errno = Remote.FloppyCommand(AaruFloppyOperation.ReleaseFirmware, 0, 0, 0, 0, 0, out Ack ack,
                                                 out _, out _);

        if(errno != ErrorNumber.NoError) return errno;

        return ack == Ack.Okay ? ErrorNumber.NoError : ErrorNumber.InOutError;
    }

    /// <summary>Takes the board as the server describes it, its packing included</summary>
    void SetEntry(RemoteFloppyBoardEntry entry)
    {
        Entry = entry;

        Packing = entry.Fixed.packed_encoding != 0
                      ? (entry.Fixed.packed_width, entry.Fixed.packed_base)
                      : null;
    }
}