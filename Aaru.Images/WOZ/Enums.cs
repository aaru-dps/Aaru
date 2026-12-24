// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Enums.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains enumerations for Applesauce WOZ and MOOF bitstream images.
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

public abstract partial class ApplesauceBitstreamImage
{
#region Nested type: ApplesauceFamily

    /// <summary>Which of the two Applesauce bitstream formats an image is</summary>
    protected enum ApplesauceFamily
    {
        /// <summary>WOZ, for Apple II disks, versions 1 and 2</summary>
        Woz,
        /// <summary>MOOF, for Macintosh and Lisa disks</summary>
        Moof
    }

#endregion

#region Nested type: WozDiskType

    /// <summary>Disk type of the INFO chunk of a WOZ image</summary>
    enum WozDiskType : byte
    {
        /// <summary>5.25", tracks mapped by quarter track</summary>
        Disk525 = 1,
        /// <summary>3.5", tracks mapped by track and side</summary>
        Disk35 = 2
    }

#endregion

#region Nested type: MoofDiskType

    /// <summary>Disk type of the INFO chunk of a MOOF image</summary>
    enum MoofDiskType : byte
    {
        /// <summary>Single-sided GCR, 400 KiB</summary>
        SsddGcr = 1,
        /// <summary>Double-sided GCR, 800 KiB</summary>
        DsddGcr = 2,
        /// <summary>Double-sided high density MFM, 1.44 MiB</summary>
        DshdMfm = 3,
        /// <summary>Lisa's Twiggy disk</summary>
        Twiggy = 4
    }

#endregion
}