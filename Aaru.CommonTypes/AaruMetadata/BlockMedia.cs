// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : BlockMedia.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Metadata.
//
// --[ Description ] ----------------------------------------------------------
//
//     Defines format for metadata.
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
using Schemas;

// ReSharper disable UnusedMember.Global
// ReSharper disable ClassNeverInstantiated.Global

namespace Aaru.CommonTypes.AaruMetadata;

public class BlockMedia
{
    public Image                Image                 { get; set; }
    public ulong                Size                  { get; set; }
    public List<Checksum>       Checksums             { get; set; }
    public List<Checksum>       ContentChecksums      { get; set; }
    public Sequence             Sequence              { get; set; }
    public string               Manufacturer          { get; set; }
    public string               Model                 { get; set; }
    public string               Serial                { get; set; }
    public string               Firmware              { get; set; }
    public string               PartNumber            { get; set; }
    public string               SerialNumber          { get; set; }
    public uint                 PhysicalBlockSize     { get; set; }
    public uint                 LogicalBlockSize      { get; set; }
    public ulong                LogicalBlocks         { get; set; }
    public List<BlockSize>      VariableBlockSize     { get; set; }
    public List<TapePartition>  TapeInformation       { get; set; }
    public Scans                Scans                 { get; set; }
    public ATA                  ATA                   { get; set; }
    public Pci                  Pci                   { get; set; }
    public Pcmcia               Pcmcia                { get; set; }
    public SecureDigital        SecureDigital         { get; set; }
    public MultiMediaCard       MultiMediaCard        { get; set; }
    public SCSI                 SCSI                  { get; set; }
    public Usb                  Usb                   { get; set; }
    public Dump                 Mam                   { get; set; }
    public ushort?              Heads                 { get; set; }
    public uint?                Cylinders             { get; set; }
    public ulong?               SectorsPerTrack       { get; set; }
    public List<BlockTrack>     Track                 { get; set; }
    public List<BlockFlux>      Fluxes                { get; set; }
    public List<BlockBitstream> Bitstreams            { get; set; }
    /// <summary>How each floppy track read while it was dumped: what the dumper measured of it</summary>
    public List<BlockFloppyTrack> FloppyTracks { get; set; }
    public string               CopyProtection        { get; set; }
    public Dimensions           Dimensions            { get; set; }
    public List<Partition>      FileSystemInformation { get; set; }
    public List<DumpHardware>   DumpHardware          { get; set; }
    public string               MediaType             { get; set; }
    public string               MediaSubType          { get; set; }
    public string               Interface             { get; set; }

    [Obsolete("Will be removed in Aaru 7")]
    public static implicit operator BlockMedia(BlockMediaType cicm)
    {
        if(cicm is null) return null;

        var media = new BlockMedia
        {
            Image             = cicm.Image,
            Size              = cicm.Size,
            Sequence          = cicm.Sequence,
            Manufacturer      = cicm.Manufacturer,
            Model             = cicm.Model,
            Serial            = cicm.Serial,
            Firmware          = cicm.Firmware,
            PartNumber        = cicm.PartNumber,
            SerialNumber      = cicm.SerialNumber,
            PhysicalBlockSize = cicm.PhysicalBlockSize,
            LogicalBlockSize  = cicm.LogicalBlockSize,
            LogicalBlocks     = cicm.LogicalBlocks,
            Scans             = cicm.Scans,
            ATA               = cicm.ATA,
            Pci               = cicm.PCI,
            Pcmcia            = cicm.PCMCIA,
            SecureDigital     = cicm.SecureDigital,
            MultiMediaCard    = cicm.MultiMediaCard,
            SCSI              = cicm.SCSI,
            Usb               = cicm.USB,
            Mam               = cicm.MAM,
            Heads             = cicm.HeadsSpecified ? cicm.Heads : null,
            Cylinders         = cicm.CylindersSpecified ? cicm.Cylinders : null,
            SectorsPerTrack   = cicm.SectorsPerTrackSpecified ? cicm.SectorsPerTrack : null,
            CopyProtection    = cicm.CopyProtection,
            Dimensions        = cicm.Dimensions,
            MediaType         = cicm.DiskType,
            MediaSubType      = cicm.DiskSubType,
            Interface         = cicm.Interface
        };

        if(cicm.Checksums is not null)
        {
            media.Checksums = [];

            foreach(Schemas.ChecksumType chk in cicm.Checksums) media.Checksums.Add(chk);
        }

        if(cicm.ContentChecksums is not null)
        {
            media.ContentChecksums = [];

            foreach(Schemas.ChecksumType chk in cicm.ContentChecksums) media.ContentChecksums.Add(chk);
        }

        if(cicm.VariableBlockSize is not null)
        {
            media.VariableBlockSize = [];

            foreach(BlockSizeType blkSize in cicm.VariableBlockSize) media.VariableBlockSize.Add(blkSize);
        }

        if(cicm.TapeInformation is not null)
        {
            media.TapeInformation = [];

            foreach(TapePartitionType tapeInformation in cicm.TapeInformation)
                media.TapeInformation.Add(tapeInformation);
        }

        if(cicm.FileSystemInformation is not null)
        {
            media.FileSystemInformation = [];

            foreach(PartitionType fsInfo in cicm.FileSystemInformation) media.FileSystemInformation.Add(fsInfo);
        }

        if(cicm.DumpHardwareArray is null) return media;

        media.DumpHardware = [];

        foreach(DumpHardwareType hw in cicm.DumpHardwareArray) media.DumpHardware.Add(hw);

        return media;
    }
}

