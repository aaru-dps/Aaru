using System.Diagnostics.CodeAnalysis;
using System.IO;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Interfaces;
using Aaru.Tests.Images;
using BlindWrite5 = Aaru.Images.BlindWrite5;

namespace Aaru.Tests.Issues;

[SuppressMessage("ReSharper", "UnusedType.Global")]
public class _448 : OpticalMediaImageTest
{
    public override string      DataFolder => Path.Combine(Consts.TestFilesRoot, "Issues", "Fixed", "issue448");
    public override IMediaImage Plugin     => new BlindWrite5();

    public override OpticalImageTestExpected[] Tests =>
    [
        new()
        {
            TestFile      = "B6T_ISO-BlindWrite7.B6T",
            MediaType     = MediaType.CDROM,
            Sectors       = 1053,
            SectorSize    = 2048,
            Md5           = "51303b30b4e4896c01d47af9b5c0d5b5",
            LongMd5       = "7808b7b46c83b195ad83c11927b54adc",
            Tracks =
            [
                new TrackInfoTestExpected
                {
                    Session = 1,
                    Start   = 0,
                    End     = 1052,
                    Pregap  = 150,
                    Flags   = 4
                }
            ]
        }
    ];
}