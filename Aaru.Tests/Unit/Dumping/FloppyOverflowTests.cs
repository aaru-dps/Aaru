// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FloppyOverflowTests.cs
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


using Aaru.CommonTypes.Enums;
using Aaru.Core.Devices.Dumping;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Dumping;

/// <summary>
///     What a floppy dump says of a track whose flux overflowed on every try: only a board with the packed encoding is
///     told to use it
/// </summary>
[TestFixture]
public class FloppyOverflowTests
{
    [Test]
    public void A_board_without_the_packed_encoding_is_never_told_to_pack()
    {
        foreach(FloppyFluxPacking packing in new[]
                {
                    FloppyFluxPacking.Auto, FloppyFluxPacking.On, FloppyFluxPacking.Off
                })
        {
            Dump.OverflowMessage(packing, false)
                .Should()
                .Be(Aaru.Localization.Core.Track_0_of_head_1_overflowed_2_tries_no_packing_WithMarkup);
        }
    }

    [Test]
    public void A_board_with_the_packed_encoding_turned_off_is_told_to_turn_it_on()
    {
        Dump.OverflowMessage(FloppyFluxPacking.Off, true)
            .Should()
            .Be(Aaru.Localization.Core.Track_0_of_head_1_overflowed_2_tries_packing_off_WithMarkup);
    }

    [Test]
    public void A_board_already_packing_is_told_to_try_another_port()
    {
        Dump.OverflowMessage(FloppyFluxPacking.Auto, true)
            .Should()
            .Be(Aaru.Localization.Core.Track_0_of_head_1_overflowed_2_tries_WithMarkup);
    }
}