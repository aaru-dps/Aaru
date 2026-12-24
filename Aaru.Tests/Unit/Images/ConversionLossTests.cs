// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : ConversionLossTests.cs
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
using System.Linq;
using System.Reflection;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Core.Image;
using Aaru.Images;
using FluentAssertions;
using NUnit.Framework;
using Metadata = Aaru.CommonTypes.AaruMetadata.Metadata;
using Track = Aaru.CommonTypes.Structs.Track;
using TrackType = Aaru.CommonTypes.Enums.TrackType;

namespace Aaru.Tests.Unit.Images;

/// <summary>Checks what <see cref="ConversionLoss" /> reports converting an optical image to real output formats</summary>
[TestFixture]
public class ConversionLossTests
{
    /// <summary>Stands in for an opened optical image, answering only what the analysis reads</summary>
    public class FakeOpticalImage : DispatchProxy
    {
        public bool          HasDpm;
        public ImageInfo     ImageInfo;
        public Metadata      Metadata;
        public List<Session> Sessions = [];
        public List<Track>   Tracks   = [];

        /// <inheritdoc />
        protected override object Invoke(MethodInfo targetMethod, object[] args)
        {
            switch(targetMethod?.Name)
            {
                case "get_Info":
                    return ImageInfo;
                case "get_Tracks":
                    return Tracks;
                case "get_Sessions":
                    return Sessions;
                case "get_AaruMetadata":
                    return Metadata;
                case "ReadDpm":
                    if(args is { Length: > 0 }) args[0] = new DataPositionMeasurement();

                    return HasDpm ? ErrorNumber.NoError : ErrorNumber.NoData;
            }

            return targetMethod?.ReturnType.IsValueType == true
                       ? System.Activator.CreateInstance(targetMethod.ReturnType)
                       : null;
        }
    }

    /// <summary>Creates a single session audio Compact Disc with the given tracks</summary>
    static (IOpticalMediaImage image, FakeOpticalImage fake) CreateCd(params Track[] tracks)
    {
        IOpticalMediaImage image = DispatchProxy.Create<IOpticalMediaImage, FakeOpticalImage>();
        var                fake  = (FakeOpticalImage)(object)image;

        fake.ImageInfo = new ImageInfo
        {
            MediaType          = MediaType.CDDA,
            Sectors            = tracks.Max(static t => t.EndSector) + 1,
            SectorSize         = 2352,
            ReadableMediaTags  = [],
            ReadableSectorTags = []
        };

        fake.Tracks.AddRange(tracks);

        fake.Sessions.Add(new Session
        {
            Sequence    = 1,
            StartTrack  = 1,
            EndTrack    = (uint)tracks.Length,
            StartSector = 0,
            EndSector   = fake.ImageInfo.Sectors - 1
        });

        return (image, fake);
    }

    static Track AudioTrack(uint sequence, ulong start, ulong end, ulong pregap)
    {
        return new Track
        {
            Sequence          = sequence,
            Session           = 1,
            StartSector       = start,
            EndSector         = end,
            Pregap            = pregap,
            Type              = TrackType.Audio,
            BytesPerSector    = 2352,
            RawBytesPerSector = 2352,
            Indexes =
            {
                [1] = (int)start
            }
        };
    }

    static List<ConversionLossItem> Analyze(IOpticalMediaImage image, IBaseWritableImage output,
                                            bool hasMetadata = false, bool hasDumpHardware = false,
                                            uint negativeSectors = 0) =>
        ConversionLoss.Analyze(image,
                               output,
                               image.Info.MediaType,
                               negativeSectors,
                               0,
                               hasMetadata,
                               hasDumpHardware);

    /// <summary>Stands in for an opened floppy image with one track</summary>
    public class FakeFloppyImage : DispatchProxy
    {
        public ImageInfo ImageInfo;

        /// <inheritdoc />
        protected override object Invoke(MethodInfo targetMethod, object[] args)
        {
            switch(targetMethod?.Name)
            {
                case "get_Info":
                    return ImageInfo;
                case "get_FloppyTracks":
                    return new List<FloppyTrackInfo>
                    {
                        new()
                        {
                            Head  = 0,
                            Track = 0
                        }
                    };
                case "get_FloppyMappings":
                    return new List<FloppyMapping>();
            }

            return targetMethod?.ReturnType.IsValueType == true
                       ? System.Activator.CreateInstance(targetMethod.ReturnType)
                       : null;
        }
    }

    [Test]
    public void Floppy_track_layout_is_kept_only_by_floppy_images()
    {
        IFloppyImage image = DispatchProxy.Create<IFloppyImage, FakeFloppyImage>();

        ((FakeFloppyImage)(object)image).ImageInfo = new ImageInfo
        {
            MediaType          = MediaType.DOS_35_HD,
            Sectors            = 2880,
            SectorSize         = 512,
            ReadableMediaTags  = [],
            ReadableSectorTags = []
        };

        ConversionLoss.Analyze(image, new AaruFormat(), MediaType.DOS_35_HD, 0, 0, false, false)
                      .Should()
                      .NotContain(static l => l.Kind == ConversionLossKind.TrackLayout);

        ConversionLoss.Analyze(image, new ZZZRawImage(), MediaType.DOS_35_HD, 0, 0, false, false)
                      .Should()
                      .ContainSingle(static l => l.Kind == ConversionLossKind.TrackLayout && !l.Blocking);
    }

