// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DiscViewBuilder.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Builds the view of a floppy disk as rings of tracks from an image.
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

using System;
using System.Collections.Generic;
using System.Linq;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Core.Image;

namespace Aaru.Core.Graphics;

/// <summary>
///     A track to build a disc view from: its layout, the length of its bitstream, and how its sectors were read
/// </summary>
public struct DiscViewSource
{
    /// <summary>The track</summary>
    public FloppyTrackInfo Info;
    /// <summary>Its sectors in physical order, <c>null</c> or empty if none was found</summary>
    public FloppySectorInfo[] Sectors;
    /// <summary>Cells of the track's bitstream from index to index, 0 if unknown</summary>
    public uint Cells;
    /// <summary>
    ///     By sector, whether the recovery engine voted, spliced or repaired it; <c>null</c> when not known, as images
    ///     of sectors do not keep it
    /// </summary>
    public bool[] Reconstructed;
}

/// <summary>
///     Builds a <see cref="DiscView" />: the tracks of a floppy as rings, track 0 the innermost, and each sector a
///     wedge whose angle is the time from the index at which it passes under the head, clockwise from the top.
/// </summary>
/// <remarks>
///     <para>
///         A sector's address field starts at its <see cref="FloppySectorInfo.BitOffset" /> and its data field at its
///         <see cref="FloppySectorInfo.DataBitOffset" />, in cells from the index, out of the cells of the track's
///         bitstream. A track with no bitstream gets the cells its data rate and rotation speed give, and failing that,
///         those up to the end of its last sector. How many cells a field lasts is estimated from the track's encoding
///         and the sector's length, and cut where the next sector starts.
///     </para>
///     <para>
///         Where the positions are not known, every sector's offsets being 0 as images of sectors only store them, the
///         sectors are spread evenly around the ring in their physical order, each a slot of the same size with its
///         address field at the start, and the track says so in <see cref="DiscViewTrack.PositionsKnown" />. Sectors
///         the disk's address mappings have and a track lacks are counted as not found; they are drawn only when the
///         positions are not known, after the others, having no position of their own.
///     </para>
///     <para>Quarter and half tracks are left out: only whole steps are rings.</para>
/// </remarks>
public static partial class DiscViewBuilder
{
    /// <summary>Revolution of a slot of an evenly spread sector its address field takes</summary>
    const double SPREAD_ID = 0.12;

    /// <summary>Revolution of a slot of an evenly spread sector its data field ends at</summary>
    const double SPREAD_DATA_END = 0.88;

    /// <summary>Rotation speed taken when a track gives its data rate but not its speed</summary>
    const double DEFAULT_RPM = 300;

    /// <summary>
    ///     Builds the view of an image, the one what it holds allows. An image of bitstreams, with sectors or not, gets
    ///     a view of sectors where they are on the tracks: from its floppy track layouts if it has any, so a format's
    ///     own checks count, else from its bitstreams decoded in memory; never from its flux. An image of flux with no
    ///     bitstreams gets a view of flux, its density along each track, nothing decoded. An image of sectors alone
    ///     gets none: where its sectors are on the tracks is not known.
    /// </summary>
    /// <param name="image">The image</param>
    /// <returns>The view, its kind telling which, <c>null</c> if the image has none</returns>
    public static DiscView FromImage(IBaseImage image)
    {
        if(HasBitstreams(image))
        {
            if(image is IFloppyImage floppy && floppy.FloppyTracks is { Count: > 0 }) return FromFloppyImage(floppy);

            return FromDecoded(new Decode(image, null).DecodeBitstreamTracks());
        }

        return HasFlux(image) ? FromFluxImage((IFluxImage)image) : null;
    }

    /// <summary>Whether an image holds bitstreams: an image may be able to and hold none</summary>
    /// <param name="image">The image</param>
    /// <returns><c>true</c> if it holds any</returns>
    public static bool HasBitstreams(IBaseImage image)
    {
        return image is IBitstreamImage bitstreams                                                   &&
               bitstreams.GetAllBitstreams(out List<BitstreamInfo> infos) == ErrorNumber.NoError &&
               infos is { Count: > 0 };
    }

    /// <summary>Whether an image holds flux captures: an image may be able to and hold none</summary>
    /// <param name="image">The image</param>
    /// <returns><c>true</c> if it holds any</returns>
    public static bool HasFlux(IBaseImage image)
    {
        return image is IFluxImage flux                                                         &&
               flux.GetAllFluxCaptures(out List<FluxCapture> captures) == ErrorNumber.NoError &&
               captures is { Count: > 0 };
    }

