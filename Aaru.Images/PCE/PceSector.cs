// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : PceSector.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Sectors of the PCE emulator's sector images (PSI and PFDC).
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
using System.Linq;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;

namespace Aaru.Images;

/// <summary>A sector of the PCE emulator's sector images (PSI and PFDC), as they record it</summary>
sealed class PceSector
{
    /// <summary>Alternate readings of the same physical sector, in the order the image has them</summary>
    public readonly List<PceSector> Alternates = [];
    /// <summary>Data, <c>null</c> for a sector with no data field</summary>
    public byte[] Data;
    /// <summary>Data field read with a CRC error</summary>
    public bool DataCrcError;
    /// <summary>Data field with a deleted data mark</summary>
    public bool Deleted;
    /// <summary>Encoding and density, one of the <c>ENCODING_</c> constants</summary>
    public ushort Encoding;
    /// <summary>Format byte of a Macintosh GCR address field</summary>
    public byte GcrFormat;
    /// <summary>ID field read with a CRC error</summary>
    public bool IdCrcError;
    /// <summary>Cylinder of the ID field</summary>
    public ushort IdCylinder;
    /// <summary>Head of the ID field</summary>
    public ushort IdHead;
    /// <summary>Sector number of the ID field</summary>
    public ushort IdSector;
    /// <summary>ID field with no data field after it</summary>
    public bool NoDataMark;
    /// <summary>Physical cylinder</summary>
    public ushort PhysicalCylinder;
    /// <summary>Physical head</summary>
    public ushort PhysicalHead;
    /// <summary>Position of the sector, in data bits from the start of the track, if known</summary>
    public uint? Position;
    /// <summary>Time to read the data field, in data bits; 0 if not recorded</summary>
    public uint ReadTime;
    /// <summary>Size code of the ID field, <c>null</c> to take it from the data's size</summary>
    public byte? SizeCode;
    /// <summary>Tag bytes (the 12 of a Macintosh GCR sector), <c>null</c> if none</summary>
    public byte[] Tags;
    /// <summary>Weak bit mask of the data, <c>null</c> if none</summary>
    public byte[] Weak;

    /// <summary>Unknown encoding</summary>
    public const ushort ENCODING_UNKNOWN = 0x0000;
    /// <summary>IBM FM, single density (125 kbit/s)</summary>
    public const ushort ENCODING_FM_SD = 0x0001;
    /// <summary>IBM FM at 250 kbit/s, as 8" disks</summary>
    public const ushort ENCODING_FM_HD = 0x8001;
    /// <summary>IBM MFM, double density (250 kbit/s)</summary>
    public const ushort ENCODING_MFM_DD = 0x0002;
    /// <summary>IBM MFM, high density (500 kbit/s)</summary>
    public const ushort ENCODING_MFM_HD = 0x8002;
    /// <summary>IBM MFM, extra density (1000 kbit/s)</summary>
    public const ushort ENCODING_MFM_ED = 0x4002;
    /// <summary>Macintosh GCR</summary>
    public const ushort ENCODING_GCR = 0x0003;

    /// <summary>Bytes of the tags of a Macintosh GCR sector</summary>
    public const int MAC_TAG_SIZE = 12;

    /// <summary>Size code of the data's size: the smallest n with 128 × 2^n at least that size</summary>
    public byte EffectiveSizeCode
    {
        get
        {
            if(SizeCode.HasValue) return SizeCode.Value;

            int  size = Data?.Length ?? 0;
            byte n    = 0;

            while(128 << n < size && n < 15) n++;

            return n;
        }
    }

    /// <summary>The encoding and data rate in kbit/s of a PCE encoding</summary>
    public static (FloppyEncoding encoding, ushort rate) ToFloppy(ushort encoding) => encoding switch
    {
        ENCODING_FM_SD  => (FloppyEncoding.Fm, 125),
        ENCODING_FM_HD  => (FloppyEncoding.Fm, 250),
        ENCODING_MFM_DD => (FloppyEncoding.Mfm, 250),
        ENCODING_MFM_HD => (FloppyEncoding.Mfm, 500),
        ENCODING_MFM_ED => (FloppyEncoding.Mfm, 1000),
        ENCODING_GCR    => (FloppyEncoding.SonyGcr, 0),
        _               => (FloppyEncoding.Unknown, 0)
    };

    /// <summary>The PCE encoding of an encoding at a data rate, <c>null</c> if PCE has none for it</summary>
    /// <param name="encoding">Encoding</param>
    /// <param name="rate">Data rate in kbit/s, 0 if unknown</param>
    public static ushort? FromFloppy(FloppyEncoding encoding, ushort rate) => encoding switch
    {
        FloppyEncoding.Fm or FloppyEncoding.EmuFm or FloppyEncoding.AtariFm => rate >= 200
                                                                                   ? ENCODING_FM_HD
                                                                                   : ENCODING_FM_SD,
        FloppyEncoding.Mfm or FloppyEncoding.AmigaMfm or FloppyEncoding.AtariMfm or FloppyEncoding.Aed6200P =>
            rate switch
            {
                >= 750 => ENCODING_MFM_ED,
                >= 375 => ENCODING_MFM_HD,
                _      => ENCODING_MFM_DD
            },
        FloppyEncoding.SonyGcr => ENCODING_GCR,
        FloppyEncoding.Unknown => ENCODING_UNKNOWN,
        _                      => null
    };

