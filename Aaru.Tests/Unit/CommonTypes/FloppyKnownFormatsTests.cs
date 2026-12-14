// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FluxBasicsTests.cs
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
/// <summary>Flux codec, revolutions, analysis and the baseline PLL, on synthetic flux</summary>

using System;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.CommonTypes;

[TestFixture]
[Category("Unit")]
public class FloppyKnownFormatsTests
{
    /// <summary>Data of a sector: its cylinder, head and ID in every 512-byte piece, and the piece number</summary>
    static byte[] Data(ushort cylinder, byte head, ushort id, byte sizeCode)
    {
        var data = new byte[128 << sizeCode];

        for(int piece = 0; piece < data.Length / 512; piece++)
        {
            data[piece * 512]     = (byte)cylinder;
            data[piece * 512 + 1] = head;
            data[piece * 512 + 2] = (byte)id;
            data[piece * 512 + 3] = (byte)piece;
        }

        return data;
    }

    static void Add(FloppyLayout layout, ushort cylinder, byte head, ushort id, byte sizeCode, byte[] data = null)
    {
        layout.AddSector(head, cylinder, 0, new FloppySectorInfo
        {
            IdCylinder = cylinder,
            IdHead     = head,
            IdSector   = id,
            IdSizeCode = sizeCode,
            Status     = SectorStatus.Dumped
        }, data ?? Data(cylinder, head, id, sizeCode));
    }

    static byte[] Read(FloppyLayout layout, ulong address)
    {
        layout.ReadSector(address, false, out byte[] buffer, out _).Should().Be(ErrorNumber.NoError);

        return buffer;
    }

    static void Is(byte[] sector, ushort cylinder, byte head, ushort id, byte piece)
    {
        sector[..4].Should().Equal((byte)cylinder, head, (byte)id, piece);
    }

    [Test]
    public void Xdf_35_maps_its_logical_disk()
    {
        var layout = new FloppyLayout();

        byte[] boot = Data(0, 0, 0x81, 2);
        BitConverter.GetBytes((ushort)512).CopyTo(boot, 11);
        BitConverter.GetBytes((ushort)3680).CopyTo(boot, 19);
        BitConverter.GetBytes((ushort)23).CopyTo(boot, 24);
        BitConverter.GetBytes((ushort)2).CopyTo(boot, 26);

        for(ushort id = 0x81; id <= 0x8B; id++) Add(layout, 0, 0, id, 2, id == 0x81 ? boot : null);

        // The micro-disk's sectors, outside the logical disk
        for(ushort id = 1; id <= 8; id++) Add(layout, 0, 0, id, 2);

        for(ushort id = 0x81; id <= 0x93; id++) Add(layout, 0, 1, id, 2);

        for(ushort cylinder = 1; cylinder < 80; cylinder++)
        {
            foreach(byte code in new byte[] { 3, 2, 4, 6 }) Add(layout, cylinder, 0, (ushort)(0x80 | code), code);
            foreach(byte code in new byte[] { 4, 2, 3, 6 }) Add(layout, cylinder, 1, (ushort)(0x80 | code), code);
        }

        layout.Complete();

        layout.FloppyMappings.Should().HaveCount(2).And.OnlyContain(static m => m.Flags == FloppyMappingFlags.Pieces);
        layout.UserSectors.Should().Be(3680);
        layout.SectorSize.Should().Be(512);

        Read(layout, 0)[3..11].Should().Equal(boot[3..11]);
        Is(Read(layout, 11), 0, 1, 0x81, 0);

        // The second FAT reads the first
        Read(layout, 12).Should().Equal(Read(layout, 1));
        Read(layout, 22).Should().Equal(Read(layout, 11));
        Is(Read(layout, 23), 0, 1, 0x82, 0);

        // Cylinder 1: head 0's logical track ends in head 1's 8 KiB sector and head 0's 512-byte one
        Is(Read(layout, 46), 1, 0, 0x83, 0);
        Is(Read(layout, 47), 1, 0, 0x83, 1);
        Is(Read(layout, 48), 1, 0, 0x84, 0);
        Is(Read(layout, 52), 1, 1, 0x86, 0);
        Is(Read(layout, 67), 1, 1, 0x86, 15);
        Is(Read(layout, 68), 1, 0, 0x82, 0);
        Is(Read(layout, 69), 1, 1, 0x82, 0);
        Is(Read(layout, 70), 1, 0, 0x86, 0);
        Is(Read(layout, 91), 1, 1, 0x83, 1);
    }
}