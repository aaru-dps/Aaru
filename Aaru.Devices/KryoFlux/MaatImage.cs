// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : MaatImage.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : KryoFlux boards.
//
// --[ Description ] ----------------------------------------------------------
//
//     The Ma'at image Aaru uploads, checked and with the board's serial number written in.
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
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace Aaru.Devices.KryoFlux;

/// <summary>The Ma'at image embedded in Aaru (plan R23)</summary>
public static class MaatImage
{
    /// <summary>Name of the embedded resource</summary>
    const string RESOURCE = "Aaru.Devices.KryoFlux.maat.bin";

    /// <summary>Where the image header keeps the serial number</summary>
    const int SERIAL_OFFSET = 0x10;
    /// <summary>Bytes of the serial number, its terminating NUL included</summary>
    const int SERIAL_SIZE = 32;

    /// <summary>Version of the Ma'at Aaru carries</summary>
    public static Version Version => new(MaatRelease.MAJOR, MaatRelease.MINOR);

    /// <summary>Release tag of the Ma'at Aaru carries</summary>
    public static string Tag => MaatRelease.TAG;

    /// <summary>Commit of the Ma'at Aaru carries</summary>
    public static string Commit => MaatRelease.COMMIT;

    /// <summary>Longest serial number the image holds</summary>
    public static int MaxSerialLength => SERIAL_SIZE - 1;

    /// <summary>The image, checked against the release it should be, with a serial number written in</summary>
    /// <param name="serial">Serial number the board reports once Ma'at runs, <c>null</c> or empty for none</param>
    /// <returns>The image; <c>null</c> if the embedded one is not the release Aaru was built with</returns>
    public static byte[] Get(string serial)
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(RESOURCE);

        if(stream is null) return null;

        byte[] image = new byte[stream.Length];
        stream.ReadExactly(image);

        if(image.Length != MaatRelease.SIZE ||
           !Convert.ToHexString(SHA256.HashData(image)).Equals(MaatRelease.SHA256, StringComparison.OrdinalIgnoreCase))
            return null;

        if(string.IsNullOrEmpty(serial)) return image;

        byte[] text = Encoding.ASCII.GetBytes(serial);

        if(text.Length > MaxSerialLength) throw new ArgumentException(null, nameof(serial));

        Array.Copy(text, 0, image, SERIAL_OFFSET, text.Length);

        return image;
    }
}