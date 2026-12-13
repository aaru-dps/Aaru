// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DensityProbeTests.cs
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


using Aaru.Core.Devices.Dumping;
using Aaru.Flux;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Dumping;

/// <summary>The density line is chosen from reads at both levels, never asked (plan §5.1.1)</summary>
[TestFixture]
public class DensityProbeTests
{
    static TrackSample Dd(double rpm = 300, int sectors = 9, double fit = 0.95) =>
        new(rpm, 2000, fit, sectors, EncodingFamily.Mfm);

    static TrackSample Hd(double rpm = 300, int sectors = 18, double fit = 0.95) =>
        new(rpm, 1000, fit, sectors, EncodingFamily.Mfm);

    [Test]
    public void A_drive_that_reads_the_same_keeps_it_low() =>
        DensityProbe.Choose([Dd(), Dd()], [Dd(), Dd()]).Should().Be((false, DensityReason.DriveIgnoresIt));

    [Test]
    public void The_level_that_reads_more_sectors_wins() =>
        DensityProbe.Choose([Hd(sectors: 0), Hd(sectors: 3)], [Hd(), Hd()])
                    .Should()
                    .Be((true, DensityReason.DecodesBetter));

    [Test]
    public void A_cleaner_signal_decides_when_both_read_everything() =>
        DensityProbe.Choose([Dd(fit: 0.97), Dd(fit: 0.96)], [Dd(fit: 0.80), Dd(fit: 0.82)])
                    .Should()
                    .Be((false, DensityReason.CleanerSignal));

    /// <summary>A dual-speed 5.25" drive: 1.2 MB media turn at 360 rpm, 360 KB media at 300</summary>
    [Test]
    public void A_dual_speed_drive_turns_each_media_at_its_own_speed()
    {
        // High density media read at 360 rpm with the line high
        DensityProbe.Choose([Hd(300), Hd(300)], [Hd(360), Hd(360)]).Should().Be((true, DensityReason.NativeSpeed));

        // Double density media read at 300 rpm with the line low; 250 kbit/s at 300 rpm reads as 300 at 360
        TrackSample fast = new(360, 1667, 0.95, 9, EncodingFamily.Mfm);

        DensityProbe.Choose([Dd(300), Dd(300)], [fast, fast])
                    .Should()
                    .Be((false, DensityReason.NativeSpeed));
    }

    [Test]
    public void Data_rate_is_two_cells_a_bit() => Dd().RateKbps.Should().BeApproximately(250, 0.001);
}