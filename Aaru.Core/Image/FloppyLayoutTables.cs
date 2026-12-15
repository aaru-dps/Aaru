// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FloppyLayoutTables.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Rows of the address mappings, skew tables and piece tables of a floppy image, as text.
//
// --[ License ] --------------------------------------------------------------
//
//     This program is free software: you can redistribute it and/or modify
//     it under the terms of the GNU General public License as
//     published by the Free Software Foundation, either version 3 of the
//     License, or (at your option) any later version.
//
//     This program is distributed in the hope that it will be useful,
//     but WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//     GNU General public License for more details.
//
//     You should have received a copy of the GNU General public License
//     along with this program.  If not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System.Collections.Generic;
using System.Linq;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;

namespace Aaru.Core.Image;

/// <summary>A row of the table of address mappings of a floppy image</summary>
/// <param name="Region">User or overflow, with the ID fields the mapping does not check</param>
/// <param name="Cylinders">First and last physical track covered</param>
/// <param name="Heads">First and last head covered</param>
/// <param name="SectorsPerTrack">Sector IDs per track</param>
/// <param name="FirstSectorId">Sector ID of the first sector</param>
/// <param name="SectorSize">Bytes of user data of each sector</param>
/// <param name="FirstAddress">First sector address of the mapping in the image</param>
/// <param name="SkewTable">Skew table, piece table or stream the mapping names, "-" for none</param>
public sealed record FloppyMappingRow(string Region, string Cylinders, string Heads, string SectorsPerTrack,
                                      string FirstSectorId, string SectorSize, string FirstAddress, string SkewTable);

/// <summary>A row of a piece table of a floppy image</summary>
/// <param name="Kind">Sector or alias</param>
/// <param name="Head">Head, relative to the mapping's first</param>
/// <param name="SectorId">Sector ID of the physical sector</param>
/// <param name="SizeCode">Size code of the physical sector</param>
/// <param name="Skip">Logical sectors at its start that belong to no position</param>
/// <param name="Positions">Positions of the cylinder it covers</param>
/// <param name="Source">Positions it reads, for an alias</param>
public sealed record FloppyPieceRow(string Kind, string Head, string SectorId, string SizeCode, string Skip,
                                    string Positions, string Source);

/// <summary>A piece table with its rows</summary>
/// <param name="Number">Number of the table, from 1</param>
/// <param name="Title">Title of the table</param>
/// <param name="Rows">Its pieces</param>
public sealed record FloppyPieceTableRows(byte Number, string Title, IReadOnlyList<FloppyPieceRow> Rows);

/// <summary>
///     The address mappings, skew tables and piece tables of a floppy image as rows of text, for a window that
///     shows how the sectors of the image are addressed
/// </summary>
public sealed class FloppyLayoutTables
{
    /// <summary>Rows of the address mappings</summary>
    public IReadOnlyList<FloppyMappingRow> Mappings { get; init; } = [];

    /// <summary>Each skew table, from 1, as a line of text: the position in the track of each sector ID</summary>
    public IReadOnlyList<string> SkewTables { get; init; } = [];

    /// <summary>The piece tables</summary>
    public IReadOnlyList<FloppyPieceTableRows> PieceTables { get; init; } = [];

    /// <summary>Whether there is nothing to show: the image has no mapping, skew or piece table</summary>
    public bool IsEmpty => Mappings.Count == 0 && SkewTables.Count == 0 && PieceTables.Count == 0;

    /// <summary>Whether an image has a floppy layout to show: mappings or tracks with a layout</summary>
    /// <param name="image">The image</param>
    /// <returns><c>true</c> if it is a floppy image with mappings or tracks</returns>
    public static bool HasLayout(IBaseImage image) =>
        image is IFloppyImage { FloppyMappings.Count: > 0 } or IFloppyImage { FloppyTracks.Count: > 0 };

