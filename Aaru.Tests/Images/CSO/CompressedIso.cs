using Aaru.CommonTypes;
using Aaru.CommonTypes.Interfaces;
using Aaru.Images;
using NUnit.Framework;
using System.IO;

namespace Aaru.Tests.Images.CSO;

[TestFixture]
class CompressedIso : OpticalMediaImageTest
{
    public override string DataFolder =>
        Path.Combine(Consts.TestFilesRoot, "Media image formats", "CSO");

    public override IMediaImage Plugin => new Cso();

    public override OpticalImageTestExpected[] Tests =>
    [
        new ()
        {
            TestFile = "umdgame.cso",
            MediaType = MediaType.UMD,
            Sectors = 31,
            SectorSize = 2048,
            Md5 = "8f83e509aac1437242206db049b6f903",
            LongMd5="8f83e509aac1437242206db049b6f903",
            Tracks =
            [
                new TrackInfoTestExpected
                {
                    Session = 1,
                    Start  = 0,
                    End = 30,
                    Pregap = 0,
                }
            ]
        },
        new ()
        {
            TestFile = "umdgame.zso",
            MediaType = MediaType.UMD,
            Sectors = 31,
            SectorSize = 2048,
            Md5 = "8f83e509aac1437242206db049b6f903",
            LongMd5="8f83e509aac1437242206db049b6f903",
            Tracks =
            [
                new TrackInfoTestExpected
                {
                    Session = 1,
                    Start  = 0,
                    End = 30,
                    Pregap = 0,
                }
            ]
        },
        new ()
        {
            TestFile = "ps2cd.cso",
            MediaType = MediaType.PS2CD,
            Sectors = 320,
            SectorSize = 2048,
            Md5 = "c99b9ae774b302d6708b2dea7a1b5a01",
            LongMd5="c99b9ae774b302d6708b2dea7a1b5a01",
            Tracks =
            [
                new TrackInfoTestExpected
                {
                    Session = 1,
                    Start  = 0,
                    End = 319,
                    Pregap = 0,
                }
            ]
        },
        new ()
        {
            TestFile = "ps2cd.zso",
            MediaType = MediaType.PS2CD,
            Sectors = 320,
            SectorSize = 2048,
            Md5 = "c99b9ae774b302d6708b2dea7a1b5a01",
            LongMd5="c99b9ae774b302d6708b2dea7a1b5a01",
            Tracks =
            [
                new TrackInfoTestExpected
                {
                    Session = 1,
                    Start  = 0,
                    End = 319,
                    Pregap = 0,
                }
            ]
        },
        new ()
        {
            TestFile = "ps2dvd.zso",
            MediaType = MediaType.PS2DVD,
            Sectors = 515,
            SectorSize = 2048,
            Md5 = "5744db6375d92d82e66343e7e88a5e32",
            LongMd5="5744db6375d92d82e66343e7e88a5e32",
            Tracks =
            [
                new TrackInfoTestExpected
                {
                    Session = 1,
                    Start  = 0,
                    End = 514,
                    Pregap = 0,
                }
            ]
        },
        new ()
        {
            TestFile = "ps2dvd.cso",
            MediaType = MediaType.PS2DVD,
            Sectors = 515,
            SectorSize = 2048,
            Md5 = "5744db6375d92d82e66343e7e88a5e32",
            LongMd5="5744db6375d92d82e66343e7e88a5e32",
            Tracks =
            [
                new TrackInfoTestExpected
                {
                    Session = 1,
                    Start  = 0,
                    End = 514,
                    Pregap = 0,
                }
            ]
        },
        new ()
        {
            TestFile = "ps2dvdbigblock.zso",
            MediaType = MediaType.PS2DVD,
            Sectors = 515,
            SectorSize = 2048,
            Md5 = "5744db6375d92d82e66343e7e88a5e32",
            LongMd5="5744db6375d92d82e66343e7e88a5e32",
            Tracks =
            [
                new TrackInfoTestExpected
                {
                    Session = 1,
                    Start  = 0,
                    End = 514,
                    Pregap = 0,
                }
            ]
        },
        new ()
        {
            TestFile = "ps2dvdbigblock.cso",
            MediaType = MediaType.PS2DVD,
            Sectors = 515,
            SectorSize = 2048,
            Md5 = "5744db6375d92d82e66343e7e88a5e32",
            LongMd5="5744db6375d92d82e66343e7e88a5e32",
            Tracks =
            [
                new TrackInfoTestExpected
                {
                    Session = 1,
                    Start  = 0,
                    End = 514,
                    Pregap = 0,
                }
            ]
        },
    ];
}
