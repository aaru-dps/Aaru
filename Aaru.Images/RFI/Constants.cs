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
//     Contains constants for bbc-fdc Raw Flux Images.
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

namespace Aaru.Images;

public sealed partial class Rfi
{
    /// <summary>"RFI", the start of the file, followed by the file's metadata</summary>
    static readonly byte[] _magic = "RFI"u8.ToArray();

    /// <summary>
    ///     Longest a metadata object may be, braces included: bbc-fdc reads the metadata of a track from a buffer of
    ///     this size
    /// </summary>
    const int MAX_METADATA_LENGTH = 1024;

    /// <summary>Key of the file metadata telling the number of tracks</summary>
    const string KEY_TRACKS = "tracks";
    /// <summary>Key of the file metadata telling the number of sides</summary>
    const string KEY_SIDES = "sides";
    /// <summary>Key of the file and track metadata telling the sample rate, in samples per second</summary>
    const string KEY_RATE = "rate";
    /// <summary>Key of the file metadata telling whether the disk was writable</summary>
    const string KEY_WRITEABLE = "writeable";
    /// <summary>Key of the file metadata telling the capture date, as dd/mm/yyyy in local time</summary>
    const string KEY_DATE = "date";
    /// <summary>Key of the file metadata telling the capture time, as HH:MM:SS in local time</summary>
    const string KEY_TIME = "time";
    /// <summary>Key of the track metadata telling the physical track</summary>
    const string KEY_TRACK = "track";
    /// <summary>Key of the track metadata telling the physical side</summary>
    const string KEY_SIDE = "side";
    /// <summary>Key of the track metadata telling the measured rotation speed, in revolutions per minute</summary>
    const string KEY_RPM = "rpm";
    /// <summary>Key of the track metadata telling how its samples are encoded</summary>
    const string KEY_ENCODING = "enc";
    /// <summary>Key of the track metadata telling the length of its encoded samples, in bytes</summary>
    const string KEY_LENGTH = "len";

    /// <summary>Encoding of a track that stores a sample per bit, eight to a byte, the first in the top bit</summary>
    const string ENCODING_RAW = "raw";
    /// <summary>Encoding of a track that stores the lengths of the runs of samples at the same level</summary>
    const string ENCODING_RLE = "rle";

    /// <summary>
    ///     Sample rate taken when the file does not tell it, in samples per second: bbc-fdc's default, a 400 MHz core
    ///     clock divided by 32
    /// </summary>
    const ulong DEFAULT_SAMPLE_RATE = 12500000;

    /// <summary>Rotation speed taken when a track does not tell it, in revolutions per minute, as in bbc-fdc</summary>
    const double DEFAULT_RPM = 300;

    /// <summary>Picoseconds in a second</summary>
    const ulong PICOSECONDS_PER_SECOND = 1000000000000;

    /// <summary>
    ///     How far past the end of a capture an index pulse may fall, as a fraction of a revolution, to be taken as its
    ///     end: bbc-fdc samples a whole number of bytes, a few samples short of the revolutions it wants
    /// </summary>
    const double REVOLUTION_TOLERANCE = 0.01;
}