using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.CommonTypes;

/// <summary>
///     Mappings with pieces: logical sectors placed in physical sectors of several sizes, as XDF, 2M and Kaypro
/// </summary>
[TestFixture]
[Category("Unit")]
public class FloppyPieceLayoutTests
{
    static FloppyMapping PiecesMapping(ulong firstLba, ushort firstCylinder, ushort lastCylinder,
                                       ushort sectorsPerTrack, byte table, byte lastHead = 1) => new()
    {
        FirstLba        = firstLba,
        Region          = FloppyMappingRegion.User,
        FirstCylinder   = firstCylinder,
        LastCylinder    = lastCylinder,
        FirstHead       = 0,
        LastHead        = lastHead,
        SectorsPerTrack = sectorsPerTrack,
        SectorSize      = 512,
        Order           = FloppyTrackOrder.Interleaved,
        SkewTable       = table,
        Flags           = FloppyMappingFlags.Pieces
    };

    static FloppyPiece SectorPiece(byte head, ushort id, byte sizeCode, ushort firstPosition, byte skip = 0) => new()
    {
        Kind          = FloppyPieceKind.Sector,
        Head          = head,
        SectorId      = id,
        SizeCode      = sizeCode,
        Skip          = skip,
        FirstPosition = firstPosition,
        Count         = (ushort)((128 << sizeCode) / 512 - skip)
    };

    static FloppyPiece AliasPiece(ushort firstPosition, ushort count, ushort source) => new()
    {
        Kind          = FloppyPieceKind.Alias,
        FirstPosition = firstPosition,
        Count         = count,
        Source        = source
    };

    static FloppySectorInfo Sector(ushort cylinder, byte head, ushort id, byte sizeCode) => new()
    {
        IdCylinder = cylinder,
        IdHead     = head,
        IdSector   = id,
        IdSizeCode = sizeCode,
        Status     = SectorStatus.Dumped
    };

    static byte[] Pattern(int length, int seed)
    {
        byte[] data = new byte[length];

        for(int i = 0; i < length; i++) data[i] = (byte)(seed * 13 + i * 7 + i / 512);

        return data;
    }

    /// <summary>
    ///     Cylinder 0 of an XDF 3.5" HD disk: head 0 has 11 sectors of 512 bytes, head 1 one of them, the FAT copy
    ///     aliased to the first FAT, the root directory and data, and positions no sector holds
    /// </summary>
    static FloppyPiece[] XdfCylinder0()
    {
        List<FloppyPiece> pieces = [];

        for(int i = 0; i < 11; i++) pieces.Add(SectorPiece(0, (ushort)(0x81 + i), 2, (ushort)i));

        pieces.Add(SectorPiece(1, 0x81, 2, 11));
        pieces.Add(AliasPiece(12, 11, 1));

        for(int i = 0; i < 14; i++) pieces.Add(SectorPiece(1, (ushort)(0x82 + i), 2, (ushort)(23 + i)));

        for(int i = 0; i < 4; i++) pieces.Add(SectorPiece(1, (ushort)(0x90 + i), 2, (ushort)(42 + i)));

        return pieces.ToArray();
    }

    /// <summary>The other cylinders of an XDF 3.5" HD disk: sectors of 1, 2, 8 and 0.5 KiB on each head</summary>
    static readonly FloppyPiece[] XdfCylinders =
    [
        SectorPiece(0, 0x83, 3, 0), SectorPiece(0, 0x84, 4, 2), SectorPiece(1, 0x86, 6, 6), SectorPiece(0, 0x82, 2, 22),
        SectorPiece(1, 0x82, 2, 23), SectorPiece(0, 0x86, 6, 24), SectorPiece(1, 0x84, 4, 40),
        SectorPiece(1, 0x83, 3, 44)
    ];

    static readonly FloppyMapping[] XdfMappings =
    [
        PiecesMapping(0, 0, 0, 23, 1), PiecesMapping(46, 1, 79, 23, 2)
    ];

