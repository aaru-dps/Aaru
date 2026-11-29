using System;
using System.Collections.Generic;
using System.IO;
using Aaru.Checksums;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Core;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Issues;

/// <summary>This class will test an issue that happens when reading an image completely, from start to end, crashes.</summary>
public abstract class OpticalImageReadIssueTest
{
    const           uint   SECTORS_TO_READ = 256;
    public abstract string DataFolder { get; }
    public abstract string TestFile   { get; }

    [OneTimeSetUp]
    public void InitTest() => PluginBase.Init();

    [Test]
    public void Test()
    {
        Environment.CurrentDirectory = DataFolder;

        bool exists = File.Exists(TestFile);
        exists.Should().BeTrue(Localization.Test_file_not_found);

        IFilter inputFilter = PluginRegister.Singleton.GetFilter(TestFile);

        inputFilter.Should().NotBeNull(Localization.Filter_for_test_file_is_not_detected);

        var image = ImageFormat.Detect(inputFilter) as IMediaImage;

        image.Should().NotBeNull(Localization.Image_format_for_test_file_is_not_detected);

        image.Open(inputFilter).Should().Be(ErrorNumber.NoError, Localization.Cannot_open_image_for_test_file);

        var opticalInput = image as IOpticalMediaImage;

        opticalInput.Should().NotBeNull(Localization.Image_format_for_test_file_is_not_for_an_optical_disc);

        var ctx = new Crc32Context();

        List<Track> inputTracks = opticalInput.Tracks;

        foreach(Track currentTrack in inputTracks)
        {
            ulong sectors     = currentTrack.EndSector - currentTrack.StartSector + 1;
            ulong doneSectors = 0;

            while(doneSectors < sectors)
            {
                byte[] sector;

                ErrorNumber errno;

                if(sectors - doneSectors >= SECTORS_TO_READ)
                {
                    errno = opticalInput.ReadSectors(doneSectors,
                                                     SECTORS_TO_READ,
                                                     currentTrack.Sequence,
                                                     out sector,
                                                     out _);

                    doneSectors += SECTORS_TO_READ;
                }
                else
                {
                    errno = opticalInput.ReadSectors(doneSectors,
                                                     (uint)(sectors - doneSectors),
                                                     currentTrack.Sequence,
                                                     out sector,
                                                     out _);

                    doneSectors += sectors - doneSectors;
                }

                errno.Should().Be(ErrorNumber.NoError);

                ctx.Update(sector);
            }
        }
    }
}