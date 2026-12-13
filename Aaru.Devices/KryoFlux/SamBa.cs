// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : SamBa.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : KryoFlux boards.
//
// --[ Description ] ----------------------------------------------------------
//
//     Uploads Ma'at through the SAM-BA boot ROM of a KryoFlux board.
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
using System.Linq;
using System.Text;
using System.Threading;
using Aaru.CommonTypes.Enums;
using Aaru.Devices.Serial;
using Aaru.Logging;

namespace Aaru.Devices.KryoFlux;

/// <summary>
///     The SAM-BA boot ROM of a KryoFlux board, through its serial port: Ma'at is written into the board's RAM, read
///     back and started. The flash is never written (plan §3.6; Ma'at spec 07-host-upload.md).
/// </summary>
public static class SamBa
{
    const string MODULE_NAME = "SAM-BA";

    /// <summary>Where Ma'at is loaded and starts</summary>
    const uint LOAD_ADDRESS = 0x00202000;

    /// <summary>Longest wait for SAM-BA, in milliseconds</summary>
    const int TIMEOUT = 2000;

    /// <summary>Longest wait for the answer to the switch to binary mode, which may not come, in milliseconds</summary>
    const int SWITCH_ANSWER_TIMEOUT = 100;

    /// <summary>Time the boot ROM is given to take a command before the data that follows it, in milliseconds</summary>
    const int COMMAND_SETTLE = 10;

    /// <summary>Uploads tried before giving up</summary>
    const int TRIES = 3;

    /// <summary>Chip ID register of the debug unit</summary>
    const uint DBGU_CIDR = 0xFFFFF240;

    /// <summary>
    ///     Chip ID of the AT91SAM7S256 the KryoFlux is built on, its version bits clear: ARM7TDMI, 256 KiB of flash,
    ///     64 KiB of SRAM, SAM7S series
    /// </summary>
    const uint SAM7S256_ID = 0x270B0940;

    /// <summary>Bits of the chip ID that tell the version of the silicon</summary>
    const uint VERSION_BITS = 0x1F;

    /// <summary>
    ///     Reads the chip ID through the boot ROM, without writing anything: a KryoFlux is built on an AT91SAM7S256.
    ///     Other boards are built on it too, and nothing the boot ROM can read without driving a pin tells them apart
    ///     (plan §2.2: every pin reads high, as the floppy inputs are behind a buffer that is off).
    /// </summary>
    /// <param name="path">Serial port of the board in its boot ROM</param>
    /// <param name="chipId">Chip ID</param>
    /// <param name="version">Version the boot ROM reports</param>
    /// <returns>Error number</returns>
    public static ErrorNumber Identify(string path, out uint chipId, out string version)
    {
        chipId  = 0;
        version = null;

        ErrorNumber errno = SerialPorts.Open(path, out ISerialPort port);

        if(errno != ErrorNumber.NoError) return errno;

        using(port)
        {
            errno = Start(port, out version);

            if(errno != ErrorNumber.NoError) return errno;

            errno = Command(port, $"w{DBGU_CIDR:X8},#");

            if(errno != ErrorNumber.NoError) return errno;

            byte[] word = new byte[4];
            errno = ReadExactly(port, word, 0, 4);

            chipId = BitConverter.ToUInt32(word);

            return errno;
        }
    }

    /// <summary>Whether a chip ID is that of the AT91SAM7S256 a KryoFlux is built on</summary>
    /// <param name="chipId">Chip ID</param>
    /// <returns><c>true</c> if it is</returns>
    public static bool IsKryoFluxChip(uint chipId) => (chipId & ~VERSION_BITS) == SAM7S256_ID;

