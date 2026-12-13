// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Resume.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : XML metadata.
//
// --[ Description ] ----------------------------------------------------------
//
//     Defines XML format of a dump resume file.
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
using System.Collections.Generic;
using System.Text.Json.Serialization;
using System.Xml.Serialization;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;

namespace Aaru.CommonTypes.Metadata;

[JsonSourceGenerationOptions(WriteIndented = true,
                             DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
                             IncludeFields = true)]
[JsonSerializable(typeof(ResumeJson))]

// ReSharper disable once PartialTypeWithSinglePart
public partial class ResumeJsonContext : JsonSerializerContext;

public class ResumeJson
{
    [JsonPropertyName("AaruResume")]
    public Resume Resume { get; set; }
}

/// <summary>Information that allows to resume a dump</summary>
[Serializable]
[XmlRoot("DicResume", Namespace = "", IsNullable = false)]
public class Resume
{
    /// <summary>List of blocks that returned an error on reading</summary>
    [XmlArrayItem("Block")]
    public List<ulong> BadBlocks;
    /// <summary>List of audio blocks the drive concealed (C2 error pointers set)</summary>
    [XmlArrayItem("Block")]
    public List<ulong> ConcealedBlocks;
    /// <summary>List of CD subchannels that did not read correctly</summary>
    [XmlArrayItem("Block")]
    public List<int> BadSubchannels;
    /// <summary>Extents of BLANK sectors for magneto-opticals</summary>
    [XmlArrayItem("Extent")]
    public Extent[] BlankExtents;
    /// <summary>Date/time this resume file was created</summary>
    [XmlElement(DataType = "dateTime")]
    public DateTime CreationDate;
    /// <summary>
    ///     Extents of negative sectors (lead-in, first track pregap) that have been correctly dumped, addressed as the
    ///     distance before sector 0 (1 is the sector right before sector 0)
    /// </summary>
    [XmlArrayItem("Extent")]
    public List<Extent> DumpedNegativeExtents;
    /// <summary>
    ///     Extents of overflow sectors (lead-out) that have been correctly dumped, addressed by their sector number
    /// </summary>
    [XmlArrayItem("Extent")]
    public List<Extent> DumpedOverflowExtents;
    /// <summary>Last block on media</summary>
    public ulong LastBlock;
    /// <summary>Date/time this resume file was last written to</summary>
    [XmlElement(DataType = "dateTime")]
    public DateTime LastWriteDate;
    /// <summary>Title keys that has not been read</summary>
    [XmlArrayItem("Block")]
    public List<ulong> MissingTitleKeys;
    /// <summary>Next block to read</summary>
    public ulong NextBlock;
    /// <summary>Is media removable?</summary>
    public bool  Removable;
    /// <summary>Is media a tape?</summary>
    public bool  Tape;
    /// <summary>List of dump tries</summary>
    [XmlArrayItem("DumpTry")]
    public List<DumpHardware> Tries;
    /// <summary>Where a floppy disk dumped as flux through a board is, <c>null</c> for any other dump</summary>
    public FloppyResume Floppy;
}

/// <summary>
///     Where a floppy disk dumped as flux is: the tracks read, those that could not be, and how it is read
/// </summary>
public class FloppyResume
{
    /// <summary>Physical tracks whose flux is in the image</summary>
    [XmlArrayItem("Track")]
    public List<TrackExtent> Dumped;
    /// <summary>Physical tracks that could not be read, retried after the others when resumed</summary>
    [XmlArrayItem("Track")]
    public List<FloppyFailedTrack> Failed;
    /// <summary>Last physical track tried, read or not: a resume starts there</summary>
    public FloppyTrackPosition LastTried;
    /// <summary>How the disk is read: a resume reads it the same way</summary>
    public FloppyResumeParameters Parameters;
}

/// <summary>A physical track: head, track and subtrack</summary>
public struct FloppyTrackPosition
{
    /// <summary>Head</summary>
    public uint Head;
    /// <summary>Physical track</summary>
    public ushort Track;
    /// <summary>Subtrack, for drives stepping in halves or quarters of a track; 0 for whole tracks</summary>
    public byte SubTrack;
}

/// <summary>A physical track that could not be read</summary>
public struct FloppyFailedTrack
{
    /// <summary>Head</summary>
    public uint Head;
    /// <summary>Physical track</summary>
    public ushort Track;
    /// <summary>Subtrack; 0 for whole tracks</summary>
    public byte SubTrack;
    /// <summary>Reads tried, over every dump try</summary>
    public uint Tries;
}

/// <summary>How a floppy disk is read: as asked by the user, and as measured before dumping it</summary>
public struct FloppyResumeParameters
{
    /// <summary>Drive, as the PC cable numbers them</summary>
    public byte Unit;
    /// <summary>First physical track asked for</summary>
    public ushort FirstTrack;
    /// <summary>Last physical track asked for</summary>
    public ushort LastTrack;
    /// <summary>Whether tracks past the last are dumped while they hold sectors of their own</summary>
    public bool FindLastTrack;
    /// <summary>Heads read, as asked for or as the disk was found recorded on</summary>
    public byte Heads;
    /// <summary>Positions read of each track: 1 whole tracks, 2 halves, 4 quarters</summary>
    public byte SubTracks;
    /// <summary>Revolutions captured of each track</summary>
    public ushort Revolutions;
    /// <summary>Whether the disk is recorded on every other track</summary>
    public bool DoubleStep;
    /// <summary>Level the density line is driven at</summary>
    public bool DensityHigh;
    /// <summary>Bits of each code of the packed flux encoding the board sends; 0 for its standard one</summary>
    public byte PackingWidth;
    /// <summary>Smallest interval, in sample ticks, of the packed flux encoding</summary>
    public ushort PackingBase;
    /// <summary>Rotation measured, in revolutions per minute</summary>
    public double Rpm;
    /// <summary>Data rate measured, in kbit/s</summary>
    public double RateKbps;
    /// <summary>Family of encodings the disk was found recorded in</summary>
    public string Encoding;
    /// <summary>How the user asked the head to step</summary>
    public FloppyStepping Step;
    /// <summary>Level the user asked the density line at</summary>
    public FloppyDensityLine DensityLine;
    /// <summary>When the user asked for the packed encoding</summary>
    public FloppyFluxPacking PackingMode;
    /// <summary>Reads tried of a track whose flux came faster than the computer took it</summary>
    public ushort Tries;
}