// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System.Collections.Generic;
using System.IO;
using Aaru.CommonTypes.Enums;
using Aaru.Core.Devices.Dumping;
using Aaru.Core.Devices.FloppyBoards;
using Aaru.Flux.Recovery;
using Aaru.Gui.Models;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Gui;

[TestFixture]
[Category("Unit")]
public class FloppyDumpSettingsTests
{
    [Test]
    public void DefaultsAreTheCommandsDefaults()
    {
        FloppyDumpSettings settings = new();

        settings.Drive.Should().Be(-1);
        settings.FirstTrack.Should().Be(0);
        settings.LastTrack.Should().Be(-1);
        settings.Heads.Should().Be(0);
        settings.Revolutions.Should().Be(5);
        settings.Tries.Should().Be(3);
        settings.RetryPasses.Should().BeNull();
        settings.MaxRetryPasses.Should().Be(Dump.DEFAULT_MAX_RETRY_PASSES);
        settings.Step.Should().Be(FloppyStepping.Auto);
        settings.Density.Should().Be(FloppyDensityLine.Auto);
        settings.Packed.Should().Be(FloppyFluxPacking.Auto);
        settings.DecodeBitstreams.Should().BeTrue();
        settings.DecodeSectors.Should().BeTrue();
        settings.Reconstruct.Should().BeFalse();
        settings.RiskThreshold.Should().Be(1e-4);
        settings.Resume.Should().BeTrue();
        settings.CreateGraph.Should().BeTrue();
        settings.Dimensions.Should().Be(1080);
        settings.Sound.Should().BeTrue();
        settings.Validate().Should().BeNull();
    }

    [TestCase(-2, 0, 5, 3, 0, -1)]
    [TestCase(2, 0, 5, 3, 0, -1)]
    [TestCase(0, 3, 5, 3, 0, -1)]
    [TestCase(0, -1, 5, 3, 0, -1)]
    [TestCase(0, 0, 0, 3, 0, -1)]
    [TestCase(0, 0, 51, 3, 0, -1)]
    [TestCase(0, 0, 5, 0, 0, -1)]
    [TestCase(0, 0, 5, 21, 0, -1)]
    [TestCase(0, 0, 5, 3, -1, -1)]
    [TestCase(0, 0, 5, 3, 10, 5)]
    [TestCase(0, 0, 5, 3, 0, -2)]
    [TestCase(0, 0, 5, 3, 0, 256)]
    public void OutOfRangeOptionsAreRejected(int drive, int heads, int revolutions, int tries, int firstTrack,
                                             int lastTrack)
    {
        FloppyDumpSettings settings = new()
        {
            Drive       = drive,
            Heads       = heads,
            Revolutions = revolutions,
            Tries       = tries,
            FirstTrack  = firstTrack,
            LastTrack   = lastTrack
        };

        settings.Validate().Should().NotBeNullOrEmpty();
    }

    [TestCase(0, 0, 1, 1, 0, 0)]
    [TestCase(1, 2, 50, 20, 0, 255)]
    [TestCase(-1, 1, 5, 3, 3, -1)]
    [TestCase(0, 0, 5, 3, 79, 79)]
    public void InRangeOptionsAreAccepted(int drive, int heads, int revolutions, int tries, int firstTrack,
                                          int lastTrack)
    {
        FloppyDumpSettings settings = new()
        {
            Drive       = drive,
            Heads       = heads,
            Revolutions = revolutions,
            Tries       = tries,
            FirstTrack  = firstTrack,
            LastTrack   = lastTrack
        };

        settings.Validate().Should().BeNull();
    }

    [TestCase(0.0)]
    [TestCase(1.0)]
    [TestCase(-0.5)]
    [TestCase(double.NaN)]
    public void RiskThresholdMustBeBetweenZeroAndOneWhenDecoding(double threshold)
    {
        new FloppyDumpSettings
        {
            RiskThreshold = threshold
        }.Validate().Should().NotBeNullOrEmpty();
    }