    /// <summary>
    ///     Builds the view of an image that has floppy track layouts, with its bitstreams' lengths if it has any
    /// </summary>
    /// <param name="image">The image</param>
    /// <returns>The view, <c>null</c> if it has no tracks</returns>
    public static DiscView FromFloppyImage(IFloppyImage image)
    {
        Dictionary<(uint head, ushort track, byte subTrack), uint> cells = [];

        if(image is IBitstreamImage bitstreams                                                     &&
           bitstreams.GetAllBitstreams(out List<BitstreamInfo> infos) == ErrorNumber.NoError &&
           infos is not null)
        {
            foreach(BitstreamInfo info in infos) cells[(info.Head, info.Track, info.SubTrack)] = info.BitLength;
        }

        List<DiscViewSource> sources = [];

        foreach(FloppyTrackInfo track in image.FloppyTracks)
        {
            if(image.GetFloppyTrackLayout(track.Head, track.Track, track.SubTrack, out FloppyTrackInfo info,
                                          out FloppySectorInfo[] sectors) !=
               ErrorNumber.NoError)
                continue;

            sources.Add(new DiscViewSource
            {
                Info    = info,
                Sectors = sectors,
                Cells   = cells.GetValueOrDefault((info.Head, info.Track, info.SubTrack))
            });
        }

        return Build(sources, image.FloppyMappings, image.FloppySkewTables, image.FloppyPieceTables);
    }

    /// <summary>
    ///     Builds the view of tracks decoded in memory, their sectors judged and their address mappings given as
    ///     <c>image decode</c> does, by a floppy layout of them: a format's own check, as 2MGUI's sums, may tell a
    ///     sector right that its CRC does not
    /// </summary>
    /// <param name="decoded">The tracks</param>
    /// <returns>The view, <c>null</c> if there are no tracks</returns>
    public static DiscView FromDecoded(IReadOnlyList<DecodedTrack> decoded)
    {
        FloppyLayout layout = new();

        foreach(DecodedTrack track in decoded.Where(static t => t.Floppy is not null))
        {
            layout.AddTrack(track.Floppy.Info);

            foreach(FloppySectorInfo sector in track.Floppy.Sectors)
            {
                layout.AddSector(track.Head, track.Track, track.SubTrack, sector,
                                 track.Floppy.Data.AsSpan((int)sector.Offset, (int)sector.Length).ToArray());
            }
        }

        layout.Complete();

        List<DiscViewSource> sources = [];

        foreach(DecodedTrack track in decoded)
        {
            // A bitstream no decoder read: recorded data in an encoding not known
            FloppyTrackInfo info = track.Floppy?.Info ?? new FloppyTrackInfo
            {
                Head     = track.Head,
                Track    = track.Track,
                SubTrack = track.SubTrack
            };

            FloppySectorInfo[] sectors = (FloppySectorInfo[])(track.Floppy?.Sectors ?? []).Clone();

            if(sectors.Length > 0                                                                             &&
               layout.GetFloppyTrackLayout(track.Head, track.Track, track.SubTrack, out _,
                                           out FloppySectorInfo[] judged) ==
               ErrorNumber.NoError &&
               judged.Length == sectors.Length)
            {
                for(int s = 0; s < judged.Length; s++) sectors[s].Status = judged[s].Status;
            }

            sources.Add(new DiscViewSource
            {
                Info          = info,
                Sectors       = sectors,
                Cells         = track.Cells,
                Reconstructed = track.Reconstructed
            });
        }

        return Build(sources, layout.FloppyMappings, layout.FloppySkewTables, layout.FloppyPieceTables);
    }

    /// <summary>Builds the view of some tracks</summary>
    /// <param name="sources">The tracks, of any heads, in any order</param>
    /// <param name="mappings">
    ///     Address mappings of the disk, to count the sectors the tracks lack; <c>null</c> or empty to count none
    /// </param>
    /// <param name="skewTables">Skew tables the mappings name, by number</param>
    /// <param name="pieceTables">Piece tables the mappings name, by number</param>
    /// <returns>The view, <c>null</c> if there are no tracks</returns>
    public static DiscView Build(IReadOnlyList<DiscViewSource> sources, IReadOnlyList<FloppyMapping> mappings = null,
                                 IReadOnlyDictionary<byte, ushort[]> skewTables = null,
                                 IReadOnlyDictionary<byte, FloppyPiece[]> pieceTables = null)
    {
        List<DiscViewSource> whole = sources.Where(static s => s.Info.SubTrack == 0).ToList();

        if(whole.Count == 0) return null;

        return BuildRings(whole, mappings, skewTables, pieceTables, 0, 0, null);
    }

