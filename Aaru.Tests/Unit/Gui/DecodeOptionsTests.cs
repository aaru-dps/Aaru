// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DecodeOptionsTests.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Unit tests.
//
// --[ Description ] ----------------------------------------------------------
//
//     Tests the mapping and validation of the options of the decode window.
//
// --[ License ] --------------------------------------------------------------
//
//     This program is free software: you can redistribute it and/or modify
//     it under the terms of the GNU General public License as
//     published by the Free Software Foundation, either version 3 of the
//     License, or (at your option) any later version.
//
//     This program is distributed in the hope that it will be useful,
//     but WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//     GNU General public License for more details.
//
//     You should have received a copy of the GNU General public License
//     along with this program.  If not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using Aaru.CommonTypes.Enums;
using Aaru.Flux.Recovery;
using Aaru.Gui.Models;
using Aaru.Localization;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Gui;

/// <summary>Options of the decode window: what the command would refuse, and the recovery switches it maps to</summary>
[TestFixture]
public class DecodeOptionsTests
{
    // Flux input, AaruFormat output: holds everything
    static readonly DecodeCapabilities _all = new(true, false, true, true, true);

    // Flux input, an output of bitstreams only (HFE like)
    static readonly DecodeCapabilities _bitstreamsOnly = new(true, false, true, false, false);

    // Bitstream input to AaruFormat
    static readonly DecodeCapabilities _fromBitstreams = new(false, true, true, true, true);

    [Test]
    public void NothingChosenIsRefused()
    {
        new DecodeOptions().Validate(_all).Should().Be(UI.Decode_choose_bitstreams_sectors_or_both);
    }

    [Test]
    public void EitherLayerOrBothIsAccepted()
    {
        new DecodeOptions { Bitstreams = true }.Validate(_all).Should().BeNull();
        new DecodeOptions { Sectors    = true }.Validate(_all).Should().BeNull();
        new DecodeOptions { Bitstreams = true, Sectors = true }.Validate(_all).Should().BeNull();
    }

    [Test]
    public void SectorsNeedAaruFormat()
    {
        new DecodeOptions { Sectors = true }.Validate(_bitstreamsOnly).Should().Be(UI.Decode_sectors_need_AaruFormat);
        _bitstreamsOnly.SectorsReason.Should().Be(UI.Decode_sectors_need_AaruFormat);
        _all.SectorsReason.Should().BeNull();
    }

    [Test]
    public void BitstreamsNeedAWritableBitstreamImage()
    {
        DecodeCapabilities none = new(true, false, false, false, true);

        new DecodeOptions { Bitstreams = true }.Validate(none).Should().Be(UI.Decode_output_cannot_hold_bitstreams);
        none.BitstreamsReason.Should().Be(UI.Decode_output_cannot_hold_bitstreams);
    }

    [Test]
    public void KeepingFluxNeedsFluxInTheInputAndTheOutput()
    {
        new DecodeOptions { Sectors = true, KeepFlux = true }.Validate(_bitstreamsOnly)
                                                             .Should()
                                                             .Be(UI.Decode_sectors_need_AaruFormat);

        new DecodeOptions { Bitstreams = true, KeepFlux = true }.Validate(_bitstreamsOnly)
                                                                .Should()
                                                                .Be(UI.Decode_output_cannot_hold_flux);

        new DecodeOptions { Sectors = true, KeepFlux = true }.Validate(_fromBitstreams)
                                                             .Should()
                                                             .Be(UI.Decode_input_has_no_flux_to_keep);
    }

    [Test]
    public void BitstreamInputKeepsItsBitstreamsAndDoesNotMakeThem()
    {
        new DecodeOptions { Bitstreams = true }.Validate(_fromBitstreams)
                                               .Should()
                                               .Be(UI.Decode_input_is_bitstreams_keep_them_instead);

        new DecodeOptions { Sectors = true, KeepBitstream = true }.Validate(_fromBitstreams).Should().BeNull();
        new DecodeOptions { Sectors = true, KeepBitstream = true }.Validate(_all)
                                                                  .Should()
                                                                  .Be(UI.Decode_input_has_no_bitstreams_to_keep);
    }

