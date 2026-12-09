using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Aaru.Checksums;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Core;
using Aaru.Tests.Filesystems;
using FluentAssertions;
using FluentAssertions.Execution;
using NUnit.Framework;

namespace Aaru.Tests.Images;

public abstract class BlockMediaImageTest : BaseMediaImageTest
{
    const string BUILD_ENV = "AARU_TESTS_BUILD";

    // How many sectors to read at once
    const uint SECTORS_TO_READ = 256;

    static readonly JsonSerializerOptions _contentsSerializerOptions = new()
    {
        Converters =
        {
            new JsonStringEnumConverter()
        },
        MaxDepth                    = 1536, // More than this an we get a StackOverflowException
        WriteIndented               = true,
        DefaultIgnoreCondition      = JsonIgnoreCondition.WhenWritingNull,
        PropertyNameCaseInsensitive = true,
        IncludeFields               = true
    };
    public abstract BlockImageTestExpected[] Tests { get; }

    [OneTimeSetUp]
    public void InitTest() => PluginBase.Init();

    [Test]
    public void Info()
    {
        Environment.CurrentDirectory = DataFolder;

        using(new AssertionScope())
        {
            foreach(BlockImageTestExpected test in Tests)
            {
                string testFile = test.TestFile;

                bool exists = File.Exists(testFile);
                exists.Should().BeTrue(Localization._0_not_found, testFile);

                // ReSharper disable once ConditionIsAlwaysTrueOrFalse
                // It arrives here...
                if(!exists) continue;

                IFilter filter = PluginRegister.Singleton.GetFilter(testFile);
                filter.Open(testFile);

                var image = Activator.CreateInstance(Plugin.GetType()) as IMediaImage;

                image.Should().NotBeNull(Localization.Could_not_instantiate_filesystem_for_0, testFile);

                ErrorNumber opened = image.Open(filter);
                opened.Should().Be(ErrorNumber.NoError, string.Format(Localization.Open_0, testFile));

                if(opened != ErrorNumber.NoError) continue;

                using(new AssertionScope())
                {
                    image.Info.Sectors.Should().Be(test.Sectors, string.Format(Localization.Sectors_0, testFile));

                    image.Info.SectorSize.Should()
                         .Be(test.SectorSize, string.Format(Localization.Sector_size_0, testFile));

                    image.Info.MediaType.Should()
                         .Be(test.MediaType, string.Format(Localization.Media_type_0, testFile));
                }
            }
        }
    }

    [Test]
    public void Hashes()
    {
        Environment.CurrentDirectory = DataFolder;
        ErrorNumber errno;

        using(new AssertionScope())
        {
            foreach(BlockImageTestExpected test in Tests)
            {
                string testFile = test.TestFile;

                bool exists = File.Exists(testFile);
                exists.Should().BeTrue(Localization._0_not_found, testFile);

                // ReSharper disable once ConditionIsAlwaysTrueOrFalse
                // It arrives here...
                if(!exists) continue;

                IFilter filter = PluginRegister.Singleton.GetFilter(testFile);
                filter.Open(testFile);

                var image = Activator.CreateInstance(Plugin.GetType()) as IMediaImage;

                image.Should().NotBeNull(Localization.Could_not_instantiate_filesystem_for_0, testFile);

                ErrorNumber opened = image.Open(filter);
                opened.Should().Be(ErrorNumber.NoError, string.Format(Localization.Open_0, testFile));

                if(opened != ErrorNumber.NoError) continue;

                ulong doneSectors = 0;
                var   ctx         = new Md5Context();

                while(doneSectors < image.Info.Sectors)
                {
                    byte[] sector;

                    if(image.Info.Sectors - doneSectors >= SECTORS_TO_READ)
                    {
                        errno       =  image.ReadSectors(doneSectors, false, SECTORS_TO_READ, out sector, out _);
                        doneSectors += SECTORS_TO_READ;
                    }
                    else
                    {
                        errno = image.ReadSectors(doneSectors,
                                                  false,
                                                  (uint)(image.Info.Sectors - doneSectors),
                                                  out sector,
                                                  out _);

                        doneSectors += image.Info.Sectors - doneSectors;
                    }

                    errno.Should().Be(ErrorNumber.NoError);
                    ctx.Update(sector);
                }

                ctx.End().Should().Be(test.Md5, string.Format(Localization.Hash_0, testFile));
            }
        }
    }