    /// <summary>Builds the view of whole tracks, with a given number of rings, step and heads if wanted</summary>
    /// <param name="whole">The whole tracks, of any heads, in any order, maybe none</param>
    /// <param name="mappings">Address mappings of the disk, or <c>null</c></param>
    /// <param name="skewTables">Skew tables the mappings name</param>
    /// <param name="pieceTables">Piece tables the mappings name</param>
    /// <param name="minRings">Rings the view has at least, 0 for those the tracks need</param>
    /// <param name="forcedStep">Physical tracks a ring stands for, 0 to tell from the tracks</param>
    /// <param name="forcedHeads">Heads of the view, <c>null</c> for those the tracks have</param>
    /// <returns>The view</returns>
    internal static DiscView BuildRings(IReadOnlyList<DiscViewSource> whole, IReadOnlyList<FloppyMapping> mappings,
                                        IReadOnlyDictionary<byte, ushort[]> skewTables,
                                        IReadOnlyDictionary<byte, FloppyPiece[]> pieceTables, int minRings,
                                        int forcedStep, uint[] forcedHeads)
    {
        // A disk recorded on every other track, as a 40-track disk in an 80-track drive, is the same medium as an
        // 80-track one: its tracks are drawn side by side from the hub, half their physical number, and the rest of it
        // is unformatted
        int step = forcedStep > 0 ? forcedStep : RingStep(whole.Select(static s => (int)s.Info.Track));

        int rings = Math.Max(minRings, whole.Count > 0 ? RingCount(whole.Max(static s => s.Info.Track), step) : 0);

        uint[] heads = forcedHeads ?? whole.Select(static s => s.Info.Head).Distinct().Order().ToArray();

        DiscViewSide[] sides = new DiscViewSide[heads.Length];

        for(int h = 0; h < heads.Length; h++)
        {
            DiscViewTrack[] tracks = new DiscViewTrack[rings];

            for(int t = 0; t < rings; t++)
            {
                tracks[t] = new DiscViewTrack
                {
                    Track      = (ushort)t,
                    Background = Untouched(t, rings, step),
                    Spans      = []
                };
            }

            HashSet<int> dumped = [];

            foreach(DiscViewSource source in whole.Where(s => s.Info.Head == heads[h]))
            {
                dumped.Add(source.Info.Track / step);

                int missing = Missing(source, mappings, skewTables, pieceTables);
                DiscViewTrack built = BuildTrack(source, missing);
                built.Track = (ushort)(source.Info.Track / step);

                tracks[built.Track] = built;
            }

            sides[h] = Side(heads[h], tracks, dumped);
        }

        return new DiscView
        {
            Sides    = sides,
            Rings    = rings,
            RingStep = step
        };
    }

    /// <summary>
    ///     Physical tracks a ring of the view stands for: 2 when the tracks present, two or more, are all even, as on a
    ///     disk recorded in a 40-track drive and read by an 80-track one, else 1
    /// </summary>
    /// <param name="tracks">Physical tracks present in the view</param>
    /// <returns>2 for a disk recorded on every other track, else 1</returns>
    public static int RingStep(IEnumerable<int> tracks)
    {
        int[] present = tracks.Distinct().ToArray();

        return present.Length >= 2 && present.All(static t => t % 2 == 0) ? 2 : 1;
    }

    /// <summary>
    ///     Rings of a disk: one for each physical track up to the last, and, when it is recorded on every other one, up
    ///     to the end of the 80 tracks its medium has
    /// </summary>
    /// <param name="last">Last physical track present</param>
    /// <param name="step">Physical tracks a ring stands for</param>
    /// <returns>The rings</returns>
    internal static int RingCount(int last, int step)
    {
        return step == 2 ? Math.Max(last + 2, 80) : last + 1;
    }

    /// <summary>What a ring nothing was dumped on is: unformatted past a disk read every other track</summary>
    /// <param name="ring">The ring</param>
    /// <param name="rings">Rings of the disk</param>
    /// <param name="step">Physical tracks a ring stands for</param>
    /// <returns>Its background</returns>
    internal static DiscViewArea Untouched(int ring, int rings, int step)
    {
        return step == 2 && ring >= rings / 2 ? DiscViewArea.Unformatted : DiscViewArea.NotDumped;
    }