    /// <summary>Adds a track and its sectors, each with its own pattern</summary>
    static void AddTrack(FloppyLayout layout, uint head, ushort track, IEnumerable<FloppySectorInfo> sectors,
                         Dictionary<(uint head, ushort track, ushort id), byte[]> data)
    {
        layout.AddTrack(new FloppyTrackInfo
        {
            Head     = head,
            Track    = track,
            Encoding = FloppyEncoding.Mfm,
            Flags    = FloppyTrackFlags.Complete
        });

        foreach(FloppySectorInfo sector in sectors)
        {
            byte[] bytes = Pattern(128 << sector.IdSizeCode, (int)(track * 512 + head * 256 + sector.IdSector));
            data[(head, track, sector.IdSector)] = bytes;
            layout.AddSector(head, track, 0, sector, bytes);
        }
    }

    /// <summary>
    ///     An XDF disk with cylinders 0 to 2: cylinder 1 head 0 also has a sector not in the table and a second copy of
    ///     one that is
    /// </summary>
    static FloppyLayout Xdf(out Dictionary<(uint head, ushort track, ushort id), byte[]> data)
    {
        FloppyLayout layout = new();
        data = [];

        layout.SetPieceTable(1, XdfCylinder0());
        layout.SetPieceTable(2, XdfCylinders);
        layout.SetMappings(XdfMappings);

        AddTrack(layout, 0, 0, Enumerable.Range(0x81, 11).Select(static id => Sector(0, 0, (ushort)id, 2)), data);

        AddTrack(layout, 1, 0, Enumerable.Range(0x81, 19).Select(static id => Sector(0, 1, (ushort)id, 2)), data);

        for(ushort cylinder = 1; cylinder <= 2; cylinder++)
        {
            ushort c = cylinder;

            List<FloppySectorInfo> head0 =
            [
                Sector(c, 0, 0x83, 3), Sector(c, 0, 0x84, 4), Sector(c, 0, 0x82, 2), Sector(c, 0, 0x86, 6)
            ];

            if(cylinder == 1) head0.Add(Sector(c, 0, 0x85, 2));

            AddTrack(layout, 0, cylinder, head0, data);

            AddTrack(layout, 1, cylinder,
                     [Sector(c, 1, 0x86, 6), Sector(c, 1, 0x82, 2), Sector(c, 1, 0x84, 4), Sector(c, 1, 0x83, 3)],
                     data);
        }

        // A second copy of a sector already at its address, after the others of the track
        layout.AddSector(0, 1, 0, Sector(1, 0, 0x83, 3), Pattern(1024, 0x99));

        layout.Complete();

        return layout;
    }

    /// <summary>The part of a physical sector's data that is a logical sector</summary>
    static byte[] Part(byte[] data, int index) => data.Skip(index * 512).Take(512).ToArray();

    [Test]
    public void PieceHasLibaaruformatLayout()
    {
        Marshal.SizeOf<FloppyPiece>().Should().Be(12);
        Marshal.OffsetOf<FloppyPiece>(nameof(FloppyPiece.SectorId)).ToInt32().Should().Be(2);
        Marshal.OffsetOf<FloppyPiece>(nameof(FloppyPiece.SizeCode)).ToInt32().Should().Be(4);
        Marshal.OffsetOf<FloppyPiece>(nameof(FloppyPiece.Skip)).ToInt32().Should().Be(5);
        Marshal.OffsetOf<FloppyPiece>(nameof(FloppyPiece.FirstPosition)).ToInt32().Should().Be(6);
        Marshal.OffsetOf<FloppyPiece>(nameof(FloppyPiece.Count)).ToInt32().Should().Be(8);
        Marshal.OffsetOf<FloppyPiece>(nameof(FloppyPiece.Source)).ToInt32().Should().Be(10);
    }

