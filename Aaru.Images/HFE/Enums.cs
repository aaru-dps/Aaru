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
//     Contains enumerations for HxC Floppy Emulator (HFE) images.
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

using System;
using Aaru.Localization;


namespace Aaru.Images;

public sealed partial class HFE
{
#region Nested type: HfeEncoding

    /// <summary>Track encodings, as HxC numbers them</summary>
    enum HfeEncoding : byte
    {
        IsoIbmMfm       = 0,
        AmigaMfm        = 1,
        IsoIbmFm        = 2,
        EmuFm           = 3,
        TycomFm         = 4,
        MembrainMfm     = 5,
        AppleIIGcr1     = 6,
        AppleIIGcr2     = 7,
        AppleIIHdddGcr1 = 8,
        AppleIIHdddGcr2 = 9,
        ArburgData      = 10,
        ArburgSystem    = 11,
        Aed6200pMfm     = 12,
        NorthStarMfm    = 13,
        HeathkitFm      = 14,
        DecRx02M2fm     = 15,
        Unknown         = 0xFF
    }

#endregion

#region Nested type: HfeInterfaceMode

    /// <summary>Interface the emulator presents, as HxC numbers them</summary>
    enum HfeInterfaceMode : byte
    {
        IbmPcDd          = 0,
        IbmPcHd          = 1,
        AtariStDd        = 2,
        AtariStHd        = 3,
        AmigaDd          = 4,
        AmigaHd          = 5,
        CpcDd            = 6,
        GenericShugartDd = 7,
        IbmPcEd          = 8,
        Msx2Dd           = 9,
        C64Dd            = 10,
        EmuShugart       = 11,
        S950Dd           = 12,
        S950Hd           = 13,
        Disabled         = 0xFE
    }

#endregion
}