    /// <summary>
    ///     What part of the view a sector's data is, by its status and flags: errored is bad, whatever its CRC flags
    ///     say
    /// </summary>
    /// <param name="sector">The sector</param>
    /// <param name="reconstructed">Whether the recovery engine voted, spliced or repaired it</param>
    /// <returns>The area</returns>
    public static DiscViewArea SectorArea(FloppySectorInfo sector, bool reconstructed)
    {
        if((sector.Flags & FloppySectorFlags.NoDataField) != 0 ||
           sector.Status is SectorStatus.NotDumped or SectorStatus.Unrecorded)
            return DiscViewArea.NotFound;

        if((sector.Flags & FloppySectorFlags.Weak) != 0) return DiscViewArea.Weak;

        // The status, not the CRC flags: a format's own check, as 2MGUI's sums, may tell right a sector whose CRC fails
        if(sector.Status == SectorStatus.Errored) return DiscViewArea.Bad;

        return reconstructed ? DiscViewArea.Recovered : DiscViewArea.Good;
    }

    /// <summary>Totals a side for its caption</summary>
    internal static DiscViewSide Side(uint head, DiscViewTrack[] tracks, ISet<int> dumped)
    {
        DiscViewSide side = new()
        {
            Head   = head,
            Tracks = tracks
        };

        foreach(DiscViewTrack track in tracks)
        {
            // Rings of a disk read every other track, past those dumped, are unformatted but not dumped
            if(!dumped.Contains(track.Track)) continue;

            side.DumpedTracks++;

            if(track.Background == DiscViewArea.Unformatted) side.UnformattedTracks++;

            side.Sectors    += track.Sectors;
            side.Read       += track.Good + track.Recovered;
            side.BadSectors += track.Weak + track.Bad + track.NotFound;
            side.Bytes      += track.Bytes;
        }

        side.Encodings = tracks.Where(static t => t.Background == DiscViewArea.Gap && t.Sectors > t.NotFound)
                               .GroupBy(static t => t.Encoding)
                               .OrderByDescending(static g => g.Count())
                               .ThenBy(static g => g.Key)
                               .Select(static g => g.Key)
                               .ToArray();

        return side;
    }

    /// <summary>The ring of a dumped track</summary>
    /// <param name="source">The track</param>
    /// <param name="missing">Sectors the disk's format has that the track lacks</param>
    internal static DiscViewTrack BuildTrack(DiscViewSource source, int missing)
    {
        FloppySectorInfo[] sectors = source.Sectors ?? [];

        DiscViewTrack track = new()
        {
            Track          = source.Info.Track,
            Encoding       = source.Info.Encoding,
            Background     = DiscViewArea.Gap,
            PositionsKnown = true,
            Spans          = []
        };

        if((source.Info.Flags & FloppyTrackFlags.Unformatted) != 0 && sectors.Length == 0)
        {
            track.Background = DiscViewArea.Unformatted;

            return track;
        }

        DiscViewArea[] areas = new DiscViewArea[sectors.Length];

        for(int i = 0; i < sectors.Length; i++)
        {
            bool reconstructed = source.Reconstructed is not null &&
                                 i < source.Reconstructed.Length  &&
                                 source.Reconstructed[i];

            areas[i] = SectorArea(sectors[i], reconstructed);

            switch(areas[i])
            {
                case DiscViewArea.Good:
                    track.Good++;
                    track.Bytes += sectors[i].Length;

                    break;
                case DiscViewArea.Recovered:
                    track.Recovered++;
                    track.Bytes += sectors[i].Length;

                    break;
                case DiscViewArea.Weak:
                    track.Weak++;

                    break;
                case DiscViewArea.Bad:
                    track.Bad++;

                    break;
                default:
                    track.NotFound++;

                    break;
            }
        }

        track.Sectors  =  sectors.Length + missing;
        track.NotFound += missing;

        if(sectors.Length == 0 && missing == 0) return track;

        bool   known = sectors.Any(static s => s.BitOffset != 0 || s.DataBitOffset != 0);
        double cells = known ? TrackCells(source, sectors) : 0;

        if(known && cells > 0)
            Place(track.Spans, sectors, areas, source.Info.Encoding, cells);
        else
        {
            track.PositionsKnown = false;
            Spread(track.Spans, sectors, areas, missing);
        }

        return track;
    }