    [Test]
    public void Clean_conversion_reports_nothing()
    {
        (IOpticalMediaImage image, _) = CreateCd(AudioTrack(1, 0, 999, 150), AudioTrack(2, 1000, 1999, 0));

        Analyze(image, new CdrWin()).Should().BeEmpty();
    }

    [Test]
    public void AaruFormat_keeps_everything()
    {
        Track track2 = AudioTrack(2, 1000, 1999, 150);
        track2.Indexes[2] = 1500;

        (IOpticalMediaImage image, FakeOpticalImage fake) = CreateCd(AudioTrack(1, 0, 999, 150), track2);
        fake.ImageInfo.ReadableMediaTags.Add(MediaTagType.CD_FullTOC);
        fake.ImageInfo.ReadableSectorTags.Add(SectorTagType.CdSectorSubchannel);
        fake.Sessions.Add(new Session
        {
            Sequence   = 2,
            StartTrack = 3,
            EndTrack   = 3
        });
        fake.HasDpm = true;

        Analyze(image, new AaruFormat(), true, true, 150).Should().BeEmpty();
    }

    [Test]
    public void Reports_every_loss_at_once()
    {
        (IOpticalMediaImage image, FakeOpticalImage fake) = CreateCd(AudioTrack(1, 0, 999, 150));
        fake.ImageInfo.ReadableMediaTags.Add(MediaTagType.CD_FullTOC);
        fake.ImageInfo.ReadableMediaTags.Add(MediaTagType.CD_ATIP);
        fake.ImageInfo.ReadableSectorTags.Add(SectorTagType.CdSectorSubchannel);
        fake.HasDpm = true;

        List<ConversionLossItem> losses = Analyze(image, new CdrWin(), true, true, 150);

        losses.Select(static l => l.Kind)
              .Should()
              .BeEquivalentTo([
                                  ConversionLossKind.MediaTag, ConversionLossKind.MediaTag,
                                  ConversionLossKind.SectorTag, ConversionLossKind.NegativeSectors,
                                  ConversionLossKind.Dpm, ConversionLossKind.AaruMetadata
                              ]);

        losses.Should().OnlyContain(static l => !l.Blocking);
    }

    [Test]
    public void Dump_hardware_is_kept_by_cdrwin_but_not_by_clonecd()
    {
        (IOpticalMediaImage image, _) = CreateCd(AudioTrack(1, 0, 999, 150));

        Analyze(image, new CdrWin(), hasDumpHardware: true).Should().BeEmpty();

        Analyze(image, new CloneCd(), hasDumpHardware: true)
           .Should()
           .ContainSingle(static l => l.Kind == ConversionLossKind.DumpHardware);
    }

    [Test]
    public void Sessions_cannot_be_forced()
    {
        (IOpticalMediaImage image, FakeOpticalImage fake) =
            CreateCd(AudioTrack(1, 0, 999, 150), AudioTrack(2, 1000, 1999, 0));

        fake.Sessions.Add(new Session
        {
            Sequence   = 2,
            StartTrack = 2,
            EndTrack   = 2
        });

        Analyze(image, new Cdrdao())
           .Should()
           .ContainSingle(static l => l.Kind == ConversionLossKind.Sessions && l.Blocking);
    }

    [Test]
    public void Indexes_are_lost_without_subchannel()
    {
        Track track = AudioTrack(1, 0, 999, 150);
        track.Indexes[2] = 500;

        (IOpticalMediaImage image, FakeOpticalImage fake) = CreateCd(track);

        Analyze(image, new CloneCd()).Should().ContainSingle(static l => l.Kind == ConversionLossKind.Indexes);

        // CloneCD keeps the raw subchannel, where the indexes are
        fake.ImageInfo.ReadableSectorTags.Add(SectorTagType.CdSectorSubchannel);

        Analyze(image, new CloneCd()).Should().BeEmpty();
    }

    [Test]
    public void First_track_pregap_is_not_a_loss()
    {
        (IOpticalMediaImage image, _) = CreateCd(AudioTrack(1, 0, 999, 150), AudioTrack(2, 1000, 1999, 0));

        Analyze(image, new Alcohol120()).Should().BeEmpty();

        (image, _) = CreateCd(AudioTrack(1, 0, 999, 150), AudioTrack(2, 1000, 1999, 75));

        Analyze(image, new Alcohol120()).Should().ContainSingle(static l => l.Kind == ConversionLossKind.Pregaps);
    }
}