    [Test]
    public void BitstreamsMadeAndKeptAreNotBoth()
    {
        DecodeCapabilities both = new(true, true, true, true, true);

        new DecodeOptions { Bitstreams = true, KeepBitstream = true }.Validate(both)
                                                                     .Should()
                                                                     .Be(UI.Decode_bitstreams_made_or_kept_not_both);
    }

    [Test]
    public void InputWithNothingToDecodeIsRefused()
    {
        DecodeCapabilities empty = new(false, false, true, true, true);

        new DecodeOptions { Sectors = true }.Validate(empty).Should().Be(UI.Decode_input_has_no_flux_nor_bitstreams);
        empty.InputDecodable.Should().BeFalse();
        _all.InputDecodable.Should().BeTrue();
        _fromBitstreams.InputDecodable.Should().BeTrue();
    }

    [TestCase(0.0, false)]
    [TestCase(1.0, false)]
    [TestCase(-0.5, false)]
    [TestCase(1.5, false)]
    [TestCase(1e-4, true)]
    [TestCase(0.5, true)]
    [TestCase(0.999, true)]
    public void RiskThresholdIsBetween0And1(double risk, bool valid)
    {
        DecodeOptions.IsValidRisk(risk).Should().Be(valid);

        string reason = new DecodeOptions { Sectors = true, RiskThreshold = risk }.Validate(_all);

        if(valid)
            reason.Should().BeNull();
        else
            reason.Should().Be(UI.Risk_threshold_must_be_between_0_and_1);
    }

    [TestCase("0.0001", true, 1e-4)]
    [TestCase(" 1e-3 ", true, 1e-3)]
    [TestCase("0", false, 0)]
    [TestCase("1", false, 0)]
    [TestCase("abc", false, 0)]
    [TestCase("", false, 0)]
    [TestCase(null, false, 0)]
    public void RiskThresholdTextIsParsed(string text, bool valid, double expected)
    {
        DecodeOptions.TryParseRisk(text, out double risk).Should().Be(valid);

        if(valid) risk.Should().BeApproximately(expected, 1e-12);
    }

    [Test]
    public void RecoveryTechniquesAreOffUnlessAsked()
    {
        RecoveryOptions recovery = new DecodeOptions().ToRecovery();

        recovery.Voting.Should().BeFalse();
        recovery.Splice.Should().BeFalse();
        recovery.Repair.Should().BeFalse();
        recovery.RepairWeakChecks.Should().BeFalse();
        recovery.NoReconstruction.Should().BeFalse();
        recovery.SequenceDetection.Should().BeTrue();
        recovery.RiskThreshold.Should().Be(RecoveryOptions.CALIBRATED_RISK_THRESHOLD);
    }

    [Test]
    public void RecoverySwitchesAreMapped()
    {
        RecoveryOptions recovery = new DecodeOptions
        {
            Voting            = true,
            Splice            = true,
            SequenceDetection = false,
            RiskThreshold     = 0.01
        }.ToRecovery();

        recovery.Voting.Should().BeTrue();
        recovery.Splice.Should().BeTrue();
        recovery.Repair.Should().BeFalse();
        recovery.SequenceDetection.Should().BeFalse();
        recovery.RiskThreshold.Should().Be(0.01);
    }

    [Test]
    public void RepairingWeakChecksImpliesRepair()
    {
        RecoveryOptions recovery = new DecodeOptions { RepairWeakChecks = true }.ToRecovery();

        recovery.Repair.Should().BeTrue();
        recovery.RepairWeakChecks.Should().BeTrue();
        recovery.Voting.Should().BeFalse();
    }

    [Test]
    public void RiskAboveCalibrationIsToldOnlyWithATechniqueOn()
    {
        new DecodeOptions { RiskThreshold = 0.01 }.RiskAboveCalibrated.Should().BeFalse();
        new DecodeOptions { RiskThreshold = 0.01, Voting = true }.RiskAboveCalibrated.Should().BeTrue();
        new DecodeOptions { Voting = true }.RiskAboveCalibrated.Should().BeFalse();

        new DecodeOptions { Repair = true }.RiskAboveCalibrated.Should().BeFalse();
    }

    [Test]
    public void OutputOptionsAreParsed()
    {
        var options = new DecodeOptions { OutputOptions = "compress=true,deduplicate=false" };

        options.ParseOutputOptions().Should().Contain("compress", "true").And.Contain("deduplicate", "false");
        new DecodeOptions().ParseOutputOptions().Should().BeEmpty();
    }
}