    /// <summary>
    ///     Builds the physical layout of the sectors of an image: a track for each physical cylinder and head, its
    ///     sectors in the order of the image, each followed by its alternates as twins
    /// </summary>
    /// <param name="sectors">Sectors, in the order of the image</param>
    /// <returns>The layout, completed</returns>
    public static FloppyLayout BuildLayout(IEnumerable<PceSector> sectors)
    {
        FloppyLayout layout = new();

        // Sectors of each track, tracks in the order they first appear
        Dictionary<(ushort cylinder, ushort head), List<PceSector>> tracks = new();
        List<(ushort cylinder, ushort head)>                        order  = [];

        foreach(PceSector sector in sectors)
        {
            (ushort cylinder, ushort head) key = (sector.PhysicalCylinder, sector.PhysicalHead);

            if(!tracks.TryGetValue(key, out List<PceSector> list))
            {
                list        = [];
                tracks[key] = list;
                order.Add(key);
            }

            list.Add(sector);
        }

        foreach((ushort cylinder, ushort head) key in order)
        {
            List<PceSector> list = tracks[key];

            // The encoding of most of the track's sectors is the track's
            ushort trackEncoding = list.GroupBy(static s => s.Encoding)
                                       .OrderByDescending(static g => g.Count())
                                       .First()
                                       .Key;

            (FloppyEncoding encoding, ushort rate) = ToFloppy(trackEncoding);

            layout.AddTrack(new FloppyTrackInfo
            {
                Head         = key.head,
                Track        = key.cylinder,
                Encoding     = encoding,
                Flags        = FloppyTrackFlags.Complete,
                DataRateKbps = rate
            });

            foreach(PceSector sector in list)
            {
                AddSector(layout, sector, trackEncoding);

                foreach(PceSector alternate in sector.Alternates) AddSector(layout, alternate, trackEncoding);
            }
        }

        layout.Complete();

        return layout;
    }

    /// <summary>Adds a sector to its track of a layout</summary>
    static void AddSector(FloppyLayout layout, PceSector sector, ushort trackEncoding)
    {
        bool gcr = sector.Encoding == ENCODING_GCR;

        FloppySectorInfo info = new()
        {
            IdCylinder = sector.IdCylinder,
            IdHead     = (byte)sector.IdHead,
            IdSector   = sector.IdSector,
            IdSizeCode = gcr ? (byte)2 : sector.EffectiveSizeCode,
            IdFormat   = gcr ? sector.GcrFormat : (byte)0,
            Encoding   = sector.Encoding == trackEncoding ? FloppyEncoding.Unknown : ToFloppy(sector.Encoding).encoding,
            Status     = SectorStatus.Dumped
        };

        // Positions are in data bits, half the cells of FM and MFM
        if(sector.Position is { } position) info.BitOffset = gcr ? position : position * 2;

        if(gcr) info.Flags |= FloppySectorFlags.NoSizeCode;

        if(sector.IdCylinder != sector.PhysicalCylinder || sector.IdHead != sector.PhysicalHead)
            info.Flags |= FloppySectorFlags.IdMismatch;

        if(sector.IdCrcError) info.Flags |= FloppySectorFlags.IdCrcError;

        if(sector.Deleted) info.Flags |= FloppySectorFlags.DeletedMark;

        Dictionary<SectorTagType, byte[]> tags = null;
        byte[]                            data = sector.Data;
        byte[]                            lng  = null;

        if(sector.NoDataMark || data is null)
        {
            info.Flags  |= FloppySectorFlags.NoDataField;
            info.Status =  SectorStatus.NotDumped;
            data        =  null;
        }
        else
        {
            if(sector.DataCrcError)
            {
                info.Flags  |= FloppySectorFlags.DataCrcError;
                info.Status =  SectorStatus.Errored;
            }

            if(sector.Weak is not null && sector.Weak.Any(static b => b != 0))
            {
                info.Flags |= FloppySectorFlags.Weak;
                tags       =  new Dictionary<SectorTagType, byte[]>
                {
                    [SectorTagType.FloppyWeakMask] = sector.Weak
                };
            }

            // The tags of a Macintosh sector follow its data in its long form, as Aaru reads Sony disks
            if(sector.Tags is { Length: > 0 })
            {
                tags                             ??= new Dictionary<SectorTagType, byte[]>();
                tags[SectorTagType.AppleSonyTag] =   sector.Tags;
                lng                              =   new byte[data.Length + sector.Tags.Length];
                Array.Copy(data,        0, lng, 0,           data.Length);
                Array.Copy(sector.Tags, 0, lng, data.Length, sector.Tags.Length);
            }
        }

        layout.AddSector(sector.PhysicalHead, sector.PhysicalCylinder, 0, info, data, lng, tags);
    }
}