    [Test]
    public void XdfSectorsGetTheAddressOfTheirFirstLogicalSector()
    {
        FloppyLayout layout = Xdf(out _);

        layout.UserSectors.Should().Be(80 * 46);
        layout.OverflowSectors.Should().Be(2);
        layout.Geometry.Should().Be(((ushort)80, (byte)2, (ushort)23));
        layout.SectorSize.Should().Be(512);
        layout.FloppyPieceTables.Keys.Should().BeEquivalentTo(new byte[] { 1, 2 });

        layout.GetFloppyTrackLayout(0, 0, 0, out _, out FloppySectorInfo[] sectors).Should().Be(ErrorNumber.NoError);
        sectors.Select(static s => s.SectorAddress).
                Should().
                Equal(Enumerable.Range(0, 11).Select(static a => (ulong)a));

        layout.GetFloppyTrackLayout(1, 0, 0, out _, out sectors).Should().Be(ErrorNumber.NoError);

        sectors.Select(static s => s.SectorAddress).
                Should().
                Equal(new ulong[] { 11 }.Concat(Enumerable.Range(23, 14).Select(static a => (ulong)a)).
                                         Concat(Enumerable.Range(42, 4).Select(static a => (ulong)a)));

        layout.GetFloppyTrackLayout(0, 1, 0, out FloppyTrackInfo track, out sectors).
               Should().
               Be(ErrorNumber.NoError);

        // 0x83, 0x84, 0x82, 0x86, then the sector not in the table and the second 0x83, both loose
        sectors.Select(static s => s.SectorAddress).Should().Equal(46ul, 48, 68, 70, 3680, 3681);

        sectors.Select(static s => s.AddressKind).
                Should().
                Equal(FloppyAddressKind.User, FloppyAddressKind.User, FloppyAddressKind.User, FloppyAddressKind.User,
                      FloppyAddressKind.Overflow, FloppyAddressKind.Overflow);

        sectors.Should().OnlyContain(static s => s.TwinIndex == 0);
        track.Flags.Should().NotHaveFlag(FloppyTrackFlags.Mapped);

        layout.GetFloppyTrackLayout(1, 1, 0, out _, out sectors).Should().Be(ErrorNumber.NoError);
        sectors.Select(static s => s.SectorAddress).Should().Equal(52ul, 69, 86, 90);

        layout.GetFloppyTrackLayout(0, 2, 0, out track, out sectors).Should().Be(ErrorNumber.NoError);
        sectors.Select(static s => s.SectorAddress).Should().Equal(92ul, 94, 114, 116);
        track.Flags.Should().HaveFlag(FloppyTrackFlags.Mapped);

        layout.HasTwins.Should().BeFalse();
    }

    [Test]
    public void XdfReadsLogicalSectorsFromTheirPieces()
    {
        FloppyLayout layout = Xdf(out Dictionary<(uint head, ushort track, ushort id), byte[]> data);

        // Cylinder 1, in position order: every logical sector is its part of the physical sector holding it
        List<byte> expected = [];
        expected.AddRange(data[(0, 1, 0x83)]);
        expected.AddRange(data[(0, 1, 0x84)]);
        expected.AddRange(data[(1, 1, 0x86)]);
        expected.AddRange(data[(0, 1, 0x82)]);
        expected.AddRange(data[(1, 1, 0x82)]);
        expected.AddRange(data[(0, 1, 0x86)]);
        expected.AddRange(data[(1, 1, 0x84)]);
        expected.AddRange(data[(1, 1, 0x83)]);

        layout.ReadSectors(46, false, 46, out byte[] buffer, out SectorStatus[] statuses).
               Should().
               Be(ErrorNumber.NoError);

        buffer.Should().Equal(expected);
        statuses.Should().OnlyContain(static s => s == SectorStatus.Dumped);

        layout.ReadSector(49, false, out buffer, out SectorStatus status).Should().Be(ErrorNumber.NoError);
        buffer.Should().Equal(Part(data[(0, 1, 0x84)], 1));
        status.Should().Be(SectorStatus.Dumped);

        // The second copy of 0x83 is loose, the first one stays at its address
        layout.ReadSector(47, false, out buffer, out _).Should().Be(ErrorNumber.NoError);
        buffer.Should().Equal(Part(data[(0, 1, 0x83)], 1));
        layout.ReadSector(3681, false, out buffer, out _).Should().Be(ErrorNumber.NoError);
        buffer.Should().Equal(Pattern(1024, 0x99));

        // A sector not in the table is loose, whole
        layout.ReadSector(3680, false, out buffer, out _).Should().Be(ErrorNumber.NoError);
        buffer.Should().Equal(data[(0, 1, 0x85)]);

        // A track not imaged reads as not dumped
        layout.ReadSector(50 * 46 + 3, false, out buffer, out status).Should().Be(ErrorNumber.NoError);
        buffer.Should().HaveCount(512).And.OnlyContain(static b => b == 0);
        status.Should().Be(SectorStatus.NotDumped);

        // Logical sectors have no twins
        layout.ReadSectorTwin(49, false, 1, out _, out _).Should().Be(ErrorNumber.OutOfRange);
    }

