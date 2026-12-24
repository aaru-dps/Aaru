// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : GreaseweazleModelsTests.cs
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

using Aaru.Devices.Greaseweazle;
using FluentAssertions;
using NUnit.Framework;

namespace Aaru.Tests.Unit.Devices;

/// <summary>
///     GET_INFO's firmware information of Greaseweazles, and the names of their models and microcontrollers. The
///     answers are laid out by hand as greaseweazle-firmware's struct gw_info, with the values its board code sets,
///     not captured from boards.
/// </summary>
[TestFixture]
public class GreaseweazleModelsTests
{
    /// <summary>A Greaseweazle F7 v3 running firmware 1.6: 72 MHz sampling, high speed USB, 128 KiB buffer</summary>
    static readonly byte[] _f7V3 =
    [
        1, 6, 1, 22, 0x00, 0xA2, 0x4A, 0x04, 7, 7, 1, 0, 0xD8, 0x00, 0x00, 0x01, 0x80, 0x00, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0
    ];

    /// <summary>A Greaseweazle V4.1 running firmware 1.5 on an AT32F403A, full speed USB</summary>
    static readonly byte[] _v41 =
    [
        1, 5, 1, 22, 0x00, 0xA2, 0x4A, 0x04, 4, 2, 0, 7, 0x20, 0x01, 0xE0, 0x00, 0x40, 0x00, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0
    ];

    /// <summary>Firmware 0.27, older than hardware models: only the F1 ran it, and it reports none</summary>
    static readonly byte[] _old =
    [
        0, 27, 1, 19, 0x00, 0xA2, 0x4A, 0x04, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0
    ];

    [Test]
    public void Firmware_information_is_read_as_the_firmware_lays_it_out()
    {
        FirmwareInfo info = Models.Parse(_f7V3);

        info.Major.Should().Be(1);
        info.Minor.Should().Be(6);
        info.IsMainFirmware.Should().Be(1);
        info.MaxCommand.Should().Be(22);
        info.SampleFrequency.Should().Be(72000000);
        info.HardwareModel.Should().Be(Models.F7);
        info.HardwareSubmodel.Should().Be(7);
        info.UsbSpeed.Should().Be(1);
        info.McuId.Should().Be(0);
        info.McuMhz.Should().Be(216);
        info.McuSramKb.Should().Be(256);
        info.UsbBufferKb.Should().Be(128);
    }

    [Test]
    public void Models_are_named_as_the_official_tools_name_them()
    {
        FirmwareInfo f7 = Models.Parse(_f7V3);
        FirmwareInfo v4 = Models.Parse(_v41);

        Models.Name(f7.HardwareModel, f7.HardwareSubmodel).Should().Be("Greaseweazle F7 v3 \"Thunderbolt\"");
        Models.Name(v4.HardwareModel, v4.HardwareSubmodel).Should().Be("Greaseweazle V4.1");
        Models.Name(Models.F1, 1).Should().Be("Greaseweazle F1 Plus");
        Models.Name(Models.F7, 3).Should().Be("Greaseweazle F7 v2");
        Models.Name(Models.ADAFRUIT, 0).Should().Be("Adafruit Floppy Generic");
    }

    [Test]
    public void Unknown_models_have_no_name()
    {
        Models.Name(Models.F7, 8).Should().BeNull();
        Models.Name(9, 0).Should().BeNull();
    }

    [Test]
    public void Firmware_that_reports_no_model_is_an_F1()
    {
        FirmwareInfo info = Models.Parse(_old);

        info.HardwareModel.Should().Be(Models.F1);
        Models.Name(info.HardwareModel, info.HardwareSubmodel).Should().Be("Greaseweazle F1");
    }

    [Test]
    public void Only_the_main_firmware_new_enough_is_usable()
    {
        Models.IsUsable(Models.Parse(_f7V3)).Should().BeTrue();
        Models.IsUsable(Models.Parse(_old)).Should().BeFalse();

        FirmwareInfo bootloader = Models.Parse(_f7V3);
        bootloader.IsMainFirmware = 0;
        Models.IsUsable(bootloader).Should().BeFalse();
    }

    [Test]
    public void Variants_are_named_without_the_greaseweazle()
    {
        Models.Variant(Models.F7, 2).Should().Be("F7 Lightning");
        Models.Variant(Models.V4, 1).Should().Be("V4 Slim");
    }

    [Test]
    public void Microcontrollers_are_named_by_series_or_by_stm32_family()
    {
        Models.Microcontroller(Models.Parse(_v41)).Should().Be("AT32F403A");
        Models.Microcontroller(Models.Parse(_f7V3)).Should().Be("STM32F7");
        Models.Microcontroller(Models.Parse(_old)).Should().Be("STM32F1");

        FirmwareInfo unknown = Models.Parse(_v41);
        unknown.McuId = 0x55;
        Models.Microcontroller(unknown).Should().BeNull();
    }

    [Test]
    public void The_list_describes_model_and_firmware()
    {
        string described = GreaseweazleBoards.Describe(Models.Parse(_f7V3));

        described.Should().StartWith("F7 v3 \"Thunderbolt\" (").And.Contain("1.6");

        GreaseweazleBoards.Describe(Models.Parse(_old)).Should().StartWith("F1 (").And.Contain("0.27");
    }
}