// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Toast.cs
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
using NUnit.Framework;

namespace Aaru.Tests.Images;

[TestFixture]
public class Toast : OpticalMediaImageTest
{
    public override string      DataFolder => Path.Combine(Consts.TestFilesRoot, "Media image formats", "Roxio Toast");
    public override IMediaImage Plugin     => new ZZZRawImage();

    public override OpticalImageTestExpected[] Tests =>
    [
        new()
        {
            TestFile  = "toast_3.5.7_iso9660_xa_apple.toast.lz",
            MediaType = MediaType.CD,
            Sectors   = 946,
            Md5       = "03dbf81f34f32df8eef5bfaf14187cbd",
            LongMd5   = "94ba005742293121eccb6e80e81fddce",
            Tracks =
            [
                new TrackInfoTestExpected
                {
                    Session = 1,
                    Start   = 0,
                    End     = 945,
                    Pregap  = 150,
                    Flags   = 4,
                    Number  = 1,
                    FileSystems =
                    [
                        new FileSystemTest
                        {
                            Clusters    = 946,
                            ClusterSize = 2048,
                            Type        = "iso9660",
                            VolumeName  = "DISK_UTILS"
                        }
                    ]
                }
            ]
        },
        new()
        {
            TestFile  = "toast_3.5.7_iso9660_xa_dos_apple.toast.lz",
            MediaType = MediaType.CD,
            Sectors   = 946,
            Md5       = "ca1ba3848ca8ff9099bc8b1fb297a6a7",
            LongMd5   = "07c6d4313626c1338f92e5494f1c971f",
            Tracks =
            [
                new TrackInfoTestExpected
                {
                    Session = 1,
                    Start   = 0,
                    End     = 945,
                    Pregap  = 150,
                    Flags   = 4,
                    Number  = 1,
                    FileSystems =
                    [
                        new FileSystemTest
                        {
                            Clusters    = 946,
                            ClusterSize = 2048,
                            Type        = "iso9660",
                            VolumeName  = "DISK_UTILS"
                        }
                    ]
                }
            ]
        },
        new()
        {
            TestFile  = "toast_3.5.7_iso9660_xa_dos.toast.lz",
            MediaType = MediaType.CD,
            Sectors   = 300,
            Md5       = "ae8a8adad7d043ffb3cbe07186ebc46a",
            LongMd5   = "f202ba3e0ef1eaab5526bd0d38666401",
            Tracks =
            [
                new TrackInfoTestExpected
                {
                    Session = 1,
                    Start   = 0,
                    End     = 299,
                    Pregap  = 150,
                    Flags   = 4,
                    Number  = 1,
                    FileSystems =
                    [
                        new FileSystemTest
                        {
                            Clusters    = 244,
                            ClusterSize = 2048,
                            Type        = "iso9660",
                            VolumeName  = "DISK_UTILS"
                        }
                    ]
                }
            ]
        },
        new()
        {
            TestFile  = "toast_3.5.7_iso9660_xa_ebook_eng.toast.lz",
            MediaType = MediaType.CD,
            Sectors   = 300,
            Md5       = "5c48ff4320d76104ca8ec0c79be924f0",
            LongMd5   = "c1bf17b286a55cc7fe9e01aac1aede4e",
            Tracks =
            [
                new TrackInfoTestExpected
                {
                    Session = 1,
                    Start   = 0,
                    End     = 299,
                    Pregap  = 150,
                    Flags   = 4,
                    Number  = 1,
                    FileSystems =
                    [
                        new FileSystemTest
                        {
                            Clusters    = 244,
                            ClusterSize = 2048,
                            Type        = "iso9660",
                            VolumeName  = "DISK_UTILS"
                        }
                    ]
                }
            ]
        },
        new()
        {
            TestFile  = "toast_3.5.7_iso9660_xa_ebook_fra.toast.lz",
            MediaType = MediaType.CD,
            Sectors   = 300,
            Md5       = "0a03b9ed8d5dd2a29611b6c73cfff3c0",
            LongMd5   = "069699945f9710fc78dc155c2dbed82a",
            Tracks =
            [
                new TrackInfoTestExpected
                {
                    Session = 1,
                    Start   = 0,
                    End     = 299,
                    Pregap  = 150,
                    Flags   = 4,
                    Number  = 1,
                    FileSystems =
                    [
                        new FileSystemTest
                        {
                            Clusters    = 244,
                            ClusterSize = 2048,
                            Type        = "iso9660",
                            VolumeName  = "DISK_UTILS"
                        }
                    ]
                }
            ]
        },
        new()
        {
            TestFile  = "toast_3.5.7_iso9660_xa_joliet_apple.toast.lz",
            MediaType = MediaType.CD,
            Sectors   = 951,
            Md5       = "d85435a451712505fd1bd5e9b29a1ab1",
            LongMd5   = "4011f3a60d7881e1a2673771825d0efe",
            Tracks =
            [
                new TrackInfoTestExpected
                {
                    Session = 1,
                    Start   = 0,
                    End     = 950,
                    Pregap  = 150,
                    Flags   = 4,
                    Number  = 1,
                    FileSystems =
                    [
                        new FileSystemTest
                        {
                            Clusters    = 951,
                            ClusterSize = 2048,
                            Type        = "iso9660",
                            VolumeName  = "Disk utils"
                        }
                    ]
                }
            ]
        },
        new()
        {
            TestFile  = "toast_3.5.7_iso9660_xa_joliet.toast.lz",
            MediaType = MediaType.CD,
            Sectors   = 300,
            Md5       = "131967c92b93b76cb3620959a895db3f",
            LongMd5   = "20ae4f7a093fb196c5012c3fb8b751ab",
            Tracks =
            [
                new TrackInfoTestExpected
                {
                    Session = 1,
                    Start   = 0,
                    End     = 299,
                    Pregap  = 150,
                    Flags   = 4,
                    Number  = 1,
                    FileSystems =
                    [
                        new FileSystemTest
                        {
                            Clusters    = 249,
                            ClusterSize = 2048,
                            Type        = "iso9660",
                            VolumeName  = "Disk utils"
                        }
                    ]
                }
            ]
        },
        new()
        {
            TestFile  = "toast_3.5.7_iso9660_xa_mac_apple.toast.lz",
            MediaType = MediaType.CD,
            Sectors   = 946,
            Md5       = "25eb64103e52ea18927a9d9e928c9f91",
            LongMd5   = "496b8117b47e4907c7b431c90685535c",
            Tracks =
            [
                new TrackInfoTestExpected
                {
                    Session = 1,
                    Start   = 0,
                    End     = 945,
                    Pregap  = 150,
                    Flags   = 4,
                    Number  = 1,
                    FileSystems =
                    [
                        new FileSystemTest
                        {
                            Clusters    = 946,
                            ClusterSize = 2048,
                            Type        = "iso9660",
                            VolumeName  = "Disk utils"
                        }
                    ]
                }
            ]
        },
        new()
        {
            TestFile  = "toast_3.5.7_iso9660_xa_mac.toast.lz",
            MediaType = MediaType.CD,
            Sectors   = 300,
            Md5       = "269240bb10d8d62fba41cf4bbd6258a0",
            LongMd5   = "2b3634c2de88c8fa82afaf8922c82a01",
            Tracks =
            [
                new TrackInfoTestExpected
                {
                    Session = 1,
                    Start   = 0,
                    End     = 299,
                    Pregap  = 150,
                    Flags   = 4,
                    Number  = 1,
                    FileSystems =
                    [
                        new FileSystemTest
                        {
                            Clusters    = 244,
                            ClusterSize = 2048,
                            Type        = "iso9660",
                            VolumeName  = "Disk utils"
                        }
                    ]
                }
            ]
        },
        new()
        {
            TestFile  = "toast_3.5.7_iso9660_xa_ver_apple.toast.lz",
            MediaType = MediaType.CD,
            Sectors   = 946,
            Md5       = "a3d4ccc8b01d60adc632979d095add46",
            LongMd5   = "5eb78256d62d4a800ac4a6019c6136b3",
            Tracks =
            [
                new TrackInfoTestExpected
                {
                    Session = 1,
                    Start   = 0,
                    End     = 945,
                    Pregap  = 150,
                    Flags   = 4,
                    Number  = 1,
                    FileSystems =
                    [
                        new FileSystemTest
                        {
                            Clusters    = 946,
                            ClusterSize = 2048,
                            Type        = "iso9660",
                            VolumeName  = "DISK_UTILS"
                        }
                    ]
                }
            ]
        },
        new()
        {
            TestFile  = "toast_3.5.7_iso9660_xa_ver_dos_apple.toast.lz",
            MediaType = MediaType.CD,
            Sectors   = 946,
            Md5       = "940ebaacfd7d66a667e53ed309f7d993",
            LongMd5   = "d4ede8c582b251f9a59fe71213fb3542",
            Tracks =
            [
                new TrackInfoTestExpected
                {
                    Session = 1,
                    Start   = 0,
                    End     = 945,
                    Pregap  = 150,
                    Flags   = 4,
                    Number  = 1,
                    FileSystems =
                    [
                        new FileSystemTest
                        {
                            Clusters    = 946,
                            ClusterSize = 2048,
                            Type        = "iso9660",
                            VolumeName  = "DISK_UTILS"
                        }
                    ]
                }
            ]
        },
        new()
        {
            TestFile  = "toast_3.5.7_iso9660_xa_ver_dos.toast.lz",
            MediaType = MediaType.CD,
            Sectors   = 300,
            Md5       = "5f2b290c35b9d965be14210555fe6c3d",
            LongMd5   = "cf243cc1ae02fad1c2f4c96efb06bd0b",
            Tracks =
            [
                new TrackInfoTestExpected
                {
                    Session = 1,
                    Start   = 0,
                    End     = 299,
                    Pregap  = 150,
                    Flags   = 4,
                    Number  = 1,
                    FileSystems =
                    [
                        new FileSystemTest
                        {
                            Clusters    = 244,
                            ClusterSize = 2048,
                            Type        = "iso9660",
                            VolumeName  = "DISK_UTILS"
                        }
                    ]
                }
            ]
        },
        new()
        {
            TestFile  = "toast_3.5.7_iso9660_xa_ver_joliet_apple.toast.lz",
            MediaType = MediaType.CD,
            Sectors   = 951,
            Md5       = "8f6425e2c5bcff6b0424b3e6385a5109",
            LongMd5   = "7f081f41056ece714eea7691451214c4",
            Tracks =
            [
                new TrackInfoTestExpected
                {
                    Session = 1,
                    Start   = 0,
                    End     = 950,
                    Pregap  = 150,
                    Flags   = 4,
                    Number  = 1,
                    FileSystems =
                    [
                        new FileSystemTest
                        {
                            Clusters    = 951,
                            ClusterSize = 2048,
                            Type        = "iso9660",
                            VolumeName  = "Disk utils"
                        }
                    ]
                }
            ]
        },
        new()
        {
            TestFile  = "toast_3.5.7_iso9660_xa_ver_joliet.toast.lz",
            MediaType = MediaType.CD,
            Sectors   = 300,
            Md5       = "f31cddc3a5c20a751db874ff51b6cfc9",
            LongMd5   = "fce0e0c665d19ca1b53b95802d3bacd4",
            Tracks =
            [
                new TrackInfoTestExpected
                {
                    Session = 1,
                    Start   = 0,
                    End     = 299,
                    Pregap  = 150,
                    Flags   = 4,
                    Number  = 1,
                    FileSystems =
                    [
                        new FileSystemTest
                        {
                            Clusters    = 249,
                            ClusterSize = 2048,
                            Type        = "iso9660",
                            VolumeName  = "Disk utils"
                        }
                    ]
                }
            ]
        },
        new()
        {
            TestFile  = "toast_3.5.7_iso9660_xa_ver.toast.lz",
            MediaType = MediaType.CD,
            Sectors   = 300,
            Md5       = "5f64413db6ee269d2174eeabf17c2503",
            LongMd5   = "3a6848c29e0f1c134931abb46305b79c",
            Tracks =
            [
                new TrackInfoTestExpected
                {
                    Session = 1,
                    Start   = 0,
                    End     = 299,
                    Pregap  = 150,
                    Flags   = 4,
                    Number  = 1,
                    FileSystems =
                    [
                        new FileSystemTest
                        {
                            Clusters    = 244,
                            ClusterSize = 2048,
                            Type        = "iso9660",
                            VolumeName  = "DISK_UTILS"
                        }
                    ]
                }
            ]
        }
    ];
}