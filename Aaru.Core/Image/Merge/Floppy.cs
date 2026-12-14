using System.Collections.Generic;
using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Localization;

namespace Aaru.Core.Image;

public sealed partial class Merger
{
    /// <summary>If the merge copies the physical layout of floppies: both images have tracks, the output stores them</summary>
    static bool MergesFloppyLayout(IMediaImage primary, IMediaImage secondary, IBaseWritableImage output) =>
        primary is IFloppyImage { FloppyTracks.Count: > 0 }   &&
        secondary is IFloppyImage { FloppyTracks.Count: > 0 } &&
        output is IWritableFloppyImage;

    /// <summary>
    ///     Checks the floppy layouts can be merged: both images must have one, the output must store them, and the
    ///     images must have the same address mappings, or the primary's are used when forced. Otherwise the merge goes
    ///     on by address only when forced, and the layouts are lost
    /// </summary>
    ErrorNumber ValidateFloppyLayouts(IMediaImage primary, IMediaImage secondary, IBaseWritableImage output)
    {
        var primaryFloppy   = primary as IFloppyImage;
        var secondaryFloppy = secondary as IFloppyImage;
        bool primaryHas     = primaryFloppy is { FloppyTracks.Count: > 0 };
        bool secondaryHas   = secondaryFloppy is { FloppyTracks.Count: > 0 };

        if(!primaryHas && !secondaryHas) return ErrorNumber.NoError;

        // The layout of one image cannot be merged with the sectors of the other: it is lost
        if(primaryHas != secondaryHas)
        {
            if(!force)
            {
                StoppingErrorMessage?.Invoke(UI.Only_one_image_has_a_floppy_track_layout_not_continuing +
                                             System.Environment.NewLine                               +
                                             UI.If_you_dont_care_use_force_option);

                return ErrorNumber.DataWillBeLost;
            }

            ErrorMessage?.Invoke(UI.Only_one_image_has_a_floppy_track_layout_continuing);

            return ErrorNumber.NoError;
        }

        if(output is not IWritableFloppyImage)
        {
            if(!force)
            {
                StoppingErrorMessage?.Invoke(UI.Output_format_cannot_store_the_floppy_track_layout_not_continuing +
                                             System.Environment.NewLine                                         +
                                             UI.If_you_dont_care_use_force_option);

                return ErrorNumber.DataWillBeLost;
            }

            ErrorMessage?.Invoke(UI.Output_format_cannot_store_the_floppy_track_layout_continuing);

            return ErrorNumber.NoError;
        }

        // Mappings with pieces give their addresses by their piece tables, that must be the same too
        if(primaryFloppy.FloppyMappings.SequenceEqual(secondaryFloppy.FloppyMappings) &&
           FloppyLayoutComparison.SamePieceTables(primaryFloppy.FloppyPieceTables, secondaryFloppy.FloppyPieceTables))
            return ErrorNumber.NoError;

        if(!force)
        {
            StoppingErrorMessage?.Invoke(UI.Images_have_different_floppy_address_mappings_cannot_merge +
                                         System.Environment.NewLine                                   +
                                         UI.If_you_dont_care_use_force_option);

            return ErrorNumber.InvalidArgument;
        }

        ErrorMessage?.Invoke(UI.Images_have_different_floppy_address_mappings_using_primary);

        return ErrorNumber.NoError;
    }