/// <summary>A flux capture of a track of a block media, as the image holds it</summary>
public class BlockFlux
{
    /// <summary>Physical head</summary>
    public uint Head { get; set; }
    /// <summary>Physical cylinder</summary>
    public uint Cylinder { get; set; }
    /// <summary>Quarter or half step, 0 normally</summary>
    public byte SubTrack { get; set; }
    /// <summary>Which capture of the track it is, as several may be kept</summary>
    public uint CaptureIndex { get; set; }
    /// <summary>Resolution of the index pulses, in picoseconds</summary>
    public ulong IndexResolution { get; set; }
    /// <summary>Resolution of the flux transitions, in picoseconds</summary>
    public ulong DataResolution { get; set; }
    /// <summary>Number of flux transitions</summary>
    public ulong Transitions { get; set; }
    /// <summary>Number of index pulses</summary>
    public uint IndexPulses { get; set; }
    /// <summary>Duration of the capture, in picoseconds</summary>
    public ulong Duration { get; set; }
    /// <summary>Checksums of the flux transitions, as the image stores them</summary>
    public List<Checksum> Checksums { get; set; }
    /// <summary>Checksums of the index pulses, as the image stores them</summary>
    public List<Checksum> IndexChecksums { get; set; }
}

/// <summary>
///     How a floppy track read while it was dumped, as the dumper measured it from its flux: nothing of it is stored
///     elsewhere, as it depends on the drive and the dump, not on the disk alone
/// </summary>
public class BlockFloppyTrack
{
    /// <summary>Physical head</summary>
    public uint Head { get; set; }
    /// <summary>Physical cylinder</summary>
    public uint Cylinder { get; set; }
    /// <summary>Quarter or half step, 0 normally</summary>
    public byte SubTrack { get; set; }
    /// <summary>Flux captures of the track the dump kept</summary>
    public uint Captures { get; set; }
    /// <summary>Rotation speed, from its index pulses</summary>
    public double? Rpm { get; set; }
    /// <summary>Cell time, in picoseconds</summary>
    public ulong? CellTime { get; set; }
    /// <summary>Signal quality: the share of flux intervals that fall in the encoding's bands, from 0 to 1</summary>
    public double? SignalQuality { get; set; }
    /// <summary>Encoding it was decoded as</summary>
    public string Encoding { get; set; }
    /// <summary>Level of the floppy's density line it was read at: Low or High</summary>
    public string DensityLine { get; set; }
    /// <summary>Why the density line was at that level</summary>
    public string DensityReason { get; set; }
    /// <summary>Decoder that read its sectors</summary>
    public string Decoder { get; set; }
    /// <summary>Version of the decoder</summary>
    public string DecoderVersion { get; set; }
}

/// <summary>The bitstream of a track of a block media, as the image holds it</summary>
public class BlockBitstream
{
    /// <summary>Physical head</summary>
    public uint Head { get; set; }
    /// <summary>Physical cylinder</summary>
    public uint Cylinder { get; set; }
    /// <summary>Quarter or half step, 0 normally</summary>
    public byte SubTrack { get; set; }
    /// <summary>Encoding of the track</summary>
    public string Encoding { get; set; }
    /// <summary>How the bitstream was built: from one revolution, several, imported...</summary>
    public string Construction { get; set; }
    /// <summary>Number of cells</summary>
    public ulong Cells { get; set; }
    /// <summary>Nominal duration of a cell, in picoseconds; 0 if unknown</summary>
    public ulong NominalCellTime { get; set; }
    /// <summary>Number of index pulses in the bitstream</summary>
    public uint IndexPulses { get; set; }
    /// <summary>Cell where the write of the track started and ended, if known</summary>
    public uint? WriteSplice { get; set; }
    /// <summary>Cells identical in every revolution it was built from, per 10 000, if known</summary>
    public ushort? Agreement { get; set; }
    /// <summary>Whether it has a weak mask: cells that read differently on every revolution</summary>
    public bool WeakMask { get; set; }
    /// <summary>Number of flux captures it was built from</summary>
    public uint Sources { get; set; }
    /// <summary>Checksums of the cells, packed most significant bit first</summary>
    public List<Checksum> Checksums { get; set; }
}

public class BlockTrack
{
    public Image          Image          { get; set; }
    public ulong          Size           { get; set; }
    public ushort         Head           { get; set; }
    public uint           Cylinder       { get; set; }
    public ulong          StartSector    { get; set; }
    public ulong          EndSector      { get; set; }
    public ulong          Sectors        { get; set; }
    public uint           BytesPerSector { get; set; }
    public List<Checksum> Checksums      { get; set; }
    public string         Format         { get; set; }

    [Obsolete("Will be removed in Aaru 7")]
    public static implicit operator BlockTrack(BlockTrackType cicm)
    {
        if(cicm is null) return null;

        var trk = new BlockTrack
        {
            Image          = cicm.Image,
            Size           = cicm.Size,
            Head           = cicm.Head,
            Cylinder       = cicm.Cylinder,
            StartSector    = cicm.StartSector,
            EndSector      = cicm.EndSector,
            Sectors        = cicm.Sectors,
            BytesPerSector = cicm.BytesPerSector,
            Format         = cicm.Format
        };

        if(cicm.Checksums is null) return trk;

        trk.Checksums = [];

        foreach(Schemas.ChecksumType chk in cicm.Checksums) trk.Checksums.Add(chk);

        return trk;
    }
}