    [Test]
    public void XdfAliasesReadTheirSourceAndAbsentPositionsAreNotDumped()
    {
        FloppyLayout layout = Xdf(out Dictionary<(uint head, ushort track, ushort id), byte[]> data);

        for(ulong i = 0; i < 11; i++)
        {
            layout.ReadSector(12 + i, false, out byte[] alias, out SectorStatus status).
                   Should().
                   Be(ErrorNumber.NoError);

            layout.ReadSector(1 + i, false, out byte[] source, out _).Should().Be(ErrorNumber.NoError);

            alias.Should().Equal(source);
            status.Should().Be(SectorStatus.Dumped);
        }

        layout.ReadSector(22, false, out byte[] buffer, out _).Should().Be(ErrorNumber.NoError);
        buffer.Should().Equal(data[(1, 0, 0x81)]);

        for(ulong address = 37; address <= 41; address++)
        {
            layout.ReadSector(address, false, out buffer, out SectorStatus status).Should().Be(ErrorNumber.NoError);
            buffer.Should().HaveCount(512).And.OnlyContain(static b => b == 0);
            status.Should().Be(SectorStatus.NotDumped);
        }

        // An absent position has no physical sector; a logical sector is in the one holding it, an alias in the one
        // it reads
        layout.FloppyAddressToSlot(37, false, 0, out _, out _, out _, out _).Should().Be(ErrorNumber.SectorNotFound);

        layout.FloppyAddressToSlot(49, false, 0, out uint head, out ushort track, out byte subTrack, out uint slot).
               Should().
               Be(ErrorNumber.NoError);

        (head, track, subTrack, slot).Should().Be((0u, (ushort)1, (byte)0, 1u));

        layout.FloppyAddressToSlot(12, false, 0, out head, out track, out subTrack, out slot).
               Should().
               Be(ErrorNumber.NoError);

        (head, track, subTrack, slot).Should().Be((0u, (ushort)0, (byte)0, 1u));

        layout.GetSectorTwinCount(49, false, out uint count).Should().Be(ErrorNumber.NoError);
        count.Should().Be(1);
        layout.GetSectorTwinCount(12, false, out count).Should().Be(ErrorNumber.NoError);
        count.Should().Be(0);
        layout.GetSectorTwinCount(37, false, out count).Should().Be(ErrorNumber.NoError);
        count.Should().Be(0);
    }

    [Test]
    public void XdfPhysicalSectorsReadWhole()
    {
        FloppyLayout layout = Xdf(out Dictionary<(uint head, ushort track, ushort id), byte[]> data);

        layout.FindFloppySector(1, 1, 0, 0x86, 0, out uint slot).Should().Be(ErrorNumber.NoError);

        layout.ReadFloppySector(1, 1, 0, slot, out byte[] buffer, out FloppySectorInfo info).
               Should().
               Be(ErrorNumber.NoError);

        buffer.Should().Equal(data[(1, 1, 0x86)]);
        info.SectorAddress.Should().Be(52);

        layout.ReadFloppyTrack(0, 2, 0, out buffer, out FloppySectorInfo[] sectors).Should().Be(ErrorNumber.NoError);

        buffer.Should().
               Equal(data[(0, 2, 0x83)].Concat(data[(0, 2, 0x84)]).
                                        Concat(data[(0, 2, 0x82)]).
                                        Concat(data[(0, 2, 0x86)]));

        sectors.Select(static s => s.Length).Should().Equal(1024u, 2048, 512, 8192);
    }

