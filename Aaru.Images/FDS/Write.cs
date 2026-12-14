// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Write.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Writes Famicom Disk System disk images (.fds).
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

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Aaru.CommonTypes;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using Aaru.Logging;
using File = System.IO.File;

namespace Aaru.Images;

public sealed partial class Fds
{
#region IWritableImage Members

    /// <inheritdoc />
    public bool Create(string path,            MediaType mediaType, Dictionary<string, string> options, ulong sectors,
                       uint   negativeSectors, uint      overflowSectors, uint sectorSize)
    {
        _writeHeader = true;

        if(options != null && options.TryGetValue(HEADER_OPTION, out string value))
        {
            if(!bool.TryParse(value, out _writeHeader))
            {
                ErrorMessage = Localization.Fds_invalid_value_for_header_option;

                return false;
            }
        }

        try
        {
            using(new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None)) {}
        }
        catch(IOException ex)
        {
            ErrorMessage = string.Format(Localization.Could_not_create_new_image_file_exception_0, ex.Message);
            AaruLogging.Exception(ex, Localization.Could_not_create_new_image_file_exception_0, ex.Message);

            return false;
        }

        _writingPath  = path;
        _sidesToWrite = [];
        IsWriting     = true;
        ErrorMessage  = null;

        return true;
    }

    /// <inheritdoc />
    public bool SetGeometry(uint cylinders, uint heads, uint sectorsPerTrack) => true;

    /// <inheritdoc />
    public bool WriteMediaTag(byte[] data, MediaTagType tag)
    {
        ErrorMessage = Localization.Writing_media_tags_is_not_supported;

        return false;
    }

    /// <summary>The blocks of a side are of every size: they can only be written as the sectors of its track</summary>
    bool NeedsLayout()
    {
        ErrorMessage = Localization.Fds_is_written_from_a_floppy_layout_only;

        return false;
    }

    /// <inheritdoc />
    public bool WriteSector(byte[] data, ulong sectorAddress, bool negative, SectorStatus sectorStatus) =>
        NeedsLayout();

    /// <inheritdoc />
    public bool WriteSectorLong(byte[] data, ulong sectorAddress, bool negative, SectorStatus sectorStatus) =>
        NeedsLayout();

    /// <inheritdoc />
    public bool WriteSectors(byte[] data, ulong sectorAddress, bool negative, uint length,
                             SectorStatus[] sectorStatus) => NeedsLayout();

    /// <inheritdoc />
    public bool WriteSectorsLong(byte[] data, ulong sectorAddress, bool negative, uint length,
                                 SectorStatus[] sectorStatus) => NeedsLayout();

    /// <inheritdoc />
    public bool WriteSectorsTag(byte[] data, ulong sectorAddress, bool negative, uint length, SectorTagType tag) =>
        NeedsLayout();

    /// <inheritdoc />
    public bool WriteSectorTag(byte[] data, ulong sectorAddress, bool negative, SectorTagType tag) => NeedsLayout();

    /// <inheritdoc />
    public bool SetMetadata(Metadata metadata) => true;

    /// <inheritdoc />
    public bool SetDumpHardware(List<DumpHardware> dumpHardware) => true;

    /// <inheritdoc />
    public bool SetImageInfo(ImageInfo imageInfo) => true;

#endregion