    /// <summary>
    ///     Regenerates the expectations of each test image from what the plugin currently reads: prints the media type,
    ///     sectors, sector size, MD5 and partitions to paste in the fixture's <see cref="Tests" />, and, for the entries
    ///     that declare their partitions, writes {image}.contents.partitionN.json beside the image for every partition
    ///     with identified filesystems.
    ///     Not a test: run it manually per fixture with AARU_TESTS_BUILD=1, e.g.
    ///     AARU_TESTS_BUILD=1 dotnet test --filter FullyQualifiedName~Images.CisCopy.Compressed.Build --logger
    ///     "console;verbosity=detailed"
    /// </summary>
    [Test]
    public void Build()
    {
        if(Environment.GetEnvironmentVariable(BUILD_ENV) != "1")
            Assert.Ignore($"Not a test. Set {BUILD_ENV}=1 to regenerate expectation files.");

        PluginRegister plugins  = PluginRegister.Singleton;
        List<string>   failures = [];

        foreach(BlockImageTestExpected test in Tests)
        {
            string testFile = Path.Combine(DataFolder, test.TestFile);

            if(!File.Exists(testFile))
            {
                failures.Add($"{testFile}: not found");

                continue;
            }

            IFilter filter = plugins.GetFilter(testFile);

            if(filter is null || filter.Open(testFile) != ErrorNumber.NoError)
            {
                failures.Add($"{testFile}: cannot open filter");

                continue;
            }

            if(Activator.CreateInstance(Plugin.GetType()) is not IMediaImage image)
            {
                failures.Add($"{testFile}: cannot instantiate image plugin");

                continue;
            }

            ErrorNumber errno = image.Open(filter);

            if(errno != ErrorNumber.NoError)
            {
                failures.Add($"{testFile}: cannot open image ({errno})");

                continue;
            }

            ulong doneSectors = 0;
            var   ctx         = new Md5Context();
            bool  readError   = false;

            while(doneSectors < image.Info.Sectors)
            {
                uint toRead = (uint)Math.Min(SECTORS_TO_READ, image.Info.Sectors - doneSectors);

                errno = image.ReadSectors(doneSectors, false, toRead, out byte[] sector, out _);

                if(errno != ErrorNumber.NoError)
                {
                    failures.Add($"{testFile}: cannot read sectors {doneSectors}-{doneSectors + toRead - 1} ({errno})");
                    readError = true;

                    break;
                }

                ctx.Update(sector);
                doneSectors += toRead;
            }

            if(readError) continue;

            List<Partition> partitions = Core.Partitions.GetAll(image);

            if(partitions.Count == 0)
            {
                partitions.Add(new Partition
                {
                    Description = "Whole device",
                    Length      = image.Info.Sectors,
                    Offset      = 0,
                    Size        = image.Info.SectorSize * image.Info.Sectors,
                    Sequence    = 1,
                    Start       = 0
                });
            }

            string partitionList = string.Join(", ",
                                               partitions.Select(static p =>
                                                                     $"{{ Start = {p.Start}, Length = {p.Length} }}"));

            TestContext.Out.WriteLine($"TestFile = \"{test.TestFile}\", MediaType = MediaType.{image.Info.MediaType
            }, Sectors = {image.Info.Sectors}, SectorSize = {image.Info.SectorSize}, Md5 = \"{ctx.End()
            }\", Partitions = [{partitionList}]");

            // Like Contents, only entries that declare their partitions have contents expectations
            if(test.Partitions is null) continue;