    [Test]
    public void PiecesMappingsGiveNoAddressThroughTheSkewPath()
    {
        FloppyLayout.MappingAddress(XdfMappings[1], null, 0, 1, 0x83, out _).Should().BeFalse();

        FloppyLayout.PieceAddress(XdfMappings[1], XdfCylinders, 1, 79, 0x83, 3, out ulong address, out ushort count).
                     Should().
                     BeTrue();

        address.Should().Be(46 + 78 * 46 + 44);
        count.Should().Be(2);

        // The size code must be the table's
        FloppyLayout.PieceAddress(XdfMappings[1], XdfCylinders, 1, 79, 0x83, 2, out _, out _).Should().BeFalse();

        FloppyLayout.MappingSectors(XdfMappings[1]).Should().Be(79 * 46);
    }

    [Test]
    public void InvalidPieceTablesAreRefused()
    {
        FloppyLayout.IsValidPieceTable(XdfCylinder0()).Should().BeTrue();
        FloppyLayout.IsValidPieceTable(XdfCylinders).Should().BeTrue();
        FloppyLayout.IsValidPieceTable([]).Should().BeFalse();
        FloppyLayout.IsValidPieceTable(null).Should().BeFalse();

        // Overlapping positions
        FloppyLayout.IsValidPieceTable([SectorPiece(0, 1, 3, 0), SectorPiece(0, 2, 2, 1)]).Should().BeFalse();

        // The same physical sector twice
        FloppyLayout.IsValidPieceTable([SectorPiece(0, 1, 2, 0), SectorPiece(0, 1, 2, 1)]).Should().BeFalse();
        FloppyLayout.IsValidPieceTable([SectorPiece(0, 1, 2, 0), SectorPiece(0, 1, 3, 1)]).Should().BeFalse();
        FloppyLayout.IsValidPieceTable([SectorPiece(0, 1, 2, 0), SectorPiece(1, 1, 2, 1)]).Should().BeTrue();

        // An alias of a position no sector holds, or of another alias
        FloppyLayout.IsValidPieceTable([SectorPiece(0, 1, 2, 0), AliasPiece(1, 1, 2)]).Should().BeFalse();

        FloppyLayout.IsValidPieceTable([SectorPiece(0, 1, 2, 0), AliasPiece(1, 1, 0), AliasPiece(2, 1, 1)]).
                     Should().
                     BeFalse();

        // An alias naming a sector, or skipping
        FloppyLayout.IsValidPieceTable([SectorPiece(0, 1, 2, 0), AliasPiece(1, 1, 0) with { SectorId = 1 }]).
                     Should().
                     BeFalse();

        FloppyLayout.IsValidPieceTable([SectorPiece(0, 1, 2, 0), AliasPiece(1, 1, 0) with { Skip = 1 }]).
                     Should().
                     BeFalse();

        // No logical sectors, an unknown kind, a size code over 7
        FloppyLayout.IsValidPieceTable([SectorPiece(0, 1, 2, 0) with { Count = 0 }]).Should().BeFalse();

        FloppyLayout.IsValidPieceTable([SectorPiece(0, 1, 2, 0) with { Kind = (FloppyPieceKind)2 }]).
                     Should().
                     BeFalse();

        FloppyLayout.IsValidPieceTable([SectorPiece(0, 1, 2, 0) with { SizeCode = 8 }]).Should().BeFalse();

        FloppyLayout layout = new();
        Action set = () => layout.SetPieceTable(1, [SectorPiece(0, 1, 3, 0), SectorPiece(0, 2, 2, 1)]);
        set.Should().Throw<ArgumentException>();
        Action zero = () => layout.SetPieceTable(0, XdfCylinders);
        zero.Should().Throw<ArgumentException>();
    }