    /// <summary>
    ///     Merges two floppy images track by track: a track only one image has is copied whole; for a track both have,
    ///     the better one (with sectors, then complete, then with more dumped sectors, then the primary's) is the base,
    ///     that gives the order of the sectors, and the sectors only the other track has are appended. Of a sector both
    ///     tracks have, with the same ID and occurrence, the primary's is kept when it is dumped, unless the sector
    ///     selection takes its address, a user or an overflow one, from the secondary image and that one is dumped.
    /// </summary>
    /// <param name="fromSecondary">Addresses to take from the secondary image, overflow ones after the user sectors</param>
    ErrorNumber MergeFloppy(IFloppyImage primary, IFloppyImage secondary, IWritableFloppyImage output, bool useLong,
                            HashSet<ulong> fromSecondary)
    {
        UpdateStatus?.Invoke(UI.Setting_floppy_address_mappings);

        foreach(KeyValuePair<byte, ushort[]> table in primary.FloppySkewTables.OrderBy(static t => t.Key))
        {
            if(output.SetFloppySkewTable(table.Key, table.Value)) continue;

            StoppingErrorMessage?.Invoke(string.Format(UI.Error_0_setting_floppy_skew_table_1_not_continuing,
                                                       output.ErrorMessage,
                                                       table.Key));

            return ErrorNumber.WriteError;
        }

        foreach(KeyValuePair<byte, FloppyPiece[]> table in primary.FloppyPieceTables.OrderBy(static t => t.Key))
        {
            if(output.SetFloppyPieceTable(table.Key, table.Value)) continue;

            StoppingErrorMessage?.Invoke(string.Format(UI.Error_0_setting_floppy_piece_table_1_not_continuing,
                                                       output.ErrorMessage,
                                                       table.Key));

            return ErrorNumber.WriteError;
        }

        if(primary.FloppyMappings.Count > 0 && !output.SetFloppyMappings(primary.FloppyMappings.ToArray()))
        {
            StoppingErrorMessage?.Invoke(string.Format(UI.Error_0_setting_floppy_address_mappings_not_continuing,
                                                       output.ErrorMessage));

            return ErrorNumber.WriteError;
        }

        // Tags inline in the long sectors are merged with them
        SectorTagType[] tags = useLong
                                   ? ((IMediaImage)primary).Info.ReadableSectorTags
                                                           .Union(((IMediaImage)secondary).Info.ReadableSectorTags)
                                                           .Where(static t => t is not (SectorTagType.AppleSonyTag
                                                                                        or SectorTagType.AppleProfileTag
                                                                                        or SectorTagType.AppleWidgetTag
                                                                                        or SectorTagType.PriamDataTowerTag))
                                                           .Where(t => ((IBaseWritableImage)output).SupportedSectorTags
                                                                          .Contains(t))
                                                           .ToArray()
                                   : [];

        Dictionary<(uint head, ushort track, byte subTrack), FloppyTrackInfo> primaryTracks =
            primary.FloppyTracks.ToDictionary(static t => (t.Head, t.Track, t.SubTrack));

        Dictionary<(uint head, ushort track, byte subTrack), FloppyTrackInfo> secondaryTracks =
            secondary.FloppyTracks.ToDictionary(static t => (t.Head, t.Track, t.SubTrack));

        (uint head, ushort track, byte subTrack)[] keys =
            primaryTracks.Keys.Union(secondaryTracks.Keys).Order().ToArray();

        InitProgress?.Invoke();

        for(var i = 0; i < keys.Length; i++)
        {
            if(_aborted) break;

            (uint head, ushort track, byte subTrack) key = keys[i];

            UpdateProgress?.Invoke(string.Format(UI.Merging_track_0_of_head_1, key.track, key.head), i + 1,
                                   keys.Length);

            List<Slot> slots1 = primaryTracks.ContainsKey(key) ? ReadSlots(primary, key, useLong, tags) : null;
            List<Slot> slots2 = secondaryTracks.ContainsKey(key) ? ReadSlots(secondary, key, useLong, tags) : null;

            FloppyTrackInfo info;
            List<Slot>      merged;

            if(slots2 is null)
            {
                info   = primaryTracks[key];
                merged = slots1;
            }
            else if(slots1 is null)
            {
                info   = secondaryTracks[key];
                merged = slots2;
            }
            else
            {
                bool primaryIsBase = Score(primaryTracks[key], slots1).CompareTo(Score(secondaryTracks[key], slots2)) >=
                                     0;

                info = primaryIsBase ? primaryTracks[key] : secondaryTracks[key];

                // Only the sectors the selection lists are taken from the secondary image when the primary has them
                bool Listed(Slot s) => s.Info.AddressKind is FloppyAddressKind.User or FloppyAddressKind.Overflow &&
                                       s.Info.TwinIndex == 0                                                    &&
                                       fromSecondary.Contains(s.Info.SectorAddress);

                merged = primaryIsBase
                             ? MergeSlots(slots1, slots2, (p, _) => Listed(p))
                             : MergeSlots(slots2, slots1, (_, p) => !Listed(p));
            }

            // A track with sectors is not unformatted, whatever the track taken as base said
            if(merged.Count > 0) info.Flags &= ~FloppyTrackFlags.Unformatted;

            ErrorNumber errno = WriteTrack(output, info, merged, useLong);

            if(errno != ErrorNumber.NoError) return errno;
        }

        EndProgress?.Invoke();

        return ErrorNumber.NoError;
    }

    /// <summary>How good a track is: with sectors first, then complete, then the more dumped sectors it has</summary>
    static (int sectors, int complete, int dumped) Score(FloppyTrackInfo info, List<Slot> slots) =>
        (slots.Count > 0 ? 1 : 0, (info.Flags & FloppyTrackFlags.Complete) != 0 ? 1 : 0, slots.Count(static s => s.Good));

    /// <summary>
    ///     The base track's sectors, those it lacks or has bad replaced by the other track's dumped ones with the same ID
    ///     and occurrence, then the sectors only the other track has
    /// </summary>
    /// <param name="preferOther">If the other track's sector, dumped, replaces the base's dumped one: (base, other)</param>
    static List<Slot> MergeSlots(List<Slot> baseSlots, List<Slot> otherSlots, System.Func<Slot, Slot, bool> preferOther)
    {
        Dictionary<SectorKey, Slot> others = Keyed(otherSlots);
        HashSet<SectorKey>          used   = [];
        var                         merged = new List<Slot>();

        foreach((Slot slot, SectorKey? key) in KeyedList(baseSlots))
        {
            Slot chosen = slot;

            if(key.HasValue && others.TryGetValue(key.Value, out Slot other))
            {
                used.Add(key.Value);

                if(other.Good && (!slot.Good || preferOther(slot, other))) chosen = other;
            }

            merged.Add(chosen);
        }

        merged.AddRange(KeyedList(otherSlots).Where(s => s.key.HasValue && !used.Contains(s.key.Value))
                                             .Select(static s => s.slot));

        return merged;
    }