    [Test]
    public void RiskThresholdIsNotCheckedWhenNothingIsDecoded()
    {
        new FloppyDumpSettings
        {
            RiskThreshold    = 5,
            DecodeBitstreams = false,
            DecodeSectors    = false
        }.Validate().Should().BeNull();

        // Other formats keep the flux only
        new FloppyDumpSettings
        {
            RiskThreshold = 5,
            AaruFormat    = false
        }.Validate().Should().BeNull();
    }

    [Test]
    public void RetryPassesAreChecked()
    {
        new FloppyDumpSettings
        {
            RetryPasses = -1
        }.Validate().Should().NotBeNullOrEmpty();

        new FloppyDumpSettings
        {
            RetryPasses = 65536
        }.Validate().Should().NotBeNullOrEmpty();

        new FloppyDumpSettings
        {
            MaxRetryPasses = 1
        }.Validate().Should().NotBeNullOrEmpty();

        new FloppyDumpSettings
        {
            RetryPasses = 0
        }.Validate().Should().BeNull();
    }

    [Test]
    public void AFormatThatCannotHoldFluxIsRejected()
    {
        new FloppyDumpSettings
        {
            FormatHoldsFlux = false
        }.Validate().Should().NotBeNullOrEmpty();
    }

    [Test]
    public void DecodingNeedsAaruFormat()
    {
        FloppyDumpSettings settings = new()
        {
            AaruFormat = false
        };

        settings.Bitstreams.Should().BeFalse();
        settings.Sectors.Should().BeFalse();

        FloppyDumpOptions options = settings.ToFloppyOptions(0);

        options.DecodeBitstreams.Should().BeFalse();
        options.DecodeSectors.Should().BeFalse();
    }

    [Test]
    public void RecoveryTechniquesAreOffUnlessAskedFor()
    {
        RecoveryOptions recovery = new FloppyDumpSettings().ToRecovery();

        recovery.Voting.Should().BeFalse();
        recovery.Splice.Should().BeFalse();
        recovery.Repair.Should().BeFalse();
        recovery.RepairWeakChecks.Should().BeFalse();
        recovery.SequenceDetection.Should().BeTrue();
        recovery.RiskThreshold.Should().Be(1e-4);
    }

    [Test]
    public void ReconstructTurnsOnVotingSplicingAndRepair()
    {
        RecoveryOptions recovery = new FloppyDumpSettings
        {
            Reconstruct = true
        }.ToRecovery();

        recovery.Voting.Should().BeTrue();
        recovery.Splice.Should().BeTrue();
        recovery.Repair.Should().BeTrue();
        recovery.RepairWeakChecks.Should().BeFalse();
    }

    [Test]
    public void RepairWeakChecksImpliesRepairOnly()
    {
        RecoveryOptions recovery = new FloppyDumpSettings
        {
            RepairWeakChecks    = true,
            NoSequenceDetection = true
        }.ToRecovery();

        recovery.Voting.Should().BeFalse();
        recovery.Splice.Should().BeFalse();
        recovery.Repair.Should().BeTrue();
        recovery.RepairWeakChecks.Should().BeTrue();
        recovery.SequenceDetection.Should().BeFalse();
    }

    [Test]
    public void FindingTheLastTrackStartsAtTheStandardOne()
    {
        new FloppyDumpSettings().LastTrackResolved.Should().Be(79);

        new FloppyDumpSettings
        {
            FirstTrack = 90
        }.LastTrackResolved.Should().Be(90);

        new FloppyDumpSettings
        {
            LastTrack = 39
        }.LastTrackResolved.Should().Be(39);
    }