    /// <summary>Makes the rows of a floppy image</summary>
    /// <param name="image">The image</param>
    /// <returns>The rows</returns>
    public static FloppyLayoutTables FromImage(IFloppyImage image)
    {
        List<FloppyMappingRow> mappings = [];

        foreach(FloppyMapping mapping in image.FloppyMappings ?? [])
        {
            string region = mapping.Region == FloppyMappingRegion.Overflow
                                ? Localization.Core.Floppy_region_Overflow
                                : Localization.Core.Floppy_region_User;

            // ID fields the mapping does not check, and whether it covers every other track
            List<string> notChecked = [];

            if(mapping.Flags.HasFlag(FloppyMappingFlags.AnyIdCylinder))
                notChecked.Add(Localization.Core.Floppy_mapping_any_id_cylinder);

            if(mapping.Flags.HasFlag(FloppyMappingFlags.AnyIdHead))
                notChecked.Add(Localization.Core.Floppy_mapping_any_id_head);

            if(mapping.Flags.HasFlag(FloppyMappingFlags.DoubleStep))
                notChecked.Add(Localization.Core.Floppy_mapping_double_step);

            if(mapping.Flags.HasFlag(FloppyMappingFlags.IdCylinderFromOne))
                notChecked.Add(Localization.Core.Floppy_mapping_id_cylinder_from_one);

            if(mapping.Flags.HasFlag(FloppyMappingFlags.IdCylinderIsTrack))
                notChecked.Add(Localization.Core.Floppy_mapping_id_cylinder_is_track);

            if(mapping.Flags.HasFlag(FloppyMappingFlags.NoIdFields))
                notChecked.Add(Localization.Core.Floppy_mapping_no_id_fields);

            if(notChecked.Count > 0) region = $"{region} ({string.Join(", ", notChecked)})";

            // Overflow addresses come after the user sectors
            ulong firstAddress = mapping.Region == FloppyMappingRegion.Overflow
                                     ? image.Info.Sectors + mapping.FirstLba
                                     : mapping.FirstLba;

            // A mapping with pieces names a piece table instead of a skew table, and a stream mapping its stream
            string skewTable = (mapping.Flags & FloppyMappingFlags.Pieces) != 0
                                   ? string.Format(Localization.Core.Floppy_mapping_pieces_0, mapping.SkewTable)
                                   : (mapping.Flags & FloppyMappingFlags.Stream) != 0
                                       ? string.Format(Localization.Core.Floppy_mapping_stream_0_1,
                                                       mapping.SkewTable,
                                                       mapping.StreamBytes)
                                       : mapping.SkewTable == 0
                                           ? "-"
                                           : mapping.SkewTable.ToString();

            mappings.Add(new FloppyMappingRow(region,
                                              $"{mapping.FirstCylinder}-{mapping.LastCylinder}",
                                              $"{mapping.FirstHead}-{mapping.LastHead}",
                                              mapping.SectorsPerTrack.ToString(),
                                              mapping.FirstSectorId.ToString(),
                                              mapping.SectorSize.ToString(),
                                              firstAddress.ToString(),
                                              skewTable));
        }

        List<string> skewTables = [];

        if(image.FloppySkewTables is not null)
        {
            foreach(KeyValuePair<byte, ushort[]> table in image.FloppySkewTables.OrderBy(static t => t.Key))
            {
                skewTables.Add(string.Format(Localization.Core.Floppy_skew_table_0_1,
                                             table.Key,
                                             string.Join(" ",
                                                         table.Value.Select(static e => e == FloppyLayout.SKEW_NO_SECTOR
                                                                                            ? "-"
                                                                                            : e.ToString()))));
            }
        }

        List<FloppyPieceTableRows> pieceTables = [];

        if(image.FloppyPieceTables is not null)
        {
            foreach(KeyValuePair<byte, FloppyPiece[]> table in image.FloppyPieceTables.OrderBy(static t => t.Key))
            {
                List<FloppyPieceRow> rows = [];

                foreach(FloppyPiece piece in table.Value)
                {
                    bool sector = piece.Kind == FloppyPieceKind.Sector;

                    string kind = piece.Kind switch
                                  {
                                      FloppyPieceKind.Sector => Localization.Core.Floppy_piece_kind_Sector,
                                      FloppyPieceKind.Alias  => Localization.Core.Floppy_piece_kind_Alias,
                                      _                      => ((byte)piece.Kind).ToString()
                                  };

                    rows.Add(new FloppyPieceRow(kind,
                                                sector ? piece.Head.ToString() : "-",
                                                sector ? $"0x{piece.SectorId:X2}" : "-",
                                                sector ? piece.SizeCode.ToString() : "-",
                                                sector ? piece.Skip.ToString() : "-",
                                                $"{piece.FirstPosition}-{piece.FirstPosition + piece.Count - 1}",
                                                sector ? "-" : $"{piece.Source}-{piece.Source + piece.Count - 1}"));
                }

                pieceTables.Add(new FloppyPieceTableRows(table.Key,
                                                         string.Format(Localization.Core.Title_Floppy_piece_table_0,
                                                                       table.Key),
                                                         rows));
            }
        }

        return new FloppyLayoutTables
        {
            Mappings    = mappings,
            SkewTables  = skewTables,
            PieceTables = pieceTables
        };
    }
}