    [Test]
    public void PiecesMappingsMustFitTheirTable()
    {
        Dictionary<byte, FloppyPiece[]> tables = new()
        {
            [1] = XdfCylinder0(),
            [2] = XdfCylinders
        };

        FloppyLayout.ValidateMappings(XdfMappings, out ulong userEnd, out _, out _, null, tables).Should().BeTrue();
        userEnd.Should().Be(80 * 46);

        // No piece tables, or one not set
        FloppyLayout.ValidateMappings(XdfMappings, out _, out _, out _).Should().BeFalse();

        FloppyLayout.ValidateMappings([XdfMappings[0], XdfMappings[1] with { SkewTable = 3 }], out _, out _, out _,
                                      null, tables).
                     Should().
                     BeFalse();

        // Interleaved only, with first sector ID and size code 0
        FloppyLayout.ValidateMappings([XdfMappings[1] with { FirstLba = 0, Order = FloppyTrackOrder.SidesSequential }],
                                      out _, out _, out _, null, tables).
                     Should().
                     BeFalse();

        FloppyLayout.ValidateMappings([XdfMappings[1] with { FirstLba = 0, FirstSectorId = 1 }], out _, out _, out _,
                                      null, tables).
                     Should().
                     BeFalse();

        FloppyLayout.ValidateMappings([XdfMappings[1] with { FirstLba = 0, SizeCode = 2 }], out _, out _, out _, null,
                                      tables).
                     Should().
                     BeFalse();

        // Positions past the cylinder: one head only has 23 of them
        FloppyLayout.ValidateMappings([XdfMappings[1] with { FirstLba = 0, LastHead = 0 }], out _, out _, out _, null,
                                      tables).
                     Should().
                     BeFalse();

        // Logical sectors that are not the size of the physical sector
        Dictionary<byte, FloppyPiece[]> wrongCount = new()
        {
            [1] = [SectorPiece(0, 1, 3, 0) with { Count = 1 }]
        };

        FloppyLayout.ValidateMappings([PiecesMapping(0, 0, 0, 1, 1)], out _, out _, out _, null, wrongCount).
                     Should().
                     BeFalse();

        // A head the mapping does not have
        Dictionary<byte, FloppyPiece[]> wrongHead = new()
        {
            [1] = [SectorPiece(2, 1, 2, 0)]
        };

        FloppyLayout.ValidateMappings([PiecesMapping(0, 0, 0, 1, 1)], out _, out _, out _, null, wrongHead).
                     Should().
                     BeFalse();

        // Another mapping on the same tracks and heads, as a mapping with pieces spans every sector ID of them, or on
        // other tracks
        FloppyMapping ibm = new()
        {
            FirstLba        = 0,
            Region          = FloppyMappingRegion.Overflow,
            FirstCylinder   = 1,
            LastCylinder    = 79,
            FirstHead       = 0,
            LastHead        = 0,
            SectorsPerTrack = 4,
            FirstSectorId   = 0x80,
            SectorSize      = 512,
            SizeCode        = 2
        };

        FloppyLayout.ValidateMappings([XdfMappings[0], XdfMappings[1], ibm], out _, out _, out _, null, tables).
                     Should().
                     BeFalse();

        FloppyLayout.ValidateMappings([XdfMappings[0], XdfMappings[1], ibm with { FirstSectorId = 1 }], out _, out _,
                                      out _, null, tables).
                     Should().
                     BeFalse();

        FloppyMapping cylinder80 = ibm with
        {
            FirstCylinder = 80,
            LastCylinder = 80
        };

        FloppyLayout.ValidateMappings([XdfMappings[0], XdfMappings[1], cylinder80], out _, out _, out _, null, tables).
                     Should().
                     BeTrue();
    }

    [Test]
    public void KayproPiecesNumberSide1FromTen()
    {
        FloppyPiece[] table = Enumerable.Range(0, 20).
                                         Select(static i => SectorPiece((byte)(i / 10), (ushort)i, 2, (ushort)i)).
                                         ToArray();

        FloppyLayout layout = new();
        layout.SetPieceTable(1, table);
        layout.SetMappings([PiecesMapping(0, 0, 39, 10, 1)]);

        Dictionary<(uint head, ushort track, ushort id), byte[]> data = [];

        for(ushort cylinder = 0; cylinder < 40; cylinder++)
        {
            ushort c = cylinder;

            AddTrack(layout, 0, cylinder, Enumerable.Range(0, 10).Select(id => Sector(c, 0, (ushort)id, 2)), data);

            AddTrack(layout, 1, cylinder, Enumerable.Range(10, 10).Select(id => Sector(c, 1, (ushort)id, 2)), data);
        }

        layout.Complete();

        layout.UserSectors.Should().Be(800);
        layout.OverflowSectors.Should().Be(0);
        layout.Geometry.Should().Be(((ushort)40, (byte)2, (ushort)10));

        layout.GetFloppyTrackLayout(1, 7, 0, out FloppyTrackInfo track, out FloppySectorInfo[] sectors).
               Should().
               Be(ErrorNumber.NoError);

        sectors.Select(static s => s.SectorAddress).
                Should().
                Equal(Enumerable.Range(150, 10).Select(static a => (ulong)a));
        track.Flags.Should().HaveFlag(FloppyTrackFlags.Mapped);

        layout.ReadSector(155, false, out byte[] buffer, out SectorStatus status).Should().Be(ErrorNumber.NoError);
        buffer.Should().Equal(data[(1, 7, 15)]);
        status.Should().Be(SectorStatus.Dumped);
    }