    /// <summary>
    ///     Cells of a track: its bitstream's, else those its data rate and speed give, else those up to the end of its
    ///     last sector
    /// </summary>
    static double TrackCells(DiscViewSource source, FloppySectorInfo[] sectors)
    {
        if(source.Cells > 0) return source.Cells;

        // Two cells per bit of data at the controller's rate
        if(source.Info.DataRateKbps > 0)
        {
            double rpm = source.Info.Rpm > 0 ? source.Info.Rpm : DEFAULT_RPM;

            return source.Info.DataRateKbps * 1000.0 * 2 * 60 / rpm;
        }

        (double cellsPerByte, double idCells, double overhead) = Timing(source.Info.Encoding);

        return sectors.Max(s => Math.Max(s.BitOffset + idCells,
                                         s.DataBitOffset + overhead + DataLength(s) * cellsPerByte));
    }

    /// <summary>Bytes of a sector's data: its length, else the one its size code gives</summary>
    static double DataLength(FloppySectorInfo sector) =>
        sector.Length > 0 ? sector.Length : 128 << Math.Min((int)sector.IdSizeCode, 7);

    /// <summary>
    ///     How long the fields of an encoding are, roughly: cells per byte of data, cells of an address field, and
    ///     cells a data field has besides its data (sync, mark and check)
    /// </summary>
    static (double cellsPerByte, double idCells, double overhead) Timing(FloppyEncoding encoding) => encoding switch
    {
        FloppyEncoding.Fm or FloppyEncoding.EmuFm or FloppyEncoding.AtariFm => (16, 7 * 16, 3 * 16),

        // The Amiga's header is part of its sector, with no address field of its own
        FloppyEncoding.AmigaMfm => (16, 32 * 16, 0),

        // 6-and-2: 343 nibbles of 8 cells for 256 bytes; 5-and-3: 411
        FloppyEncoding.AppleGcr62 or FloppyEncoding.SonyGcr => (8 * 343 / 256.0, 14 * 8, 8 * 8),
        FloppyEncoding.AppleGcr53 => (8 * 411 / 256.0, 14 * 8, 8 * 8),

        // 4-to-5: 10 cells per byte
        FloppyEncoding.CommodoreGcr or FloppyEncoding.VictorGcr or FloppyEncoding.BrotherGcr => (10, 10 * 10,
            4 * 10),
        _ => (16, 10 * 16, 6 * 16)
    };

    /// <summary>Places the sectors where they are on the medium</summary>
    static void Place(List<DiscViewSpan> spans, FloppySectorInfo[] sectors, DiscViewArea[] areas,
                      FloppyEncoding encoding, double cells)
    {
        (double cellsPerByte, double idCells, double overhead) = Timing(encoding);

        // Where each sector starts, to cut the one before it there
        double[] starts = sectors.Select(static s => SectorStart(s)).Order().ToArray();

        double NextStart(double after)
        {
            foreach(double start in starts)
                if(start > after)
                    return start;

            // The first one after the index, a revolution later
            return starts[0] + cells;
        }

        for(int i = 0; i < sectors.Length; i++)
        {
            FloppySectorInfo sector = sectors[i];
            double           data   = sector.DataBitOffset;
            bool             hasId  = (sector.Flags & FloppySectorFlags.NoIdField) == 0;

            // Fields with the data in the same place as the address are headers of the sector itself
            double id = SectorStart(sector);

            if(hasId)
            {
                double idEnd = id < data ? Math.Min(id + idCells, data) : id + idCells;

                Add(spans, id / cells, idEnd / cells, DiscViewArea.IdField, i + 1, sector.IdSector);

                if(id >= data) data = idEnd;
            }

            if(areas[i] == DiscViewArea.NotFound && (sector.Flags & FloppySectorFlags.NoDataField) != 0)
            {
                // No data field: the slot where it would be, up to the next sector
                double after = hasId ? Math.Min(id + idCells * 4, NextStart(id)) : NextStart(id);
                Add(spans, (id + idCells) / cells, after / cells, DiscViewArea.NotFound, i + 1, sector.IdSector);

                continue;
            }

            double end = Math.Min(data + overhead + DataLength(sector) * cellsPerByte, NextStart(id));

            Add(spans, data / cells, end / cells, areas[i], i + 1, sector.IdSector, (uint)DataLength(sector));
        }
    }

