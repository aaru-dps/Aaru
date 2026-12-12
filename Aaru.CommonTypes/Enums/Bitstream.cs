// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Bitstream.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Defines enumerations of floppy bitstreams.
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


using System;
using Aaru.Localization;

namespace Aaru.CommonTypes.Enums;

/// <summary>How a bitstream was built. Same values as libaaruformat, stored in images.</summary>
public enum BitstreamConstruction : byte
{
    /// <summary>Not recorded</summary>
    [LocalizedDescription(nameof(UI.BitstreamConstruction_Unknown))]
    Unknown = 0,
    /// <summary>The cells of one revolution of one capture</summary>
    [LocalizedDescription(nameof(UI.BitstreamConstruction_SingleRevolution))]
    SingleRevolution = 1,
    /// <summary>Spliced from several revolutions, inside gaps only</summary>
    [LocalizedDescription(nameof(UI.BitstreamConstruction_Composite))]
    Composite = 2,
    /// <summary>The cell-wise majority of several aligned revolutions</summary>
    [LocalizedDescription(nameof(UI.BitstreamConstruction_Consensus))]
    Consensus = 3,
    /// <summary>Read from a bitstream image format</summary>
    [LocalizedDescription(nameof(UI.BitstreamConstruction_Imported))]
    Imported = 4,
    /// <summary>Decoded from several revolutions at once</summary>
    [LocalizedDescription(nameof(UI.BitstreamConstruction_Joint))]
    Joint = 5
}

/// <summary>What a bitstream image format can store besides the cells of whole tracks with one index</summary>
[Flags]
public enum BitstreamImageCapabilities : uint
{
    /// <summary>Only the cells of whole tracks, from their index, at one cell time per track</summary>
    None = 0,
    /// <summary>Weak masks</summary>
    CanStoreWeakMasks = 0x01,
    /// <summary>Cell times that change along a track</summary>
    CanStoreCellTimes = 0x02,
    /// <summary>The flux captures and revolutions each part of a bitstream came from</summary>
    CanStoreSources = 0x04,
    /// <summary>How each bitstream was made</summary>
    CanStoreProvenance = 0x08,
    /// <summary>Half and quarter tracks</summary>
    CanStoreSubTracks = 0x10,
    /// <summary>More than one index offset per track: the sector holes of hard-sectored media</summary>
    CanStoreSectorHoles = 0x20,
    /// <summary>Tracks with no index, as of media without one</summary>
    CanStoreTracksWithoutIndex = 0x40,
    /// <summary>The cell where the write of the track starts and ends</summary>
    CanStoreWriteSplice = 0x80
}

/// <summary>Flags of a bitstream. Same values as libaaruformat, stored in images.</summary>
[Flags]
public enum BitstreamFlags : ushort
{
    /// <summary>No flags</summary>
    None = 0,
    /// <summary>The bitstream has a weak mask</summary>
    HasWeakMask = 0x0001,
    /// <summary><see cref="Structs.BitstreamInfo.WriteSplice" /> is valid</summary>
    HasWriteSplice = 0x0002
}