    [Test]
    public void TwoMSkipsTheFirstHalfOfASectorAnAliasStandsFor()
    {
        // Cylinder 0 of a 2M disk: head 0 holds the boot sector and the first FAT; on head 1, position 22 reads the
        // FAT's last sector, and sector 1, of 1 KiB, holds position 23 in its second half
        List<FloppyPiece> pieces = [];

        for(int i = 0; i < 22; i++) pieces.Add(SectorPiece(0, (ushort)(i + 1), 2, (ushort)i));

        pieces.Add(AliasPiece(22, 1, 21));
        pieces.Add(SectorPiece(1, 1, 3, 23, 1));

        for(int i = 0; i < 20; i++) pieces.Add(SectorPiece(1, (ushort)(i + 2), 2, (ushort)(24 + i)));

        FloppyLayout.IsValidPieceTable(pieces.ToArray()).Should().BeTrue();

        Dictionary<byte, FloppyPiece[]> tables = new()
        {
            [1] = pieces.ToArray()
        };

        // A sector skipping one of its two logical sectors holds one
        FloppyLayout.ValidateMappings([PiecesMapping(0, 0, 0, 22, 1)], out _, out _, out _, null, tables).
                     Should().
                     BeTrue();

        tables[1] = pieces.Select(static p => p.Skip == 1 ? p with { Count = 2 } : p).ToArray();

        FloppyLayout.ValidateMappings([PiecesMapping(0, 0, 0, 22, 1)], out _, out _, out _, null, tables).
                     Should().
                     BeFalse();

        FloppyLayout layout = new();
        layout.SetPieceTable(1, pieces.ToArray());
        layout.SetMappings([PiecesMapping(0, 0, 0, 22, 1)]);

        Dictionary<(uint head, ushort track, ushort id), byte[]> data = [];

        AddTrack(layout, 0, 0, Enumerable.Range(1, 22).Select(static id => Sector(0, 0, (ushort)id, 2)), data);

        AddTrack(layout, 1, 0,
                 new[]
                 {
                     Sector(0, 1, 1, 3)
                 }.Concat(Enumerable.Range(2, 20).Select(static id => Sector(0, 1, (ushort)id, 2))),
                 data);

        layout.Complete();

        layout.UserSectors.Should().Be(44);
        layout.OverflowSectors.Should().Be(0);

        layout.ReadSector(22, false, out byte[] buffer, out _).Should().Be(ErrorNumber.NoError);
        buffer.Should().Equal(data[(0, 0, 22)]);

        layout.ReadSector(23, false, out buffer, out SectorStatus status).Should().Be(ErrorNumber.NoError);
        buffer.Should().Equal(Part(data[(1, 0, 1)], 1));
        status.Should().Be(SectorStatus.Dumped);

        layout.GetFloppyTrackLayout(1, 0, 0, out _, out FloppySectorInfo[] sectors).Should().Be(ErrorNumber.NoError);
        sectors[0].SectorAddress.Should().Be(23);

        layout.ReadFloppySector(1, 0, 0, 0, out buffer, out _).Should().Be(ErrorNumber.NoError);
        buffer.Should().Equal(data[(1, 0, 1)]);

        layout.FloppyAddressToSlot(23, false, 0, out uint head, out ushort track, out _, out uint slot).
               Should().
               Be(ErrorNumber.NoError);

        (head, track, slot).Should().Be((1u, (ushort)0, 0u));

        // The alias is in the sector it reads
        layout.FloppyAddressToSlot(22, false, 0, out head, out track, out _, out slot).Should().Be(ErrorNumber.NoError);

        (head, track, slot).Should().Be((0u, (ushort)0, 21u));
    }
}