    /// <summary>
    ///     Cell where a sector starts: its address field, or its data field if it has none or the address is a header
    ///     of the data, as the Amiga's
    /// </summary>
    static double SectorStart(FloppySectorInfo sector) =>
        (sector.Flags & FloppySectorFlags.NoIdField) == 0 && sector.BitOffset < sector.DataBitOffset
            ? sector.BitOffset
            : sector.DataBitOffset;

    /// <summary>Spreads the sectors evenly, in their order, the ones the track lacks after them</summary>
    static void Spread(List<DiscViewSpan> spans, FloppySectorInfo[] sectors, DiscViewArea[] areas, int missing)
    {
        int    count = areas.Length + missing;
        double slot  = 1.0 / count;

        for(int i = 0; i < count; i++)
        {
            double       start = i * slot;
            DiscViewArea area  = i < areas.Length ? areas[i] : DiscViewArea.NotFound;

            // A sector the track lacks has no ID known: -1
            int    number = i < areas.Length ? i + 1 : -1;
            ushort id     = i < areas.Length ? sectors[i].IdSector : (ushort)0;
            uint   length = i < areas.Length ? (uint)DataLength(sectors[i]) : 0;

            if(i < areas.Length) Add(spans, start, start + slot * SPREAD_ID, DiscViewArea.IdField, number, id);

            Add(spans, start + slot * SPREAD_ID, start + slot * SPREAD_DATA_END, area, number, id, length);
        }
    }

    /// <summary>Adds a span, as two if it runs through the index, and none if it is empty</summary>
    static void Add(List<DiscViewSpan> spans, double start, double end, DiscViewArea area, int sector = 0,
                    ushort sectorId = 0, uint length = 0)
    {
        if(end <= start) return;

        // Positions past the index are of the next revolution
        double turns = Math.Floor(start);
        start -= turns;
        end   -= turns;

        if(end > 1)
        {
            spans.Add(new DiscViewSpan
            {
                Start    = start,
                End      = 1,
                Area     = area,
                Sector   = sector,
                SectorId = sectorId,
                Length   = length
            });

            start = 0;
            end   = Math.Min(end - 1, 1);
        }

        spans.Add(new DiscViewSpan
        {
            Start    = start,
            End      = end,
            Area     = area,
            Sector   = sector,
            SectorId = sectorId,
            Length   = length
        });
    }

    /// <summary>
    ///     Sectors the disk's address mappings have on a track that it lacks: the IDs they give it that none of its
    ///     sectors has. Unformatted tracks lack none.
    /// </summary>
    static int Missing(DiscViewSource source, IReadOnlyList<FloppyMapping> mappings,
                       IReadOnlyDictionary<byte, ushort[]> skewTables,
                       IReadOnlyDictionary<byte, FloppyPiece[]> pieceTables)
    {
        if(mappings is not { Count: > 0 }) return 0;

        if((source.Info.Flags & FloppyTrackFlags.Unformatted) != 0) return 0;

        HashSet<ushort> expected = [];
        uint            head     = source.Info.Head;
        ushort          track    = source.Info.Track;

        foreach(FloppyMapping mapping in mappings)
        {
            if(head < mapping.FirstHead || head > mapping.LastHead || !FloppyLayout.MappingCoversTrack(mapping, track))
                continue;

            if((mapping.Flags & FloppyMappingFlags.Stream) != 0)
            {
                expected.Add(mapping.FirstSectorId);

                continue;
            }

            if((mapping.Flags & FloppyMappingFlags.Pieces) != 0)
            {
                if(pieceTables?.TryGetValue(mapping.SkewTable, out FloppyPiece[] pieces) != true) continue;

                foreach(FloppyPiece piece in pieces)
                {
                    if(piece.Kind == FloppyPieceKind.Sector && piece.Head == head - mapping.FirstHead)
                        expected.Add(piece.SectorId);
                }

                continue;
            }

            ushort[] skew = null;

            if(mapping.SkewTable != 0) skewTables?.TryGetValue(mapping.SkewTable, out skew);

            for(int n = 0; n < mapping.SectorsPerTrack; n++)
            {
                if(skew is not null && n < skew.Length && skew[n] == FloppyLayout.SKEW_NO_SECTOR) continue;

                expected.Add((ushort)(mapping.FirstSectorId + n));
            }
        }

        if(expected.Count == 0) return 0;

        expected.ExceptWith((source.Sectors ?? []).Select(static s => s.IdSector));

        return expected.Count;
    }
}