    /// <summary>Each sector with its ID and its occurrence among the sectors with the same ID; none without an ID</summary>
    static List<(Slot slot, SectorKey? key)> KeyedList(List<Slot> slots)
    {
        var seen   = new Dictionary<SectorKey, int>();
        var result = new List<(Slot slot, SectorKey? key)>();

        foreach(Slot slot in slots)
        {
            if((slot.Info.Flags & FloppySectorFlags.NoIdField) != 0)
            {
                result.Add((slot, null));

                continue;
            }

            var id = new SectorKey(slot.Info.IdCylinder, slot.Info.IdHead, slot.Info.IdSector, slot.Info.IdSizeCode, 0);

            seen.TryGetValue(id, out int occurrence);
            seen[id] = occurrence + 1;
            result.Add((slot, id with
            {
                Occurrence = occurrence
            }));
        }

        return result;
    }

    static Dictionary<SectorKey, Slot> Keyed(List<Slot> slots) =>
        KeyedList(slots).Where(static s => s.key.HasValue).ToDictionary(static s => s.key.Value, static s => s.slot);

    /// <summary>Reads every sector of a track, with its data and tags</summary>
    static List<Slot> ReadSlots(IFloppyImage image, (uint head, ushort track, byte subTrack) key, bool useLong,
                                SectorTagType[] tags)
    {
        var slots = new List<Slot>();

        if(image.GetFloppyTrackLayout(key.head, key.track, key.subTrack, out _, out FloppySectorInfo[] sectors) !=
           ErrorNumber.NoError)
            return slots;

        for(uint i = 0; i < sectors.Length; i++)
        {
            ErrorNumber errno = useLong
                                    ? image.ReadFloppySectorLong(key.head, key.track, key.subTrack, i, out byte[] data,
                                                                 out _)
                                    : image.ReadFloppySector(key.head, key.track, key.subTrack, i, out data, out _);

            if(errno != ErrorNumber.NoError) data = null;

            var slotTags = new Dictionary<SectorTagType, byte[]>();

            foreach(SectorTagType tag in tags)
            {
                if(image.ReadFloppySectorTag(key.head, key.track, key.subTrack, i, tag, out byte[] value) ==
                   ErrorNumber.NoError &&
                   value is { Length: > 0 })
                    slotTags[tag] = value;
            }

            slots.Add(new Slot(sectors[i], data, slotTags));
        }

        return slots;
    }

    /// <summary>Writes a merged track, then the tags of its sectors</summary>
    ErrorNumber WriteTrack(IWritableFloppyImage output, FloppyTrackInfo info, List<Slot> slots, bool useLong)
    {
        var sectors = new FloppySectorInfo[slots.Count];
        var data    = new List<byte>();

        for(var i = 0; i < slots.Count; i++)
        {
            sectors[i]        = slots[i].Info;
            sectors[i].Offset = (uint)data.Count;
            sectors[i].Length = (uint)(slots[i].Data?.Length ?? 0);

            if(slots[i].Data != null) data.AddRange(slots[i].Data);
        }

        bool written = useLong
                           ? output.WriteFloppyTrackLong(info, sectors, data.ToArray())
                           : output.WriteFloppyTrack(info, sectors, data.ToArray());

        if(!written)
        {
            StoppingErrorMessage?.Invoke(string.Format(UI.Error_0_writing_track_1_of_head_2_not_continuing,
                                                       output.ErrorMessage,
                                                       info.Track,
                                                       info.Head));

            return ErrorNumber.WriteError;
        }

        for(uint slot = 0; slot < slots.Count; slot++)
        {
            foreach(KeyValuePair<SectorTagType, byte[]> tag in slots[(int)slot].Tags)
            {
                if(output.WriteFloppySectorTag(info.Head, info.Track, info.SubTrack, slot, tag.Key, tag.Value))
                    continue;

                ErrorMessage?.Invoke(string.Format(UI.Error_0_writing_tag_1_of_sector_2_of_track_3_of_head_4_continuing,
                                                   output.ErrorMessage,
                                                   tag.Key,
                                                   slot,
                                                   info.Track,
                                                   info.Head));
            }
        }

        return ErrorNumber.NoError;
    }

    /// <summary>A sector ID as recorded, and its occurrence among the sectors of its track with the same ID</summary>
    readonly record struct SectorKey(ushort Cylinder, byte Head, ushort Sector, byte SizeCode, int Occurrence);

    /// <summary>A sector of a track: its record, data and tags</summary>
    sealed record Slot(FloppySectorInfo Info, byte[] Data, Dictionary<SectorTagType, byte[]> Tags)
    {
        /// <summary>Dumped, with data</summary>
        public bool Good => Data != null && Info.Status == SectorStatus.Dumped;
    }
}