    /// <summary>Uploads an image into the board's RAM, checks it and starts it</summary>
    /// <param name="path">Serial port of the board in its boot ROM</param>
    /// <param name="image">Image to upload</param>
    /// <param name="version">Version the boot ROM reports</param>
    /// <returns>
    ///     Error number: <see cref="ErrorNumber.InOutError" /> if the boot ROM does not answer, or the image does not
    ///     read back right after every try
    /// </returns>
    public static ErrorNumber Upload(string path, byte[] image, out string version)
    {
        version = null;

        ErrorNumber errno = SerialPorts.Open(path, out ISerialPort port);

        if(errno != ErrorNumber.NoError) return errno;

        using(port)
        {
            errno = Start(port, out version);

            AaruLogging.Debug(MODULE_NAME, "Start: {0}, version {1}", errno, version);

            if(errno != ErrorNumber.NoError) return errno;

            bool loaded = false;

            for(int attempt = 0; attempt < TRIES && !loaded; attempt++)
            {
                errno = Command(port, $"S{LOAD_ADDRESS:X8},{image.Length:X8}#");

                // The boot ROM drops what comes after the command in the same USB packet, and the operating system
                // may put the start of the image there (macOS does): the command goes out alone first
                if(errno == ErrorNumber.NoError) errno = port.Drain();

                if(errno == ErrorNumber.NoError)
                {
                    Thread.Sleep(COMMAND_SETTLE);
                    errno = port.Write(image, 0, image.Length, TIMEOUT);
                }

                AaruLogging.Debug(MODULE_NAME, "Attempt {0}: send {1}", attempt, errno);

                if(errno != ErrorNumber.NoError) return errno;

                errno = ReadBack(port, LOAD_ADDRESS, image.Length, out byte[] back);

                int first = -1;

                for(int i = 0; i < back.Length; i++)
                {
                    if(back[i] == image[i]) continue;

                    first = i;

                    break;
                }

                AaruLogging.Debug(MODULE_NAME, "Attempt {0}: read back {1}, first difference at {2}", attempt, errno,
                                  first);

                if(errno != ErrorNumber.NoError) return errno;

                loaded = first < 0;
            }

            if(!loaded) return ErrorNumber.InOutError;

            // The boot ROM leaves the bus, and Ma'at comes on it as a device of its own
            return Command(port, $"G{LOAD_ADDRESS:X8}#");
        }
    }

    /// <summary>
    ///     Puts the boot ROM in binary mode and reads its version. Switching answers with an empty line, but only when the
    ///     boot ROM was not in binary mode already, as after an earlier session since the board was reset.
    /// </summary>
    static ErrorNumber Start(ISerialPort port, out string version)
    {
        version = null;

        port.DiscardInput();

        ErrorNumber errno = Command(port, "N#");

        if(errno != ErrorNumber.NoError) return errno;

        byte[] answer = new byte[16];

        do
        {
            errno = port.Read(answer, 0, answer.Length, SWITCH_ANSWER_TIMEOUT, out int read);

            if(errno != ErrorNumber.NoError || read == 0) break;
        } while(true);

        if(errno == ErrorNumber.NoError) errno = Command(port, "V#");

        if(errno == ErrorNumber.NoError) errno = ReadLine(port, out version);

        return errno;
    }

    static ErrorNumber Command(ISerialPort port, string command)
    {
        byte[] bytes = Encoding.ASCII.GetBytes(command);

        return port.Write(bytes, 0, bytes.Length, TIMEOUT);
    }

    /// <summary>Reads up to the boot ROM's line ending, "\n\r"</summary>
    static ErrorNumber ReadLine(ISerialPort port, out string line)
    {
        line = null;

        StringBuilder text = new();
        byte[]        one  = new byte[1];

        while(text.Length < 256)
        {
            ErrorNumber errno = port.Read(one, 0, 1, TIMEOUT, out int read);

            if(errno != ErrorNumber.NoError) return errno;

            if(read == 0) return ErrorNumber.InOutError;

            if(one[0] == '\r' && text.Length > 0 && text[^1] == '\n')
            {
                line = text.ToString(0, text.Length - 1);

                return ErrorNumber.NoError;
            }

            text.Append((char)one[0]);
        }

        return ErrorNumber.InOutError;
    }

    /// <summary>Reads memory of the board back</summary>
    static ErrorNumber ReadBack(ISerialPort port, uint address, int length, out byte[] data)
    {
        data = new byte[length];

        int offset = 0;

        // The boot ROM mishandles reads whose size is a power of two above 32 bytes: the first byte is read alone
        if(length > 32 && (length & length - 1) == 0)
        {
            ErrorNumber first = Read(port, address, data, 0, 1);

            if(first != ErrorNumber.NoError) return first;

            offset = 1;
        }

        return Read(port, address + (uint)offset, data, offset, length - offset);
    }

    static ErrorNumber Read(ISerialPort port, uint address, byte[] data, int offset, int length)
    {
        ErrorNumber errno = Command(port, $"R{address:X8},{length:X8}#");

        return errno != ErrorNumber.NoError ? errno : ReadExactly(port, data, offset, length);
    }

    /// <summary>Reads exactly a number of bytes</summary>
    static ErrorNumber ReadExactly(ISerialPort port, byte[] data, int offset, int length)
    {
        int done = 0;

        while(done < length)
        {
            ErrorNumber errno = port.Read(data, offset + done, length - done, TIMEOUT, out int read);

            if(errno != ErrorNumber.NoError) return errno;

            if(read == 0) return ErrorNumber.InOutError;

            done += read;
        }

        return ErrorNumber.NoError;
    }
}