    [Test]
    public void FloppyOptionsCarryEverything()
    {
        FloppyDumpSettings settings = new()
        {
            FirstTrack     = 2,
            LastTrack      = -1,
            Heads          = 1,
            Revolutions    = 7,
            Tries          = 4,
            RetryPasses    = 6,
            MaxRetryPasses = 9,
            Step           = FloppyStepping.Double,
            Density        = FloppyDensityLine.High,
            Packed         = FloppyFluxPacking.On
        };

        FloppyDumpOptions options = settings.ToFloppyOptions(1);

        options.Unit.Should().Be(1);
        options.FirstTrack.Should().Be(2);
        options.LastTrack.Should().Be(79);
        options.FindLastTrack.Should().BeTrue();
        options.Heads.Should().Be(1);
        options.Revolutions.Should().Be(7);
        options.Tries.Should().Be(4);
        options.Retries.Should().Be(6);
        options.MaxRetries.Should().Be(9);
        options.Step.Should().Be(FloppyStepping.Double);
        options.Density.Should().Be(FloppyDensityLine.High);
        options.Packing.Should().Be(FloppyFluxPacking.On);
        options.DecodeBitstreams.Should().BeTrue();
        options.DecodeSectors.Should().BeTrue();
    }

    [Test]
    public void DumpOptionsCarryTheOutputAndTheDrive()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"floppy-settings-{Path.GetRandomFileName()}");
        Directory.CreateDirectory(dir);

        FloppyDumpSettings settings = new()
        {
            OutputPath        = Path.Combine(dir, "disk.aaruf"),
            DriveManufacturer = "Teac",
            DriveModel        = "FD-235HF",
            DriveSerial       = "123",
            DriveType         = FloppyDriveType.ThreeAndHalfInch,
            CreateGraph       = false,
            Dimensions        = 720,
            Force             = true,
            Resume            = false
        };

        try
        {
            DumpOptions options = settings.ToDumpOptions("/dev/ttyACM0", 0, new Dictionary<string, string>(), null);

            options.DevicePath.Should().Be("/dev/ttyACM0");
            options.OutputPrefix.Should().Be(Path.Combine(dir, "disk"));
            options.OutputPath.Should().Be(settings.OutputPath);
            options.DriveManufacturer.Should().Be("Teac");
            options.DriveModel.Should().Be("FD-235HF");
            options.DriveSerial.Should().Be("123");
            options.DriveType.Should().Be(FloppyDriveType.ThreeAndHalfInch);
            options.CreateGraph.Should().BeFalse();
            options.Dimensions.Should().Be(720u);
            options.Force.Should().BeTrue();
            options.DoResume.Should().BeFalse();
            options.Floppy.Should().NotBeNull();
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Test]
    public void ResumeRequestCarriesTheOptionsTheResumeFileIsComparedWith()
    {
        FloppyDumpSettings settings = new()
        {
            OutputPath  = "/tmp/x/disk.aaruf",
            Drive       = 1,
            Revolutions = 3,
            Step        = FloppyStepping.Single
        };

        FloppyResumeRequest request = settings.ToResumeRequest();

        request.OutputPath.Should().Be("/tmp/x/disk.aaruf");
        request.Drive.Should().Be(1);
        request.Revolutions.Should().Be(3);
        request.Step.Should().Be(FloppyStepping.Single);
        request.LastTrack.Should().Be(-1);
        request.LastTrackResolved.Should().Be(79);
        request.Resume.Should().BeTrue();
    }

    [Test]
    public void ResumeProbeTellsWhatTheResumeFileHolds()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"floppy-resume-{Path.GetRandomFileName()}");
        Directory.CreateDirectory(dir);

        try
        {
            string prefix = Path.Combine(dir, "disk");

            FloppyResumeProbe.Probe(prefix).Should().Be(FloppyResumeState.None);
            FloppyResumeProbe.Probe(null).Should().Be(FloppyResumeState.None);

            File.WriteAllText(prefix + ".resume.json", "not json");
            FloppyResumeProbe.Probe(prefix).Should().Be(FloppyResumeState.Invalid);

            File.WriteAllText(prefix + ".resume.json", "{\"Resume\":{}}");
            FloppyResumeProbe.Probe(prefix).Should().Be(FloppyResumeState.Other);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}