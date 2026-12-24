// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : AtariDecoder.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Flux decoding.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes the Atari 8-bit tracks: IBM FM and MFM tracks with their data inverted.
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

using System.Collections.Generic;
using System.Linq;
using Aaru.CommonTypes.Enums;

namespace Aaru.Flux.Decoders;

/// <summary>
///     What makes a track an Atari 8-bit one. The 810 and 1050 drives (Western Digital 1771 and 2793 controllers with
///     an inverted data bus) and the double density drives after them record the data of every sector inverted, with
///     the CRC calculated on the bytes as recorded; sector images (ATR, XFD) hold them as the computer sees them.
///     Facts as documented by the ATR loader of HxC Floppy Emulator and the a8rawconv notes.
/// </summary>
static class AtariLayout
{
    /// <summary>Highest cylinder of an Atari disk: 40 tracks, one side</summary>
    const int LAST_CYLINDER = 39;

    /// <summary>
    ///     Single density: 18 sectors of 128 bytes, FM. A track with fewer is also a layout of other systems (the CP/M
    ///     boot track of a Toshiba T-200 has 16 sectors of 128), so it is claimed only where the data shows the
    ///     inversion, as <see cref="Inverted" /> tells; a whole track of 18 is Atari's whatever its data
    /// </summary>
    public static bool Fm(IReadOnlyList<TrackSector> sectors)
    {
        List<TrackSector> good = sectors.Where(static s => s.IdValid).ToList();

        return good.Count > 0                                                                  &&
               good.Select(static s => s.Sector).Distinct().Count() <= 18                      &&
               good.All(static s => s.Head == 0 && s.SizeCode == 0 && s.Sector is >= 1 and <= 18 &&
                                    s.Cylinder <= LAST_CYLINDER)                               &&
               (good.Select(static s => s.Sector).Distinct().Count() == 18 || Inverted(good));
    }

    /// <summary>
    ///     Enhanced density (26 sectors of 128 bytes) and double density (18 sectors of 256 bytes), MFM. Both are also
    ///     layouts of other systems (an 8" IBM System 34 or DEC RX01 track has 26 sectors of 128, a PC-88 boot track 16
    ///     of 256), so they are claimed only where the data shows the inversion: Atari DOS pads with zeros, recorded as
    ///     FF, and the E5 or F6 other systems format with is not inverted. A track of dense binary data does not show
    ///     it, and is read as recorded.
    /// </summary>
    public static bool Mfm(IReadOnlyList<TrackSector> sectors)
    {
        List<TrackSector> good = sectors.Where(static s => s.IdValid).ToList();

        if(good.Count == 0 || good.Any(static s => s.Head != 0 || s.Cylinder > LAST_CYLINDER)) return false;

        bool enhanced = good.All(static s => s.SizeCode == 0 && s.Sector is >= 1 and <= 26);
        bool dense    = good.All(static s => s.SizeCode == 1 && s.Sector is >= 1 and <= 18);

        return (enhanced || dense) && Inverted(good);
    }

    /// <summary>
    ///     Whether the data of the sectors shows the inversion: Atari DOS pads with zeros, recorded as FF, and the E5
    ///     or F6 other systems format with is not inverted
    /// </summary>
    static bool Inverted(IEnumerable<TrackSector> good)
    {
        long total  = 0;
        long filler = 0;
        long ones   = 0;
        long zeros  = 0;

        foreach(byte[] data in good.Where(static s => s.Recorded != null).Select(static s => s.Recorded))
        {
            total += data.Length;

            foreach(byte b in data)
            {
                if(b is 0xE5 or 0xF6) filler++;
                else if(b == 0xFF) ones++;
                else if(b == 0x00) zeros++;
            }
        }

        return zeros < ones && ones * 8 >= total && filler < ones;
    }

    /// <summary>The data of a sector as the computer sees it</summary>
    public static byte[] Invert(byte[] recorded)
    {
        byte[] data = new byte[recorded.Length];

        for(int i = 0; i < data.Length; i++) data[i] = (byte)~recorded[i];

        return data;
    }
}

/// <summary>
///     Decodes Atari 8-bit single density tracks: IBM 3740 FM tracks of 18 sectors of 128 bytes, the data of every
///     sector inverted. Other FM tracks are left to <see cref="IbmFmDecoder" />, which comes after it.
/// </summary>
public sealed class AtariFmDecoder : IbmFmDecoder
{
    /// <inheritdoc />
    public override FloppyEncoding[] Encodings => [FloppyEncoding.AtariFm];

    /// <inheritdoc />
    protected override FloppyEncoding Encoding => FloppyEncoding.AtariFm;

    /// <inheritdoc />
    protected override bool Accepts(IReadOnlyList<TrackSector> sectors) => AtariLayout.Fm(sectors);

    /// <inheritdoc />
    protected override byte[] Logical(byte[] recorded) => AtariLayout.Invert(recorded);
}

/// <summary>
///     Decodes Atari 8-bit enhanced and double density tracks: IBM System 34 MFM tracks of 26 sectors of 128 bytes or
///     18 of 256, the data of every sector inverted. Other MFM tracks are left to <see cref="IbmMfmDecoder" />, which
///     comes after it. On a double density disk the first three sectors of the first track are recorded as 256 bytes
///     of which an ATR image keeps 128.
/// </summary>
public sealed class AtariMfmDecoder : IbmMfmDecoder
{
    /// <inheritdoc />
    public override FloppyEncoding[] Encodings => [FloppyEncoding.AtariMfm];

    /// <inheritdoc />
    protected override FloppyEncoding Encoding => FloppyEncoding.AtariMfm;

    /// <inheritdoc />
    protected override bool Accepts(IReadOnlyList<TrackSector> sectors) => AtariLayout.Mfm(sectors);

    /// <inheritdoc />
    protected override byte[] Logical(byte[] recorded) => AtariLayout.Invert(recorded);
}