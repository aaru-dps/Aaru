// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FloppyLayoutComparisonTests.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru unit testing.
//
// --[ License ] --------------------------------------------------------------
//
//     This program is free software: you can redistribute it and/or modify
//     it under the terms of the GNU General Public License as
//     published by the Free Software Foundation, either version 3 of the
//     License, or (at your option) any later version.
//
//     This program is distributed in the hope that it will be useful,
//     but WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//     GNU General Public License for more details.
//
//     You should have received a copy of the GNU General Public License
//     along with this program.  If not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System.Linq;
using System.Reflection;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Core.Image;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Core;

[TestFixture]
[Category("Unit")]
public class FloppyLayoutComparisonTests
{
    /// <summary>Presents a floppy layout as a floppy image: it has every member the interface declares</summary>
    public class LayoutImage : DispatchProxy
    {
        public FloppyLayout Layout;

        /// <inheritdoc />
        protected override object Invoke(MethodInfo targetMethod, object[] args)
        {
            MethodInfo method = typeof(FloppyLayout).GetMethod(targetMethod!.Name,
                                                               targetMethod.GetParameters()
                                                                           .Select(static p => p.ParameterType)
                                                                           .ToArray());

            return method!.Invoke(Layout, args);
        }
    }

    static IFloppyImage Image(FloppyLayout layout)
    {
        IFloppyImage image = DispatchProxy.Create<IFloppyImage, LayoutImage>();
        ((LayoutImage)(object)image).Layout = layout;

        return image;
    }

    /// <summary>A DOS 360K disk; the given cylinders, its sector 3 of cylinder 5 with the given seed</summary>
    static FloppyLayout Disk(ushort cylinders, byte seed = 0, bool deletedSector = false, ushort unformatted = 0)
    {
        var layout = new FloppyLayout();

        for(ushort cylinder = cylinders; cylinder < cylinders + unformatted; cylinder++)
        for(byte head = 0; head < 2; head++)
        {
            layout.AddTrack(new FloppyTrackInfo
            {
                Head     = head,
                Track    = cylinder,
                Encoding = FloppyEncoding.Mfm,
                Flags    = FloppyTrackFlags.Unformatted
            });
        }

        for(ushort cylinder = 0; cylinder < cylinders; cylinder++)
        for(byte head = 0; head < 2; head++)
        for(ushort id = 1; id <= 9; id++)
        {
            var info = new FloppySectorInfo
            {
                IdCylinder = cylinder,
                IdHead     = head,
                IdSector   = id,
                IdSizeCode = 2,
                Status     = SectorStatus.Dumped,
                Flags = deletedSector && cylinder == 7 && head == 0 && id == 4
                            ? FloppySectorFlags.DeletedMark
                            : FloppySectorFlags.None
            };

            var data = new byte[512];
            data[0] = (byte)(cylinder + head + id + (cylinder == 5 && head == 1 && id == 3 ? seed : 0));

            layout.AddSector(head, cylinder, 0, info, data);
        }

        layout.Complete();

        return layout;
    }

    [Test]
    public void Same_layouts_match()
    {
        FloppyLayoutComparisonResult result = FloppyLayoutComparison.Compare(Image(Disk(40)), Image(Disk(40)));

        result.Match.Should().BeTrue();
        result.TracksCompared.Should().Be(80);
    }

    [Test]
    public void Unformatted_tracks_only_one_image_has_do_not_differ()
    {
        FloppyLayoutComparisonResult result =
            FloppyLayoutComparison.Compare(Image(Disk(40, unformatted: 40)), Image(Disk(40)));

        result.Match.Should().BeTrue();
        result.OnlyInFirst.Should().BeEmpty();
        result.UnformattedOnlyInFirst.Should().HaveCount(80);
        result.UnformattedOnlyInSecond.Should().BeEmpty();
    }

    [Test]
    public void Reports_tracks_data_and_records_that_differ()
    {
        FloppyLayoutComparisonResult result =
            FloppyLayoutComparison.Compare(Image(Disk(40)), Image(Disk(41, 1, true)));

        result.Match.Should().BeFalse();
        result.TracksCompared.Should().Be(80);
        result.OnlyInFirst.Should().BeEmpty();
        result.OnlyInSecond.Should().Equal(((uint)0, (ushort)40, (byte)0), ((uint)1, (ushort)40, (byte)0));

        // A 41 cylinder disk is a 40 cylinder one formatted past its end: the same mappings plus an overflow one
        result.MappingsDiffer.Should().BeTrue();

        result.Differences.Should().HaveCount(2);

        FloppyTrackDifference data = result.Differences.Single(static d => d.Track == 5 && d.Head == 1);
        data.Kind.Should().Be(FloppyTrackDifferenceKind.Data);
        data.Slots.Should().Equal(2u);

        result.Differences.Should().ContainSingle(d => d.Track == 7 && d.Head == 0).Which.Kind.Should()
              .Be(FloppyTrackDifferenceKind.Sectors);
    }
}