            for(int i = 0; i < partitions.Count; i++)
            {
                Core.Filesystems.Identify(image, out List<string> idPlugins, partitions[i]);

                if(idPlugins.Count == 0) continue;

                var volumes = new VolumeData[idPlugins.Count];

                for(int j = 0; j < idPlugins.Count; j++)
                {
                    if(!plugins.ReadOnlyFilesystems.TryGetValue(idPlugins[j], out IReadOnlyFilesystem fs)) continue;

                    ErrorNumber error = fs.Mount(image, partitions[i], null, null, null);

                    if(error != ErrorNumber.NoError)
                    {
                        failures.Add($"{testFile}: cannot mount {idPlugins[j]} in partition {i} ({error})");

                        continue;
                    }

                    volumes[j] = new VolumeData
                    {
                        Files = ReadOnlyFilesystemTest.BuildDirectory(fs, "/", 0)
                    };
                }

                using var sw = new FileStream($"{testFile}.contents.partition{i}.json", FileMode.Create);
                JsonSerializer.Serialize(sw, volumes, _contentsSerializerOptions);
            }
        }

        failures.Should().BeEmpty();
    }

    [Test]
    public void Contents()
    {
        Environment.CurrentDirectory = DataFolder;
        PluginRegister plugins = PluginRegister.Singleton;

        using(new AssertionScope())
        {
            foreach(BlockImageTestExpected test in Tests)
            {
                if(test.Partitions is null) continue;

                string testFile = test.TestFile;

                bool exists = File.Exists(testFile);
                exists.Should().BeTrue(Localization._0_not_found, testFile);

                // ReSharper disable once ConditionIsAlwaysTrueOrFalse
                // It arrives here...
                if(!exists) continue;

                IFilter filter = PluginRegister.Singleton.GetFilter(testFile);
                filter.Open(testFile);

                var image = Activator.CreateInstance(Plugin.GetType()) as IMediaImage;

                image.Should().NotBeNull(Localization.Could_not_instantiate_filesystem_for_0, testFile);

                ErrorNumber opened = image.Open(filter);
                opened.Should().Be(ErrorNumber.NoError, string.Format(Localization.Open_0, testFile));

                if(opened != ErrorNumber.NoError) continue;

                List<Partition> partitions = Core.Partitions.GetAll(image);

                if(partitions.Count == 0)
                {
                    partitions.Add(new Partition
                    {
                        Description = "Whole device",
                        Length      = image.Info.Sectors,
                        Offset      = 0,
                        Size        = image.Info.SectorSize * image.Info.Sectors,
                        Sequence    = 1,
                        Start       = 0
                    });
                }

                partitions.Should()
                          .HaveCount(test.Partitions.Length,
                                     string.Format(Localization.Expected_0_partitions_in_1_but_found_2,
                                                   test.Partitions.Length,
                                                   testFile,
                                                   partitions.Count));

                using(new AssertionScope())
                {
                    for(var i = 0; i < test.Partitions.Length; i++)
                    {
                        BlockPartitionVolumes expectedPartition = test.Partitions[i];
                        Partition             foundPartition    = partitions[i];

                        foundPartition.Start.Should()
                                      .Be(expectedPartition.Start,
                                          string.Format(Localization
                                                           .Expected_partition_0_to_start_at_sector_1_but_found_it_starts_at_2_in_3,
                                                        i,
                                                        expectedPartition.Start,
                                                        foundPartition.Start,
                                                        testFile));

                        foundPartition.Length.Should()
                                      .Be(expectedPartition.Length,
                                          string.Format(Localization
                                                           .Expected_partition_0_to_have_1_sectors_but_found_it_has_2_sectors_in_3,
                                                        i,
                                                        expectedPartition.Length,
                                                        foundPartition.Length,
                                                        testFile));

                        var expectedDataFilename = $"{testFile}.contents.partition{i}.json";

                        if(!File.Exists(expectedDataFilename)) continue;

                        var sr = new FileStream(expectedDataFilename, FileMode.Open);

                        VolumeData[] expectedData =
                            JsonSerializer.Deserialize<VolumeData[]>(sr, _contentsSerializerOptions);

                        sr.Close();

                        expectedData.Should().NotBeNull();

                        Core.Filesystems.Identify(image, out List<string> idPlugins, partitions[i]);

                        if(expectedData.Length != idPlugins.Count) continue;

                        if(idPlugins.Count == 0) continue;

                        idPlugins.Should()
                                 .HaveCount(expectedData.Length,
                                            $"Expected {expectedData.Length} filesystems identified in partition {i
                                            } but found {idPlugins.Count} in {testFile}");

                        for(var j = 0; j < idPlugins.Count; j++)
                        {
                            string pluginName = idPlugins[j];

                            if(!plugins.ReadOnlyFilesystems.TryGetValue(pluginName, out IReadOnlyFilesystem fs))
                                continue;

                            fs.Should().NotBeNull($"Could not instantiate filesystem {pluginName} in {testFile}");

                            ErrorNumber error = fs.Mount(image, partitions[i], null, null, null);

                            error.Should()
                                 .Be(ErrorNumber.NoError,
                                     $"Could not mount {pluginName} in partition {i} in {testFile}.");

                            if(error != ErrorNumber.NoError) continue;

                            VolumeData volumeData = expectedData[j];

                            var currentDepth = 0;

                            ReadOnlyFilesystemTest.TestDirectory(fs,
                                                                 "/",
                                                                 volumeData.Files,
                                                                 testFile,
                                                                 true,
                                                                 out List<ReadOnlyFilesystemTest.NextLevel>
                                                                         currentLevel,
                                                                 currentDepth);

                            while(currentLevel.Count > 0)
                            {
                                currentDepth++;
                                List<ReadOnlyFilesystemTest.NextLevel> nextLevels = [];

                                foreach(ReadOnlyFilesystemTest.NextLevel subLevel in currentLevel)
                                {
                                    ReadOnlyFilesystemTest.TestDirectory(fs,
                                                                         subLevel.Path,
                                                                         subLevel.Children,
                                                                         testFile,
                                                                         true,
                                                                         out List<ReadOnlyFilesystemTest.NextLevel>
                                                                                 nextLevel,
                                                                         currentDepth);

                                    nextLevels.AddRange(nextLevel);
                                }

                                currentLevel = nextLevels;
                            }
                        }
                    }
                }
            }
        }
    }
}