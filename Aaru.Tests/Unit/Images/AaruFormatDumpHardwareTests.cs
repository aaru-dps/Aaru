// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : AaruFormatDumpHardwareTests.cs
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


using System.Collections.Generic;
using System.IO;
using Aaru.CommonTypes;
using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Images;

/// <summary>
///     AaruFormat keeps, with each dump hardware entry, the type of floppy drive it is and the physical tracks it read
///     (the DMPT block)
/// </summary>
[TestFixture]
public class AaruFormatDumpHardwareTests
{
    [Test]
    public void Drive_type_and_tracks_are_kept()
    {
        Aaru.Core.PluginBase.Init();

        string path = Path.Combine(Path.GetTempPath(), "aaru-dumphw-" + Path.GetRandomFileName() + ".aaruf");

        try
        {
            AaruFormat output = new();

            output.Create(path, MediaType.DOS_35_HD, new Dictionary<string, string>(), 2880, 0, 0, 512)
                  .Should()
                  .BeTrue(output.ErrorMessage);

            for(ulong s = 0; s < 2880; s++) output.WriteSector(new byte[512], s, false, SectorStatus.Dumped);

            List<DumpHardware> hardware =
            [
                new()
                {
                    Manufacturer = "TEAC",
                    Model        = "FD-235HF",
                    Serial       = "12345",
                    DriveType    = FloppyDriveType.ThreeAndHalfInch,
                    Extents =
                    [
                        new Extent
                        {
                            Start = 0,
                            End   = 2879
                        }
                    ],
                    Tracks = TrackExtent.FromTracks([(0, 0, 0), (1, 0, 0), (0, 1, 0), (1, 1, 0)]),
                    Software = new Software
                    {
                        Name = "Aaru"
                    }
                },
                new()
                {
                    Manufacturer = "Other",
                    Model        = "Drive",
                    Extents =
                    [
                        new Extent
                        {
                            Start = 0,
                            End   = 2879
                        }
                    ],
                    Software = new Software
                    {
                        Name = "Aaru"
                    }
                }
            ];

            output.SetDumpHardware(hardware).Should().BeTrue(output.ErrorMessage);
            output.Close().Should().BeTrue(output.ErrorMessage);

            AaruFormat input  = new();
            IFilter    filter = PluginRegister.Singleton.GetFilter(path);
            input.Open(filter).Should().Be(ErrorNumber.NoError);

            List<DumpHardware> read = input.DumpHardware;
            read.Should().HaveCount(2);

            read[0].DriveType.Should().Be(FloppyDriveType.ThreeAndHalfInch);
            read[0].Tracks.Should().BeEquivalentTo(hardware[0].Tracks);

            // An entry with no drive type and no tracks reads back with neither
            read[1].DriveType.Should().BeNull();
            read[1].Tracks.Should().BeNullOrEmpty();
        }
        finally
        {
            System.IO.File.Delete(path);
        }
    }
}