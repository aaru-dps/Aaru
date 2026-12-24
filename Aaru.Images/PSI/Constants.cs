// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Constants.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains constants for PCE sector images (PSI).
//
// --[ License ] --------------------------------------------------------------
//
//     Permission is hereby granted, free of charge, to any person obtaining a
//     copy of this software and associated documentation files (the
//     "Software"), to deal in the Software without restriction, including
//     without limitation the rights to use, copy, modify, merge, publish,
//     distribute, sublicense, and/or sell copies of the Software, and to
//     permit persons to whom the Software is furnished to do so, subject to
//     the following conditions:
//
//     The above copyright notice and this permission notice shall be included
//     in all copies or substantial portions of the Software.
//
//     THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS
//     OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF
//     MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT.
//     IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY
//     CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT,
//     TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE
//     SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

namespace Aaru.Images;

public sealed partial class PSI
{
    /// <summary>ID of the header chunk, "PSI "</summary>
    const uint CHUNK_PSI = 0x50534920;
    /// <summary>ID of the sector header chunk</summary>
    const uint CHUNK_SECT = 0x53454354;
    /// <summary>ID of the IBM FM ID field chunk</summary>
    const uint CHUNK_IBMF = 0x49424D46;
    /// <summary>ID of the IBM MFM ID field chunk</summary>
    const uint CHUNK_IBMM = 0x49424D4D;
    /// <summary>ID of the Macintosh GCR address field chunk</summary>
    const uint CHUNK_MACG = 0x4D414347;
    /// <summary>ID of the sector position chunk</summary>
    const uint CHUNK_OFFS = 0x4F464653;
    /// <summary>ID of the read time chunk</summary>
    const uint CHUNK_TIME = 0x54494D45;

    /// <summary>The only version of the format</summary>
    const ushort VERSION = 0;

    /// <summary>Sector header flag: data is the fill byte repeated, with no DATA chunk</summary>
    const byte SECT_COMPRESSED = 0x01;
    /// <summary>Sector header flag: another reading of the sector before</summary>
    const byte SECT_ALTERNATE = 0x02;
    /// <summary>Sector header flag: data CRC error</summary>
    const byte SECT_CRC_ERROR = 0x04;

    /// <summary>ID field flag: ID CRC error</summary>
    const byte ID_CRC_ERROR = 0x01;
    /// <summary>ID field flag: data CRC error</summary>
    const byte ID_DATA_CRC_ERROR = 0x02;
    /// <summary>IBM ID field flag: deleted data mark</summary>
    const byte ID_DELETED = 0x04;
    /// <summary>IBM ID field flag: no data mark</summary>
    const byte ID_NO_DATA = 0x08;
    /// <summary>Macintosh address field flag: no data mark</summary>
    const byte MAC_NO_DATA = 0x04;

    /// <summary>Default sector formats of the header, by PCE encoding</summary>
    const ushort FORMAT_FM_SD  = 0x0100;
    const ushort FORMAT_FM_HD  = 0x0101;
    const ushort FORMAT_MFM_DD = 0x0200;
    const ushort FORMAT_MFM_HD = 0x0201;
    const ushort FORMAT_MFM_ED = 0x0202;
    const ushort FORMAT_GCR    = 0x0300;

    /// <summary>Position of a sector that has none</summary>
    const uint NO_POSITION = 0xFFFFFFFF;
}