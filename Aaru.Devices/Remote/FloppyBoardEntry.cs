// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FloppyBoardEntry.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru Remote.
//
// --[ Description ] ----------------------------------------------------------
//
//     Floppy boards as the Aaru Remote protocol describes them.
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
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;
using Aaru.CommonTypes.Enums;
using Marshal = Aaru.Helpers.Marshal;

namespace Aaru.Devices.Remote;

/// <summary>
///     A floppy board as aaruremote describes it: the fixed part Aaru operates it with, and the key=value pairs that
///     only inform, in the order the server sent them
/// </summary>
/// <param name="Fixed">The fixed part</param>
/// <param name="Values">The key=value pairs, in the order received</param>
public readonly record struct RemoteFloppyBoardEntry(
    AaruFloppyBoardFixed                       Fixed,
    IReadOnlyList<KeyValuePair<string, string>> Values)
{
    /// <summary>Why the board could not be opened or asked, as the server's operating system tells it</summary>
    public const string KEY_ERROR = "error";
    /// <summary>USB vendor ID, as 0x and four hexadecimal digits</summary>
    public const string KEY_USB_VENDOR_ID = "usb.vendor_id";
    /// <summary>USB product ID, as 0x and four hexadecimal digits</summary>
    public const string KEY_USB_PRODUCT_ID = "usb.product_id";
    /// <summary>USB device revision (bcdDevice), as 0x and four hexadecimal digits</summary>
    public const string KEY_USB_REVISION = "usb.revision";
    /// <summary>USB manufacturer string</summary>
    public const string KEY_USB_MANUFACTURER = "usb.manufacturer";
    /// <summary>USB product string</summary>
    public const string KEY_USB_PRODUCT = "usb.product";
    /// <summary>USB serial number string</summary>
    public const string KEY_USB_SERIAL = "usb.serial";
    /// <summary>USB speed: full or high</summary>
    public const string KEY_USB_SPEED = "usb.speed";
    /// <summary>Name of the firmware the board runs</summary>
    public const string KEY_FIRMWARE_NAME = "firmware.name";
    /// <summary>Version of the firmware the board runs</summary>
    public const string KEY_FIRMWARE_VERSION = "firmware.version";
    /// <summary>Version of the board's hardware</summary>
    public const string KEY_HARDWARE_VERSION = "hardware.version";
    /// <summary>Flux buffer, in KiB</summary>
    public const string KEY_FLUX_BUFFER_KIB = "flux.buffer_kib";
    /// <summary>Drives a PC cable takes</summary>
    public const string KEY_DRIVES_MAX = "drives.max";
    /// <summary>Greaseweazle hardware model</summary>
    public const string KEY_GW_HW_MODEL = "gw.hw_model";
    /// <summary>Greaseweazle hardware submodel</summary>
    public const string KEY_GW_HW_SUBMODEL = "gw.hw_submodel";
    /// <summary>Highest Greaseweazle command the firmware knows</summary>
    public const string KEY_GW_MAX_COMMAND = "gw.max_command";
    /// <summary>Microcontroller, as the Greaseweazle protocol numbers it</summary>
    public const string KEY_GW_MCU_ID = "gw.mcu_id";
    /// <summary>Microcontroller clock, in MHz</summary>
    public const string KEY_GW_MCU_MHZ = "gw.mcu_mhz";
    /// <summary>Microcontroller memory, in KiB</summary>
    public const string KEY_GW_MCU_SRAM_KIB = "gw.mcu_sram_kib";
    /// <summary>Version of Ma'at's extensions</summary>
    public const string KEY_MAAT_EXTENSIONS = "maat.extensions";
    /// <summary>Code widths of Ma'at's packed encoding, comma-separated</summary>
    public const string KEY_MAAT_PACKED_WIDTHS = "maat.packed_widths";
    /// <summary>USB location the official KryoFlux firmware is named by</summary>
    public const string KEY_KRYOFLUX_USB_LOCATION = "kryoflux.usb_location";
    /// <summary>Revolutions one SuperCard Pro read holds</summary>
    public const string KEY_SCP_MAX_REVOLUTIONS = "scp.max_revolutions";
    /// <summary>SuperCard Pro memory, in KiB</summary>
    public const string KEY_SCP_RAM_KIB = "scp.ram_kib";
    /// <summary>Serial port of the board on the server</summary>
    public const string KEY_SERVER_SERIAL_PORT = "server.serial_port";
    /// <summary>Whether the server has the board's control channel: yes or no</summary>
    public const string KEY_SERVER_CONTROL_CHANNEL = "server.control_channel";

    /// <summary>Strict UTF-8: a value that is not valid UTF-8 makes the entry invalid</summary>
    static readonly UTF8Encoding _utf8 = new(false, true);

    /// <summary>The value of a key</summary>
    /// <param name="key">Key</param>
    /// <param name="value">Its value, <c>null</c> if the server did not send it</param>
    /// <returns><c>true</c> if the server sent it</returns>
    public bool TryGet(string key, out string value)
    {
        value = null;

        if(Values is null) return false;

        foreach(KeyValuePair<string, string> pair in Values)
        {
            if(pair.Key != key) continue;

            value = pair.Value;

            return true;
        }

        return false;
    }

    /// <summary>The value of a key</summary>
    /// <param name="key">Key</param>
    /// <returns>Its value, <c>null</c> if the server did not send it</returns>
    public string Get(string key)
    {
        return TryGet(key, out string value) ? value : null;
    }

    /// <summary>Reads an entry: its fixed part and its key=value block</summary>
    /// <param name="data">Data the entry starts at</param>
    /// <param name="entry">The entry</param>
    /// <param name="length">Bytes the entry takes</param>
    /// <returns>Error number: <see cref="ErrorNumber.InOutError" /> if the entry breaks the protocol's rules</returns>
    public static ErrorNumber Parse(ReadOnlySpan<byte> data, out RemoteFloppyBoardEntry entry, out int length)
    {
        entry  = default(RemoteFloppyBoardEntry);
        length = 0;

        if(data.Length < Consts.FLOPPY_ENTRY_SIZE) return ErrorNumber.InOutError;

        AaruFloppyBoardFixed fixedPart =
            Marshal.ByteArrayToStructureLittleEndian<AaruFloppyBoardFixed>(data[..Consts.FLOPPY_ENTRY_SIZE].ToArray());

        if(fixedPart.kv_len < 2                              ||
           fixedPart.kv_len > Consts.FLOPPY_MAX_KEY_VALUES ||
           fixedPart.kv_len > data.Length - Consts.FLOPPY_ENTRY_SIZE)
            return ErrorNumber.InOutError;

        ErrorNumber errno =
            ParseKeyValues(data.Slice(Consts.FLOPPY_ENTRY_SIZE, (int)fixedPart.kv_len),
                           out List<KeyValuePair<string, string>> values);

        if(errno != ErrorNumber.NoError) return errno;

        entry  = new RemoteFloppyBoardEntry(fixedPart, values);
        length = Consts.FLOPPY_ENTRY_SIZE + (int)fixedPart.kv_len;

        return ErrorNumber.NoError;
    }

    /// <summary>Reads a key=value block, keeping the order of its pairs</summary>
    /// <param name="block">The block, exactly</param>
    /// <param name="values">The pairs, <c>null</c> on error</param>
    /// <returns>
    ///     Error number: <see cref="ErrorNumber.InOutError" /> for a length that does not match, too many pairs, a bad
    ///     or repeated key, or a value that is not text
    /// </returns>
    public static ErrorNumber ParseKeyValues(ReadOnlySpan<byte> block, out List<KeyValuePair<string, string>> values)
    {
        values = null;

        if(block.Length < 2 || block.Length > Consts.FLOPPY_MAX_KEY_VALUES) return ErrorNumber.InOutError;

        int count = BinaryPrimitives.ReadUInt16LittleEndian(block);

        if(count > Consts.FLOPPY_MAX_PAIRS) return ErrorNumber.InOutError;

        List<KeyValuePair<string, string>> pairs  = new(count);
        HashSet<string>                    keys   = [];
        int                                offset = 2;

        for(int i = 0; i < count; i++)
        {
            if(offset + 1 > block.Length) return ErrorNumber.InOutError;

            int keyLength = block[offset++];

            if(keyLength is < 1 or > Consts.FLOPPY_MAX_KEY || offset + keyLength + 2 > block.Length)
                return ErrorNumber.InOutError;

            ReadOnlySpan<byte> keyBytes = block.Slice(offset, keyLength);

            if(!IsValidKey(keyBytes)) return ErrorNumber.InOutError;

            string key = Encoding.ASCII.GetString(keyBytes);
            offset += keyLength;

            int valueLength = BinaryPrimitives.ReadUInt16LittleEndian(block[offset..]);
            offset += 2;

            if(valueLength > Consts.FLOPPY_MAX_VALUE || offset + valueLength > block.Length)
                return ErrorNumber.InOutError;

            string value;

            try
            {
                value = _utf8.GetString(block.Slice(offset, valueLength));
            }
            catch(DecoderFallbackException)
            {
                return ErrorNumber.InOutError;
            }

            foreach(char c in value)
                if(char.IsControl(c))
                    return ErrorNumber.InOutError;

            offset += valueLength;

            if(!keys.Add(key)) return ErrorNumber.InOutError;

            pairs.Add(new KeyValuePair<string, string>(key, value));
        }

        if(offset != block.Length) return ErrorNumber.InOutError;

        values = pairs;

        return ErrorNumber.NoError;
    }

    /// <summary>Writes a key=value block, as the server does; for tests and for servers written in C#</summary>
    /// <param name="values">The pairs, in order</param>
    /// <returns>The block</returns>
    public static byte[] EncodeKeyValues(IReadOnlyList<KeyValuePair<string, string>> values)
    {
        List<byte> block = [(byte)values.Count, (byte)(values.Count >> 8)];

        foreach(KeyValuePair<string, string> pair in values)
        {
            byte[] key   = Encoding.ASCII.GetBytes(pair.Key);
            byte[] value = Encoding.UTF8.GetBytes(pair.Value);

            block.Add((byte)key.Length);
            block.AddRange(key);
            block.Add((byte)value.Length);
            block.Add((byte)(value.Length >> 8));
            block.AddRange(value);
        }

        return block.ToArray();
    }

    /// <summary>Writes the entry, its fixed part's key=value length set from its pairs</summary>
    /// <returns>The entry as the protocol sends it</returns>
    public byte[] ToBytes()
    {
        byte[]               block     = EncodeKeyValues(Values ?? []);
        AaruFloppyBoardFixed fixedPart = Fixed;
        fixedPart.kv_len = (uint)block.Length;

        byte[] bytes = new byte[Consts.FLOPPY_ENTRY_SIZE + block.Length];
        Marshal.StructureToByteArrayLittleEndian(fixedPart).CopyTo(bytes, 0);
        block.CopyTo(bytes, Consts.FLOPPY_ENTRY_SIZE);

        return bytes;
    }

    /// <summary>
    ///     Whether a key is made of ASCII lowercase letters, digits, dots, underscores and dashes, and starts with a
    ///     letter
    /// </summary>
    static bool IsValidKey(ReadOnlySpan<byte> key)
    {
        if(key[0] is < (byte)'a' or > (byte)'z') return false;

        foreach(byte b in key)
        {
            if(b is >= (byte)'a' and <= (byte)'z' or >= (byte)'0' and <= (byte)'9' or (byte)'.' or (byte)'_'
                                                                                         or (byte)'-')
                continue;

            return false;
        }

        return true;
    }
}