#region IWritableFloppyImage Members

    /// <inheritdoc />
    /// <remarks>The image keeps no mappings: they are inferred again from the blocks when it is read</remarks>
    public bool SetFloppyMappings(FloppyMapping[] mappings) => true;

    /// <inheritdoc />
    public bool SetFloppySkewTable(byte table, ushort[] entries) => true;

    /// <inheritdoc />
    public bool SetFloppyPieceTable(byte table, FloppyPiece[] pieces) => true;

    /// <summary>The blocks to write of the side of a head and track, if it can be stored</summary>
    List<byte[]> Side(uint head, ushort track, byte subTrack)
    {
        if(!IsWriting)
        {
            ErrorMessage = Localization.Tried_to_write_on_a_non_writable_image;

            return null;
        }

        int side = (int)(track * 2 + head);

        if(head > 1 || subTrack != 0 || side >= MAX_SIDES)
        {
            ErrorMessage = string.Format(Localization.Fds_cannot_store_track_0_head_1_sub_track_2, track, head,
                                         subTrack);

            return null;
        }

        if(_sidesToWrite.TryGetValue(side, out List<byte[]> blocks)) return blocks;

        blocks              = [];
        _sidesToWrite[side] = blocks;

        return blocks;
    }

    /// <inheritdoc />
    /// <remarks>
    ///     The blocks are written in the order of the track, those with no data left out: the image has no room for
    ///     bad CRCs or missing blocks, so a block read wrong is written as it was read
    /// </remarks>
    public bool WriteFloppyTrack(FloppyTrackInfo info, FloppySectorInfo[] sectors, byte[] data)
    {
        List<byte[]> blocks = Side(info.Head, info.Track, info.SubTrack);

        if(blocks is null) return false;

        blocks.Clear();

        foreach(FloppySectorInfo sector in sectors.Where(static s => s.Length > 0 &&
                                                                     s.Status != SectorStatus.NotDumped))
            blocks.Add(data.AsSpan((int)sector.Offset, (int)sector.Length).ToArray());

        return true;
    }

    /// <inheritdoc />
    public bool WriteFloppyTrackLong(FloppyTrackInfo info, FloppySectorInfo[] sectors, byte[] data) =>
        WriteFloppyTrack(info, sectors, data);

    /// <inheritdoc />
    public bool WriteFloppySector(uint head, ushort track, byte subTrack, uint slot, FloppySectorInfo info,
                                  byte[] data)
    {
        List<byte[]> blocks = Side(head, track, subTrack);

        if(blocks is null) return false;

        while(blocks.Count <= slot) blocks.Add([]);

        blocks[(int)slot] = data ?? [];

        return true;
    }

    /// <inheritdoc />
    public bool WriteFloppySectorLong(uint head, ushort track, byte subTrack, uint slot, FloppySectorInfo info,
                                      byte[] data) => WriteFloppySector(head, track, subTrack, slot, info, data);

    /// <inheritdoc />
    public bool WriteFloppySectorTag(uint head, ushort track, byte subTrack, uint slot, SectorTagType tag, byte[] data)
    {
        ErrorMessage = string.Format(Localization.Unsupported_tag_type_0, tag);

        return false;
    }

    /// <inheritdoc />
    public bool SetFloppyTrackInfo(FloppyTrackInfo info) => Side(info.Head, info.Track, info.SubTrack) is not null;

    /// <inheritdoc />
    public bool ClearFloppyTrack(uint head, ushort track, byte subTrack)
    {
        if(Side(head, track, subTrack) is null) return false;

        _sidesToWrite.Remove((int)(track * 2 + head));

        return true;
    }

#endregion

    /// <inheritdoc />
    public bool Close()
    {
        if(!IsWriting)
        {
            ErrorMessage = Localization.Image_is_not_opened_for_writing;

            return false;
        }

        int sides = _sidesToWrite.Count == 0 ? 1 : _sidesToWrite.Keys.Max() + 1;

        byte[] image  = new byte[(_writeHeader ? HEADER_SIZE : 0) + sides * SIDE_SIZE];
        int    offset = 0;

        if(_writeHeader)
        {
            _signature.CopyTo(image, 0);
            image[4] = (byte)sides;
            offset   = HEADER_SIZE;
        }

        foreach(KeyValuePair<int, List<byte[]>> side in _sidesToWrite)
        {
            int pos = offset + side.Key * SIDE_SIZE;
            int end = pos + SIDE_SIZE;

            foreach(byte[] block in side.Value)
            {
                if(pos + block.Length > end)
                {
                    ErrorMessage = string.Format(Localization.Fds_side_0_does_not_fit, side.Key);

                    return false;
                }

                block.CopyTo(image, pos);
                pos += block.Length;
            }
        }

        try
        {
            File.WriteAllBytes(_writingPath, image);
        }
        catch(IOException ex)
        {
            ErrorMessage = string.Format(Localization.Could_not_create_new_image_file_exception_0, ex.Message);
            AaruLogging.Exception(ex, Localization.Could_not_create_new_image_file_exception_0, ex.Message);

            return false;
        }

        IsWriting    = false;
        ErrorMessage = "";

        return true;
    }
}