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
//     Contains constants for PCE floppy disk container images (PFDC).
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

public sealed partial class PFDC
{
    /// <summary>Magic of every version, "PFDC"</summary>
    const uint MAGIC = 0x50464443;
    /// <summary>Second word of a version 1 file: version 1, reserved 0</summary>
    const uint VERSION_1 = 0x00010000;
    /// <summary>Second word of a version 2 file: version 2, reserved 0</summary>
    const uint VERSION_2 = 0x00020000;
    /// <summary>First word of the header chunk of a version 4 file: version 4, reserved 0</summary>
    const uint VERSION_4 = 0x00040000;
    /// <summary>Bytes of the header of versions 0 to 2</summary>
    const int OLD_HEADER_SIZE = 16;

    /// <summary>Version 0 sector flag: FM</summary>
    const byte V0_FM = 0x01;
    /// <summary>Version 0 sector flag: MFM</summary>
    const byte V0_MFM = 0x02;
    /// <summary>Version 0 sector flag: ID CRC error</summary>
    const byte V0_ID_CRC = 0x04;
    /// <summary>Version 0 sector flag: data CRC error</summary>
    const byte V0_DATA_CRC = 0x08;
    /// <summary>Version 0 sector flag: deleted data mark</summary>
    const byte V0_DELETED = 0x10;
    /// <summary>Version 0 sector flag: data is the fill byte repeated</summary>
    const byte V0_COMPRESSED = 0x80;

    /// <summary>Version 1 sector flag: another reading of the sector before</summary>
    const uint V1_ALTERNATE = 0x01;
    /// <summary>Version 1 sector flag: ID CRC error</summary>
    const uint V1_ID_CRC = 0x04;
    /// <summary>Version 1 sector flag: data CRC error</summary>
    const uint V1_DATA_CRC = 0x08;
    /// <summary>Version 1 sector flag: deleted data mark</summary>
    const uint V1_DELETED = 0x10;
    /// <summary>Version 1 sector flag: data is the fill byte repeated</summary>
    const uint V1_COMPRESSED = 0x80;

    /// <summary>Version 2 chunk: sector</summary>
    const ushort V2_SECTOR = 0x5343;
    /// <summary>Version 2 chunk: tags of the last sector</summary>
    const ushort V2_TAGS = 0x5447;
    /// <summary>Version 2 chunk: comment</summary>
    const ushort V2_COMMENT = 0x434D;
    /// <summary>Version 2 chunk: end</summary>
    const ushort V2_END = 0x454E;
    /// <summary>Generator of version 2's CRCs, most significant bit first</summary>
    const uint V2_CRC_POLY = 0x04C11DB7;
    /// <summary>Version 2 sector flag: ID CRC error</summary>
    const byte V2_ID_CRC = 0x01;
    /// <summary>Version 2 sector flag: data CRC error</summary>
    const byte V2_DATA_CRC = 0x02;
    /// <summary>Version 2 sector flag: deleted data mark</summary>
    const byte V2_DELETED = 0x04;
    /// <summary>Version 2 sector flag: no data mark</summary>
    const byte V2_NO_DATA = 0x08;
    /// <summary>Version 2 sector flag: another reading of the sector before</summary>
    const byte V2_ALTERNATE = 0x40;
    /// <summary>Version 2 sector flag: data is the fill byte repeated</summary>
    const byte V2_COMPRESSED = 0x80;

    /// <summary>Encodings of versions 1 and 2</summary>
    const byte OLD_ENCODING_FM  = 1;
    const byte OLD_ENCODING_MFM = 2;
    const byte OLD_ENCODING_GCR = 3;

    /// <summary>Version 4 chunk: header</summary>
    const uint CHUNK_PFDC = 0x50464443;
    /// <summary>Version 4 chunk: sector</summary>
    const uint CHUNK_SECT = 0x53454354;
    /// <summary>Version 4 chunk: tags of the last sector</summary>
    const uint CHUNK_TAGS = 0x54414753;
    /// <summary>Version 4 sector flag: ID CRC error</summary>
    const ushort V4_ID_CRC = 0x0001;
    /// <summary>Version 4 sector flag: data CRC error</summary>
    const ushort V4_DATA_CRC = 0x0002;
    /// <summary>Version 4 sector flag: deleted data mark</summary>
    const ushort V4_DELETED = 0x0004;
    /// <summary>Version 4 sector flag: no data mark</summary>
    const ushort V4_NO_DATA = 0x0008;
    /// <summary>Version 4 sector flag: another reading of the sector before</summary>
    const ushort V4_ALTERNATE = 0x4000;
    /// <summary>Version 4 sector flag: data is the fill byte repeated</summary>
    const ushort V4_COMPRESSED = 0x8000;
    /// <summary>Most bytes of tags a sector keeps</summary>
    const int MAX_TAGS = 256;
}