// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : SVOD.cs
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

using System.IO;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Interfaces;
using Aaru.Images;

using System.IO;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Interfaces;
using Aaru.Images;
using NUnit.Framework;

namespace Aaru.Tests.Images;

[TestFixture]
public class SVOD : OpticalMediaImageTest
{
    public override string DataFolder => Path.Combine(Consts.TestFilesRoot,
                                                      "Media image formats",
                                                      "SVOD",
                                                      "Games On Demand",
                                                      "Netflix",
                                                      "Content",
                                                      "0000000000000000",
                                                      "394707D1",
                                                      "00007000");

    public override IMediaImage Plugin => new Svod();

    public override OpticalImageTestExpected[] Tests =>
    [
        new()
        {
            TestFile  = "465AA605E13444272459FDD81D27EB7339",
            MediaType = MediaType.XGD2,
            Sectors   = 25780,
            Md5       = "d93279225b0a4b6ac1592b35c86e9c8b",
            LongMd5   = "d93279225b0a4b6ac1592b35c86e9c8b",
            Tracks =
            [
                new TrackInfoTestExpected
                {
                    Session = 1,
                    Start   = 0,
                    End     = 25779,
                    Pregap  = 0,
                    Flags   = null,
                    Number  = 1,
                    FileSystems =
                    [
                        new FileSystemTest
                        {
                            Clusters    = 25780,
                            ClusterSize = 2048,
                            Type        = "gdfx"
                        }
                    ]
                }
            ]
        }
    ];
}