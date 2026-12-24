// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Info.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Commands.
//
// --[ Description ] ----------------------------------------------------------
//
//     Implements the 'info' command.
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
// Copyright © 2021-2026 Rebecca Wallander
// ****************************************************************************/

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs.Devices.ATA;
using Aaru.CommonTypes.Structs.Devices.SCSI;
using Aaru.Core;
using Aaru.Core.Devices.FloppyBoards;
using Aaru.Devices.Remote;
using Aaru.Core.Devices.KryoFlux;
using Aaru.Core.Logging;
using Aaru.Database;
using Aaru.Database.Models;
using Aaru.Decoders.DVD;
using Aaru.Decoders.PCMCIA;
using Aaru.Decoders.SCSI;
using Aaru.Decoders.SCSI.MMC;
using Aaru.Decoders.SCSI.SSC;
using Aaru.Devices;
using Aaru.Devices.Greaseweazle;
using Aaru.Devices.KryoFlux;
using Aaru.Helpers;
using Aaru.Localization;
using Aaru.Logging;
using Humanizer;
using Spectre.Console;
using Spectre.Console.Cli;
using DeviceInfo = Aaru.Core.Devices.Info.DeviceInfo;
using Inquiry = Aaru.Decoders.SCSI.Inquiry;
using SuperCardProBoard = Aaru.Devices.SuperCardPro.SuperCardProBoard;
using SuperCardProBoards = Aaru.Devices.SuperCardPro.SuperCardProBoards;
using SuperCardProConnection = Aaru.Devices.SuperCardPro.Connection;
using SuperCardProProtocol = Aaru.Devices.SuperCardPro.Protocol;
using Tuple = Aaru.Decoders.PCMCIA.Tuple;

namespace Aaru.Commands.Device;

[Description("Gets information about a device.")]
sealed class DeviceInfoCommand : Command<DeviceInfoCommand.Settings>
{
    const string MODULE_NAME = "Device-Info command";

    protected override int Execute(CommandContext context, Settings settings, CancellationToken cancellationToken)
    {
        MainClass.PrintCopyright();

        Statistics.AddCommand("device-info");

        AaruLogging.Debug(MODULE_NAME, "--debug={0}",         settings.Debug);
        AaruLogging.Debug(MODULE_NAME, "--device={0}",        Markup.Escape(settings.Path         ?? ""));
        AaruLogging.Debug(MODULE_NAME, "--output-prefix={0}", Markup.Escape(settings.OutputPrefix ?? ""));
        AaruLogging.Debug(MODULE_NAME, "--verbose={0}",       settings.Verbose);

        string devicePath = settings.Path;

        if(devicePath.Length == 2 && devicePath[1] == ':' && devicePath[0] != '/' && char.IsLetter(devicePath[0]))
            devicePath = "\\\\.\\" + char.ToUpper(devicePath[0]) + ':';

        // A floppy board on an aaruremote server is not a storage device either; only remote URIs are looked for
        if(RemoteFloppyBoards.TryParseUri(devicePath, out _, out _) &&
           RemoteFloppyBoards.Find(devicePath) is { } remoteBoard)
            return RemoteFloppyBoardInfo(remoteBoard);

        // A KryoFlux board is a serial port, not a storage device
        if(Boards.Find(devicePath) is { } board) return KryoFluxInfo(board);

        // So is a Greaseweazle
        if(GreaseweazleBoards.Find(devicePath) is { } greaseweazle) return GreaseweazleInfo(greaseweazle);

        // And a SuperCard Pro
        if(SuperCardProBoards.Find(devicePath) is { } superCardPro) return SuperCardProInfo(superCardPro);

        var dev = Devices.Device.Create(devicePath, out ErrorNumber devErrno);

        switch(dev)
        {
            case null:
                AaruLogging.Error(string.Format(UI.Could_not_open_device_error_0, Error.Print(devErrno)));

                return (int)ErrorNumber.CannotOpenDevice;
            case Devices.Remote.Device remoteDev:
                Statistics.AddRemote(remoteDev.RemoteApplication,
                                     remoteDev.RemoteVersion,
                                     remoteDev.RemoteOperatingSystem,
                                     remoteDev.RemoteOperatingSystemVersion,
                                     remoteDev.RemoteArchitecture);

                break;
        }

        if(dev.Error)
        {
            AaruLogging.Error(Error.Print(dev.LastError));

            return (int)ErrorNumber.CannotOpenDevice;
        }

        Statistics.AddDevice(dev);

        DeviceLog.StartLog(dev, false);

        Table table;

        if(dev.IsUsb)
        {
            table = new Table
            {
                Title = new TableTitle(UI.Title_USB_device)
            };

            AaruLogging.Information(UI.Title_USB_device);

            table.HideHeaders();
            table.AddColumn("");
            table.AddColumn("");
            table.Columns[0].RightAligned();
            table.Border(TableBorder.Rounded);
            table.BorderColor(Color.Yellow);

            if(dev.UsbDescriptors != null)
            {
                table.AddRow(UI.Title_Descriptor_size, $"[lime]{dev.UsbDescriptors.Length}[/]");

                AaruLogging.Information($"{UI.Title_Descriptor_size}: {dev.UsbDescriptors.Length}");
            }

            table.AddRow(UI.Title_Vendor_ID,  $"[lime]{dev.UsbVendorId:X4}[/]");
            table.AddRow(UI.Title_Product_ID, $"[lime]{dev.UsbProductId:X4}[/]");

            table.AddRow(UI.Title_Manufacturer, $"[purple]{Markup.Escape(dev.UsbManufacturerString ?? "")}[/]");

            table.AddRow(UI.Title_Product, $"[purple]{Markup.Escape(dev.UsbProductString ?? "")}[/]");

            table.AddRow(UI.Title_Serial_number, $"[aqua]{Markup.Escape(dev.UsbSerialString ?? "")}[/]");

            AaruLogging.Information($"{UI.Title_Vendor_ID}: {dev.UsbVendorId:X4}");
            AaruLogging.Information($"{UI.Title_Product_ID}: {dev.UsbProductId:X4}");
            AaruLogging.Information($"{UI.Title_Manufacturer}: {dev.UsbManufacturerString}");
            AaruLogging.Information($"{UI.Title_Product}: {dev.UsbProductString}");
            AaruLogging.Information($"{UI.Title_Serial_number}: {dev.UsbSerialString}");

            AnsiConsole.Write(table);
            AaruLogging.WriteLine();
        }

        if(dev.IsFireWire)
        {
            table = new Table
            {
                Title = new TableTitle(UI.Title_FireWire_device)
            };

            AaruLogging.Information(UI.Title_FireWire_device);

            table.HideHeaders();
            table.AddColumn("");
            table.AddColumn("");
            table.Columns[0].RightAligned();
            table.Border(TableBorder.Rounded);
            table.BorderColor(Color.Yellow);

            table.AddRow(UI.Title_Vendor_ID, $"[lime]{dev.FireWireVendor:X6}[/]");
            table.AddRow(UI.Title_Model_ID,  $"[lime]{dev.FireWireModel:X6}[/]");

            table.AddRow(UI.Title_Vendor, $"[purple]{Markup.Escape(dev.FireWireVendorName ?? "")}[/]");

            table.AddRow(UI.Title_Model, $"[purple]{Markup.Escape(dev.FireWireModelName ?? "")}[/]");

            table.AddRow(UI.Title_GUID, $"[lime]{dev.FireWireGuid:X16}[/]");

            AaruLogging.Information($"{UI.Title_Vendor_ID}: {dev.FireWireVendor:X6}");
            AaruLogging.Information($"{UI.Title_Model_ID}: {dev.FireWireModel:X6}");
            AaruLogging.Information($"{UI.Title_Vendor}: {dev.FireWireVendorName}");
            AaruLogging.Information($"{UI.Title_Model}: {dev.FireWireModelName}");
            AaruLogging.Information($"{UI.Title_GUID}: {dev.FireWireGuid:X16}");

            AnsiConsole.Write(table);
            AaruLogging.WriteLine();
        }

        if(dev.IsPcmcia)
        {
            AaruLogging.WriteLine(UI.Title_PCMCIA_device);
            AaruLogging.WriteLine(UI.PCMCIA_CIS_is_0_bytes, dev.Cis.Length);
            Tuple[] tuples = CIS.GetTuples(dev.Cis);

            if(tuples != null)
            {
                foreach(Tuple tuple in tuples)
                {
                    switch(tuple.Code)
                    {
                        case TupleCodes.CISTPL_NULL:
                        case TupleCodes.CISTPL_END:
                            break;
                        case TupleCodes.CISTPL_DEVICEGEO:
                        case TupleCodes.CISTPL_DEVICEGEO_A:
                            AaruLogging.WriteLine(CIS.PrettifyDeviceGeometryTuple(tuple));

                            break;
                        case TupleCodes.CISTPL_MANFID:
                            AaruLogging.WriteLine(CIS.PrettifyManufacturerIdentificationTuple(tuple));

                            break;
                        case TupleCodes.CISTPL_VERS_1:
                            AaruLogging.WriteLine(CIS.PrettifyLevel1VersionTuple(tuple));

                            break;
                        case TupleCodes.CISTPL_ALTSTR:
                        case TupleCodes.CISTPL_BAR:
                        case TupleCodes.CISTPL_BATTERY:
                        case TupleCodes.CISTPL_BYTEORDER:
                        case TupleCodes.CISTPL_CFTABLE_ENTRY:
                        case TupleCodes.CISTPL_CFTABLE_ENTRY_CB:
                        case TupleCodes.CISTPL_CHECKSUM:
                        case TupleCodes.CISTPL_CONFIG:
                        case TupleCodes.CISTPL_CONFIG_CB:
                        case TupleCodes.CISTPL_DATE:
                        case TupleCodes.CISTPL_DEVICE:
                        case TupleCodes.CISTPL_DEVICE_A:
                        case TupleCodes.CISTPL_DEVICE_OA:
                        case TupleCodes.CISTPL_DEVICE_OC:
                        case TupleCodes.CISTPL_EXTDEVIC:
                        case TupleCodes.CISTPL_FORMAT:
                        case TupleCodes.CISTPL_FORMAT_A:
                        case TupleCodes.CISTPL_FUNCE:
                        case TupleCodes.CISTPL_FUNCID:
                        case TupleCodes.CISTPL_GEOMETRY:
                        case TupleCodes.CISTPL_INDIRECT:
                        case TupleCodes.CISTPL_JEDEC_A:
                        case TupleCodes.CISTPL_JEDEC_C:
                        case TupleCodes.CISTPL_LINKTARGET:
                        case TupleCodes.CISTPL_LONGLINK_A:
                        case TupleCodes.CISTPL_LONGLINK_C:
                        case TupleCodes.CISTPL_LONGLINK_CB:
                        case TupleCodes.CISTPL_LONGLINK_MFC:
                        case TupleCodes.CISTPL_NO_LINK:
                        case TupleCodes.CISTPL_ORG:
                        case TupleCodes.CISTPL_PWR_MGMNT:
                        case TupleCodes.CISTPL_SPCL:
                        case TupleCodes.CISTPL_SWIL:
                        case TupleCodes.CISTPL_VERS_2:
                            AaruLogging.Debug(MODULE_NAME,
                                              Localization.Core.Invoke_Found_undecoded_tuple_ID_0,
                                              tuple.Code);

                            break;
                        default:
                            AaruLogging.Debug(MODULE_NAME,
                                              Localization.Core.Found_unknown_tuple_ID_0,
                                              (byte)tuple.Code);

                            break;
                    }
                }
            }
            else
                AaruLogging.Debug(MODULE_NAME, Localization.Core.Could_not_get_tuples);
        }

        var devInfo = new DeviceInfo(dev);

        if(devInfo.AtaIdentify != null)
        {
            DataFile.WriteTo(MODULE_NAME,
                             settings.OutputPrefix,
                             "_ata_identify.bin",
                             "ATA IDENTIFY",
                             devInfo.AtaIdentify);

            Identify.IdentifyDevice? decodedIdentify = Identify.Decode(devInfo.AtaIdentify);
            AaruLogging.WriteLine(Decoders.ATA.Identify.Prettify(decodedIdentify));

            if(devInfo.AtaMcptError.HasValue)
            {
                AaruLogging.WriteLine(Localization.Core.Device_supports_MCPT_Command_Set);

                switch(devInfo.AtaMcptError.Value.DeviceHead & 0x7)
                {
                    case 0:
                        AaruLogging.WriteLine(Localization.Core.Device_reports_incorrect_media_card_type);

                        break;
                    case 1:
                        AaruLogging.WriteLine(Localization.Core.Device_contains_SD_card);

                        break;
                    case 2:
                        AaruLogging.WriteLine(Localization.Core.Device_contains_MMC);

                        break;
                    case 3:
                        AaruLogging.WriteLine(Localization.Core.Device_contains_SDIO_card);

                        break;
                    case 4:
                        AaruLogging.WriteLine(Localization.Core.Device_contains_SM_card);

                        break;
                    default:
                        AaruLogging.WriteLine(Localization.Core.Device_contains_unknown_media_card_type_0,
                                              devInfo.AtaMcptError.Value.DeviceHead & 0x07);

                        break;
                }

                if((devInfo.AtaMcptError.Value.DeviceHead & 0x08) == 0x08)
                    AaruLogging.WriteLine(Localization.Core.Media_card_is_write_protected);

                var specificData = (ushort)(devInfo.AtaMcptError.Value.CylinderHigh * 0x100 +
                                            devInfo.AtaMcptError.Value.CylinderLow);

                if(specificData != 0) AaruLogging.WriteLine(Localization.Core.Card_specific_data_0, specificData);
            }

            if(decodedIdentify.HasValue)
            {
                Identify.IdentifyDevice ataid = decodedIdentify.Value;

                ulong blocks;

                if(ataid is { CurrentCylinders: > 0, CurrentHeads: > 0, CurrentSectorsPerTrack: > 0 })
                {
                    blocks = (ulong)Math.Max(ataid.CurrentCylinders * ataid.CurrentHeads * ataid.CurrentSectorsPerTrack,
                                             ataid.CurrentSectors);
                }
                else
                    blocks = (ulong)(ataid.Cylinders * ataid.Heads * ataid.SectorsPerTrack);

                if(ataid.Capabilities.HasFlag(Identify.CapabilitiesBit.LBASupport)) blocks = ataid.LBASectors;

                if(ataid.CommandSet2.HasFlag(Identify.CommandSetBit2.LBA48)) blocks = ataid.LBA48Sectors;

                bool removable = ataid.GeneralConfiguration.HasFlag(Identify.GeneralConfigurationBit.Removable);

                MediaType mediaType =
                    MediaTypeFromDevice.GetFromAta(dev.Manufacturer,
                                                   dev.Model,
                                                   removable,
                                                   dev.IsCompactFlash,
                                                   dev.IsPcmcia,
                                                   blocks);

                AaruLogging.WriteLine(removable
                                          ? Localization.Core.Media_identified_as_0
                                          : Localization.Core.Device_identified_as_0,
                                      mediaType.Humanize());

                Statistics.AddMedia(mediaType, true);
            }
        }

        if(devInfo.AtapiIdentify != null)
        {
            DataFile.WriteTo(MODULE_NAME,
                             settings.OutputPrefix,
                             "_atapi_identify.bin",
                             "ATAPI IDENTIFY",
                             devInfo.AtapiIdentify);

            AaruLogging.WriteLine(Decoders.ATA.Identify.Prettify(devInfo.AtapiIdentify));
        }

        if(devInfo.ScsiInquiry != null)
        {
            if(dev.Type != DeviceType.ATAPI) AaruLogging.WriteLine(UI.Title_SCSI_device);

            DataFile.WriteTo(MODULE_NAME,
                             settings.OutputPrefix,
                             "_scsi_inquiry.bin",
                             UI.Title_SCSI_INQUIRY,
                             devInfo.ScsiInquiryData);

            AaruLogging.WriteLine(Inquiry.Prettify(devInfo.ScsiInquiry));

            if(devInfo.ScsiEvpdPages != null)
            {
                foreach(KeyValuePair<byte, byte[]> page in devInfo.ScsiEvpdPages)
                {
                    switch(page.Key)
                    {
                        case >= 0x01 and <= 0x7F:
                            AaruLogging.WriteLine(Localization.Core.ASCII_Page_0_1,
                                                  page.Key,
                                                  Markup.Escape(EVPD.DecodeASCIIPage(page.Value)));

                            DataFile.WriteTo(MODULE_NAME, settings.OutputPrefix, page.Value);

                            break;
                        case 0x80:
                            string decoded = EVPD.DecodePage80(page.Value);

                            if(decoded != null)
                            {
                                AaruLogging.WriteLine(Localization.Core.Unit_Serial_Number_0,
                                                      Markup.Escape(EVPD.DecodePage80(page.Value)));
                            }

                            DataFile.WriteTo(MODULE_NAME,
                                             settings.OutputPrefix,
                                             $"_scsi_evpd_{page.Key:X2}h.bin",
                                             $"SCSI INQUIRY EVPD {page.Key:X2}h",
                                             page.Value);

                            break;
                        case 0x81:
                            AaruLogging.WriteLine(EVPD.PrettifyPage_81(page.Value));

                            DataFile.WriteTo(MODULE_NAME,
                                             settings.OutputPrefix,
                                             $"_scsi_evpd_{page.Key:X2}h.bin",
                                             $"SCSI INQUIRY EVPD {page.Key:X2}h",
                                             page.Value);

                            break;
                        case 0x82:
                            AaruLogging.WriteLine(Localization.Core.ASCII_implemented_operating_definitions_0,
                                                  EVPD.DecodePage82(page.Value));

                            DataFile.WriteTo(MODULE_NAME,
                                             settings.OutputPrefix,
                                             $"_scsi_evpd_{page.Key:X2}h.bin",
                                             $"SCSI INQUIRY EVPD {page.Key:X2}h",
                                             page.Value);

                            break;
                        case 0x83:
                            AaruLogging.WriteLine(EVPD.PrettifyPage_83(page.Value));

                            DataFile.WriteTo(MODULE_NAME,
                                             settings.OutputPrefix,
                                             $"_scsi_evpd_{page.Key:X2}h.bin",
                                             $"SCSI INQUIRY EVPD {page.Key:X2}h",
                                             page.Value);

                            break;
                        case 0x84:
                            AaruLogging.WriteLine(EVPD.PrettifyPage_84(page.Value));

                            DataFile.WriteTo(MODULE_NAME,
                                             settings.OutputPrefix,
                                             $"_scsi_evpd_{page.Key:X2}h.bin",
                                             $"SCSI INQUIRY EVPD {page.Key:X2}h",
                                             page.Value);

                            break;
                        case 0x85:
                            AaruLogging.WriteLine(EVPD.PrettifyPage_85(page.Value));

                            DataFile.WriteTo(MODULE_NAME,
                                             settings.OutputPrefix,
                                             $"_scsi_evpd_{page.Key:X2}h.bin",
                                             $"SCSI INQUIRY EVPD {page.Key:X2}h",
                                             page.Value);

                            break;
                        case 0x86:
                            AaruLogging.WriteLine(EVPD.PrettifyPage_86(page.Value));

                            DataFile.WriteTo(MODULE_NAME,
                                             settings.OutputPrefix,
                                             $"_scsi_evpd_{page.Key:X2}h.bin",
                                             $"SCSI INQUIRY EVPD {page.Key:X2}h",
                                             page.Value);

                            break;
                        case 0x89:
                            AaruLogging.WriteLine(EVPD.PrettifyPage_89(page.Value));

                            DataFile.WriteTo(MODULE_NAME,
                                             settings.OutputPrefix,
                                             $"_scsi_evpd_{page.Key:X2}h.bin",
                                             $"SCSI INQUIRY EVPD {page.Key:X2}h",
                                             page.Value);

                            break;
                        case 0xB0:
                            AaruLogging.WriteLine(EVPD.PrettifyPage_B0(page.Value));

                            DataFile.WriteTo(MODULE_NAME,
                                             settings.OutputPrefix,
                                             $"_scsi_evpd_{page.Key:X2}h.bin",
                                             $"SCSI INQUIRY EVPD {page.Key:X2}h",
                                             page.Value);

                            break;
                        case 0xB1:
                            AaruLogging.WriteLine(Localization.Core.Manufacturer_assigned_Serial_Number_0,
                                                  Markup.Escape(EVPD.DecodePageB1(page.Value)));

                            DataFile.WriteTo(MODULE_NAME,
                                             settings.OutputPrefix,
                                             $"_scsi_evpd_{page.Key:X2}h.bin",
                                             $"SCSI INQUIRY EVPD {page.Key:X2}h",
                                             page.Value);

                            break;
                        case 0xB2:
                            AaruLogging.WriteLine(Localization.Core.TapeAlert_Supported_Flags_Bitmap_0,
                                                  EVPD.DecodePageB2(page.Value));

                            DataFile.WriteTo(MODULE_NAME,
                                             settings.OutputPrefix,
                                             $"_scsi_evpd_{page.Key:X2}h.bin",
                                             $"SCSI INQUIRY EVPD {page.Key:X2}h",
                                             page.Value);

                            break;
                        case 0xB3:
                            AaruLogging.WriteLine(Localization.Core.Automation_Device_Serial_Number_0,
                                                  Markup.Escape(EVPD.DecodePageB3(page.Value)));

                            DataFile.WriteTo(MODULE_NAME,
                                             settings.OutputPrefix,
                                             $"_scsi_evpd_{page.Key:X2}h.bin",
                                             $"SCSI INQUIRY EVPD {page.Key:X2}h",
                                             page.Value);

                            break;
                        case 0xB4:
                            AaruLogging.WriteLine(Localization.Core.Data_Transfer_Device_Element_Address_0,
                                                  Markup.Escape(EVPD.DecodePageB4(page.Value)));

                            DataFile.WriteTo(MODULE_NAME,
                                             settings.OutputPrefix,
                                             $"_scsi_evpd_{page.Key:X2}h.bin",
                                             $"SCSI INQUIRY EVPD {page.Key:X2}h",
                                             page.Value);

                            break;
                        case 0xC0 when StringHandlers.CToString(devInfo.ScsiInquiry.Value.VendorIdentification)
                                                     .ToLowerInvariant()
                                                     .Trim() ==
                                       "quantum":
                            AaruLogging.WriteLine(EVPD.PrettifyPage_C0_Quantum(page.Value));

                            DataFile.WriteTo(MODULE_NAME,
                                             settings.OutputPrefix,
                                             $"_scsi_evpd_{page.Key:X2}h.bin",
                                             $"SCSI INQUIRY EVPD {page.Key:X2}h",
                                             page.Value);

                            break;
                        case 0xC0 when StringHandlers.CToString(devInfo.ScsiInquiry.Value.VendorIdentification)
                                                     .ToLowerInvariant()
                                                     .Trim() ==
                                       "seagate":
                            AaruLogging.WriteLine(EVPD.PrettifyPage_C0_Seagate(page.Value));

                            DataFile.WriteTo(MODULE_NAME,
                                             settings.OutputPrefix,
                                             $"_scsi_evpd_{page.Key:X2}h.bin",
                                             $"SCSI INQUIRY EVPD {page.Key:X2}h",
                                             page.Value);

                            break;
                        case 0xC0 when StringHandlers.CToString(devInfo.ScsiInquiry.Value.VendorIdentification)
                                                     .ToLowerInvariant()
                                                     .Trim() ==
                                       "ibm":
                            AaruLogging.WriteLine(EVPD.PrettifyPage_C0_IBM(page.Value));

                            DataFile.WriteTo(MODULE_NAME,
                                             settings.OutputPrefix,
                                             $"_scsi_evpd_{page.Key:X2}h.bin",
                                             $"SCSI INQUIRY EVPD {page.Key:X2}h",
                                             page.Value);

                            break;
                        case 0xC1 when StringHandlers.CToString(devInfo.ScsiInquiry.Value.VendorIdentification)
                                                     .ToLowerInvariant()
                                                     .Trim() ==
                                       "ibm":
                            AaruLogging.WriteLine(EVPD.PrettifyPage_C1_IBM(page.Value));

                            DataFile.WriteTo(MODULE_NAME,
                                             settings.OutputPrefix,
                                             $"_scsi_evpd_{page.Key:X2}h.bin",
                                             $"SCSI INQUIRY EVPD {page.Key:X2}h",
                                             page.Value);

                            break;
                        case 0xC0 or 0xC1
                            when StringHandlers.CToString(devInfo.ScsiInquiry.Value.VendorIdentification)
                                               .ToLowerInvariant()
                                               .Trim() ==
                                 "certance":
                            AaruLogging.WriteLine(EVPD.PrettifyPage_C0_C1_Certance(page.Value));

                            DataFile.WriteTo(MODULE_NAME,
                                             settings.OutputPrefix,
                                             $"_scsi_evpd_{page.Key:X2}h.bin",
                                             $"SCSI INQUIRY EVPD {page.Key:X2}h",
                                             page.Value);

                            break;
                        case 0xC2 or 0xC3 or 0xC4 or 0xC5 or 0xC6
                            when StringHandlers.CToString(devInfo.ScsiInquiry.Value.VendorIdentification)
                                               .ToLowerInvariant()
                                               .Trim() ==
                                 "certance":
                            AaruLogging.WriteLine(EVPD.PrettifyPage_C2_C3_C4_C5_C6_Certance(page.Value));

                            DataFile.WriteTo(MODULE_NAME,
                                             settings.OutputPrefix,
                                             $"_scsi_evpd_{page.Key:X2}h.bin",
                                             $"SCSI INQUIRY EVPD {page.Key:X2}h",
                                             page.Value);

                            break;
                        case 0xC0 or 0xC1 or 0xC2 or 0xC3 or 0xC4 or 0xC5
                            when StringHandlers.CToString(devInfo.ScsiInquiry.Value.VendorIdentification)
                                               .ToLowerInvariant()
                                               .Trim() ==
                                 "hp":
                            AaruLogging.WriteLine(EVPD.PrettifyPage_C0_to_C5_HP(page.Value));

                            DataFile.WriteTo(MODULE_NAME,
                                             settings.OutputPrefix,
                                             $"_scsi_evpd_{page.Key:X2}h.bin",
                                             $"SCSI INQUIRY EVPD {page.Key:X2}h",
                                             page.Value);

                            break;
                        case 0xDF when StringHandlers.CToString(devInfo.ScsiInquiry.Value.VendorIdentification)
                                                     .ToLowerInvariant()
                                                     .Trim() ==
                                       "certance":
                            AaruLogging.WriteLine(EVPD.PrettifyPage_DF_Certance(page.Value));

                            DataFile.WriteTo(MODULE_NAME,
                                             settings.OutputPrefix,
                                             $"_scsi_evpd_{page.Key:X2}h.bin",
                                             $"SCSI INQUIRY EVPD {page.Key:X2}h",
                                             page.Value);

                            break;
                        default:
                        {
                            if(page.Key == 0x00) continue;

                            AaruLogging.Debug(MODULE_NAME, Localization.Core.Found_undecoded_SCSI_VPD_page_0, page.Key);

                            DataFile.WriteTo(MODULE_NAME,
                                             settings.OutputPrefix,
                                             $"_scsi_evpd_{page.Key:X2}h.bin",
                                             $"SCSI INQUIRY EVPD {page.Key:X2}h",
                                             page.Value);

                            break;
                        }
                    }
                }
            }

            if(devInfo.ScsiModeSense6 != null)
            {
                DataFile.WriteTo(MODULE_NAME,
                                 settings.OutputPrefix,
                                 "_scsi_modesense6.bin",
                                 "SCSI MODE SENSE",
                                 devInfo.ScsiModeSense6);
            }

            if(devInfo.ScsiModeSense10 != null)
            {
                DataFile.WriteTo(MODULE_NAME,
                                 settings.OutputPrefix,
                                 "_scsi_modesense10.bin",
                                 "SCSI MODE SENSE",
                                 devInfo.ScsiModeSense10);
            }

            if(devInfo.ScsiMode.HasValue)
            {
                PrintScsiModePages.Print(devInfo.ScsiMode.Value,
                                         (PeripheralDeviceTypes)devInfo.ScsiInquiry.Value.PeripheralDeviceType,
                                         devInfo.ScsiInquiry.Value.VendorIdentification);
            }

            if(devInfo.MmcConfiguration != null)
            {
                DataFile.WriteTo(MODULE_NAME,
                                 settings.OutputPrefix,
                                 "_mmc_getconfiguration.bin",
                                 "MMC GET CONFIGURATION",
                                 devInfo.MmcConfiguration);

                Features.SeparatedFeatures ftr = Features.Separate(devInfo.MmcConfiguration);

                AaruLogging.Debug(MODULE_NAME, Localization.Core.GET_CONFIGURATION_length_is_0, ftr.DataLength);

                AaruLogging.Debug(MODULE_NAME,
                                  Localization.Core.GET_CONFIGURATION_current_profile_is_0,
                                  ftr.CurrentProfile);

                if(ftr.Descriptors != null)
                {
                    AaruLogging.WriteLine($"[bold]{UI.Title_SCSI_MMC_GET_CONFIGURATION_Features}[/]");

                    foreach(Features.FeatureDescriptor desc in ftr.Descriptors)
                    {
                        AaruLogging.Debug(MODULE_NAME, Localization.Core.Feature_0, desc.Code);

                        switch(desc.Code)
                        {
                            case 0x0000:
                                AaruLogging.WriteLine(Features.Prettify_0000(desc.Data));

                                break;
                            case 0x0001:
                                AaruLogging.WriteLine(Features.Prettify_0001(desc.Data));

                                break;
                            case 0x0002:
                                AaruLogging.WriteLine(Features.Prettify_0002(desc.Data));

                                break;
                            case 0x0003:
                                AaruLogging.WriteLine(Features.Prettify_0003(desc.Data));

                                break;
                            case 0x0004:
                                AaruLogging.WriteLine(Features.Prettify_0004(desc.Data));

                                break;
                            case 0x0010:
                                AaruLogging.WriteLine(Features.Prettify_0010(desc.Data));

                                break;
                            case 0x001D:
                                AaruLogging.WriteLine(Features.Prettify_001D(desc.Data));

                                break;
                            case 0x001E:
                                AaruLogging.WriteLine(Features.Prettify_001E(desc.Data));

                                break;
                            case 0x001F:
                                AaruLogging.WriteLine(Features.Prettify_001F(desc.Data));

                                break;
                            case 0x0020:
                                AaruLogging.WriteLine(Features.Prettify_0020(desc.Data));

                                break;
                            case 0x0021:
                                AaruLogging.WriteLine(Features.Prettify_0021(desc.Data));

                                break;
                            case 0x0022:
                                AaruLogging.WriteLine(Features.Prettify_0022(desc.Data));

                                break;
                            case 0x0023:
                                AaruLogging.WriteLine(Features.Prettify_0023(desc.Data));

                                break;
                            case 0x0024:
                                AaruLogging.WriteLine(Features.Prettify_0024(desc.Data));

                                break;
                            case 0x0025:
                                AaruLogging.WriteLine(Features.Prettify_0025(desc.Data));

                                break;
                            case 0x0026:
                                AaruLogging.WriteLine(Features.Prettify_0026(desc.Data));

                                break;
                            case 0x0027:
                                AaruLogging.WriteLine(Features.Prettify_0027(desc.Data));

                                break;
                            case 0x0028:
                                AaruLogging.WriteLine(Features.Prettify_0028(desc.Data));

                                break;
                            case 0x0029:
                                AaruLogging.WriteLine(Features.Prettify_0029(desc.Data));

                                break;
                            case 0x002A:
                                AaruLogging.WriteLine(Features.Prettify_002A(desc.Data));

                                break;
                            case 0x002B:
                                AaruLogging.WriteLine(Features.Prettify_002B(desc.Data));

                                break;
                            case 0x002C:
                                AaruLogging.WriteLine(Features.Prettify_002C(desc.Data));

                                break;
                            case 0x002D:
                                AaruLogging.WriteLine(Features.Prettify_002D(desc.Data));

                                break;
                            case 0x002E:
                                AaruLogging.WriteLine(Features.Prettify_002E(desc.Data));

                                break;
                            case 0x002F:
                                AaruLogging.WriteLine(Features.Prettify_002F(desc.Data));

                                break;
                            case 0x0030:
                                AaruLogging.WriteLine(Features.Prettify_0030(desc.Data));

                                break;
                            case 0x0031:
                                AaruLogging.WriteLine(Features.Prettify_0031(desc.Data));

                                break;
                            case 0x0032:
                                AaruLogging.WriteLine(Features.Prettify_0032(desc.Data));

                                break;
                            case 0x0033:
                                AaruLogging.WriteLine(Features.Prettify_0033(desc.Data));

                                break;
                            case 0x0035:
                                AaruLogging.WriteLine(Features.Prettify_0035(desc.Data));

                                break;
                            case 0x0037:
                                AaruLogging.WriteLine(Features.Prettify_0037(desc.Data));

                                break;
                            case 0x0038:
                                AaruLogging.WriteLine(Features.Prettify_0038(desc.Data));

                                break;
                            case 0x003A:
                                AaruLogging.WriteLine(Features.Prettify_003A(desc.Data));

                                break;
                            case 0x003B:
                                AaruLogging.WriteLine(Features.Prettify_003B(desc.Data));

                                break;
                            case 0x0040:
                                AaruLogging.WriteLine(Features.Prettify_0040(desc.Data));

                                break;
                            case 0x0041:
                                AaruLogging.WriteLine(Features.Prettify_0041(desc.Data));

                                break;
                            case 0x0042:
                                AaruLogging.WriteLine(Features.Prettify_0042(desc.Data));

                                break;
                            case 0x0050:
                                AaruLogging.WriteLine(Features.Prettify_0050(desc.Data));

                                break;
                            case 0x0051:
                                AaruLogging.WriteLine(Features.Prettify_0051(desc.Data));

                                break;
                            case 0x0080:
                                AaruLogging.WriteLine(Features.Prettify_0080(desc.Data));

                                break;
                            case 0x0100:
                                AaruLogging.WriteLine(Features.Prettify_0100(desc.Data));

                                break;
                            case 0x0101:
                                AaruLogging.WriteLine(Features.Prettify_0101(desc.Data));

                                break;
                            case 0x0102:
                                AaruLogging.WriteLine(Features.Prettify_0102(desc.Data));

                                break;
                            case 0x0103:
                                AaruLogging.WriteLine(Features.Prettify_0103(desc.Data));

                                break;
                            case 0x0104:
                                AaruLogging.WriteLine(Features.Prettify_0104(desc.Data));

                                break;
                            case 0x0105:
                                AaruLogging.WriteLine(Features.Prettify_0105(desc.Data));

                                break;
                            case 0x0106:
                                AaruLogging.WriteLine(Features.Prettify_0106(desc.Data));

                                break;
                            case 0x0107:
                                AaruLogging.WriteLine(Features.Prettify_0107(desc.Data));

                                break;
                            case 0x0108:
                                AaruLogging.WriteLine(Features.Prettify_0108(desc.Data));

                                break;
                            case 0x0109:
                                AaruLogging.WriteLine(Features.Prettify_0109(desc.Data));

                                break;
                            case 0x010A:
                                AaruLogging.WriteLine(Features.Prettify_010A(desc.Data));

                                break;
                            case 0x010B:
                                AaruLogging.WriteLine(Features.Prettify_010B(desc.Data));

                                break;
                            case 0x010C:
                                AaruLogging.WriteLine(Features.Prettify_010C(desc.Data));

                                break;
                            case 0x010D:
                                AaruLogging.WriteLine(Features.Prettify_010D(desc.Data));

                                break;
                            case 0x010E:
                                AaruLogging.WriteLine(Features.Prettify_010E(desc.Data));

                                break;
                            case 0x0110:
                                AaruLogging.WriteLine(Features.Prettify_0110(desc.Data));

                                break;
                            case 0x0113:
                                AaruLogging.WriteLine(Features.Prettify_0113(desc.Data));

                                break;
                            case 0x0142:
                                AaruLogging.WriteLine(Features.Prettify_0142(desc.Data));

                                break;
                            default:
                                AaruLogging.WriteLine(Localization.Core.Found_unknown_feature_code_0, desc.Code);

                                break;
                        }
                    }
                }
                else
                    AaruLogging.Debug(MODULE_NAME, Localization.Core.GET_CONFIGURATION_returned_no_feature_descriptors);
            }

            if(devInfo.RPC != null) AaruLogging.WriteLine(CSS_CPRM.PrettifyRegionalPlaybackControlState(devInfo.RPC));

            if(devInfo.PlextorFeatures?.Eeprom != null)
            {
                DataFile.WriteTo(MODULE_NAME,
                                 settings.OutputPrefix,
                                 "_plextor_eeprom.bin",
                                 "PLEXTOR READ EEPROM",
                                 devInfo.PlextorFeatures.Eeprom);

                AaruLogging.WriteLine(Localization.Core.Drive_has_loaded_a_total_of_0_discs,
                                      devInfo.PlextorFeatures.Discs);

                AaruLogging.WriteLine(Localization.Core.Drive_has_spent_0_reading_CDs,
                                      devInfo.PlextorFeatures.CdReadTime.Seconds().Humanize(minUnit: TimeUnit.Second));

                AaruLogging.WriteLine(Localization.Core.Drive_has_spent_0_writing_CDs,
                                      devInfo.PlextorFeatures.CdWriteTime.Seconds().Humanize(minUnit: TimeUnit.Second));

                if(devInfo.PlextorFeatures.IsDvd)
                {
                    AaruLogging.WriteLine(Localization.Core.Drive_has_spent_0_reading_DVDs,
                                          devInfo.PlextorFeatures.DvdReadTime.Seconds()
                                                 .Humanize(minUnit: TimeUnit.Second));

                    AaruLogging.WriteLine(Localization.Core.Drive_has_spent_0_writing_DVDs,
                                          devInfo.PlextorFeatures.DvdWriteTime.Seconds()
                                                 .Humanize(minUnit: TimeUnit.Second));
                }
            }

            if(devInfo.PlextorFeatures?.PoweRec == true)
            {
                if(devInfo.PlextorFeatures.PoweRecEnabled)
                {
                    if(devInfo.PlextorFeatures.PoweRecRecommendedSpeed > 0)
                    {
                        AaruLogging.WriteLine(Localization.Core.Drive_supports_PoweRec_is_enabled_and_recommends_0,
                                              devInfo.PlextorFeatures.PoweRecRecommendedSpeed);
                    }
                    else
                    {
                        AaruLogging
                           .WriteLine($"[slateblue1]{Localization.Core.Drive_supports_PoweRec_and_has_it_enabled}[/]");
                    }

                    if(devInfo.PlextorFeatures.PoweRecSelected > 0)
                    {
                        AaruLogging.WriteLine(Localization.Core
                                                          .Selected_PoweRec_speed_for_currently_inserted_media_is_0_1,
                                              devInfo.PlextorFeatures.PoweRecSelected,
                                              devInfo.PlextorFeatures.PoweRecSelected / 177);
                    }

                    if(devInfo.PlextorFeatures.PoweRecMax > 0)
                    {
                        AaruLogging.WriteLine(Localization.Core
                                                          .Maximum_PoweRec_speed_for_currently_inserted_media_is_0_1,
                                              devInfo.PlextorFeatures.PoweRecMax,
                                              devInfo.PlextorFeatures.PoweRecMax / 177);
                    }

                    if(devInfo.PlextorFeatures.PoweRecLast > 0)
                    {
                        AaruLogging.WriteLine(Localization.Core.Last_used_PoweRec_was_0_1,
                                              devInfo.PlextorFeatures.PoweRecLast,
                                              devInfo.PlextorFeatures.PoweRecLast / 177);
                    }
                }
                else
                    AaruLogging.WriteLine(Localization.Core.Drive_supports_PoweRec_and_has_it_disabled);
            }

            if(devInfo.PlextorFeatures?.SilentMode == true)
            {
                AaruLogging.WriteLine(Localization.Core.Drive_supports_Plextor_SilentMode);

                if(devInfo.PlextorFeatures.SilentModeEnabled)
                {
                    AaruLogging.WriteLine(Localization.Core.Plextor_SilentMode_is_enabled);

                    AaruLogging.WriteLine("\t" +
                                          (devInfo.PlextorFeatures.AccessTimeLimit == 2
                                               ? Localization.Core.Access_time_is_slow
                                               : Localization.Core.Access_time_is_fast));

                    if(devInfo.PlextorFeatures.CdReadSpeedLimit > 0)
                    {
                        AaruLogging.WriteLine("\t" + Localization.Core.CD_read_speed_limited_to_0,
                                              devInfo.PlextorFeatures.CdReadSpeedLimit);
                    }

                    if(devInfo.PlextorFeatures.DvdReadSpeedLimit > 0 && devInfo.PlextorFeatures.IsDvd)
                    {
                        AaruLogging.WriteLine("\t" + Localization.Core.DVD_read_speed_limited_to_0,
                                              devInfo.PlextorFeatures.DvdReadSpeedLimit);
                    }

                    if(devInfo.PlextorFeatures.CdWriteSpeedLimit > 0)
                    {
                        AaruLogging.WriteLine("\t" + Localization.Core.CD_write_speed_limited_to_0,
                                              devInfo.PlextorFeatures.CdWriteSpeedLimit);
                    }
                }
            }

            if(devInfo.PlextorFeatures?.GigaRec == true)
                AaruLogging.WriteLine(Localization.Core.Drive_supports_Plextor_GigaRec);

            if(devInfo.PlextorFeatures?.SecuRec == true)
                AaruLogging.WriteLine(Localization.Core.Drive_supports_Plextor_SecuRec);

            if(devInfo.PlextorFeatures?.SpeedRead == true)
            {
                AaruLogging.WriteLine(devInfo.PlextorFeatures.SpeedReadEnabled
                                          ? Localization.Core.Drive_supports_Plextor_SpeedRead_and_has_it_enabled
                                          : Localization.Core.Drive_supports_Plextor_SpeedRead);
            }

            if(devInfo.PlextorFeatures?.Hiding == true)
            {
                AaruLogging.WriteLine(Localization.Core.Drive_supports_hiding_CDRs_and_forcing_single_session);

                if(devInfo.PlextorFeatures.HidesRecordables)
                    AaruLogging.WriteLine(Localization.Core.Drive_currently_hides_CDRs);

                if(devInfo.PlextorFeatures.HidesSessions)
                    AaruLogging.WriteLine(Localization.Core.Drive_currently_forces_single_session);
            }

            if(devInfo.PlextorFeatures?.VariRec == true)
                AaruLogging.WriteLine(Localization.Core.Drive_supports_Plextor_VariRec);

            if(devInfo.PlextorFeatures?.IsDvd == true)
            {
                if(devInfo.PlextorFeatures.VariRecDvd)
                    AaruLogging.WriteLine(Localization.Core.Drive_supports_Plextor_VariRec_for_DVDs);

                if(devInfo.PlextorFeatures.BitSetting)
                    AaruLogging.WriteLine(Localization.Core.Drive_supports_bitsetting_DVD_R_book_type);

                if(devInfo.PlextorFeatures.BitSettingDl)
                    AaruLogging.WriteLine(Localization.Core.Drive_supports_bitsetting_DVD_R_DL_book_type);

                if(devInfo.PlextorFeatures.DvdPlusWriteTest)
                    AaruLogging.WriteLine(Localization.Core.Drive_supports_test_writing_DVD_Plus);
            }

            if(devInfo.ScsiInquiry.Value.KreonPresent)
            {
                AaruLogging.WriteLine(UI.Title_Drive_has_kreon_firmware);

                if(devInfo.KreonFeatures.HasFlag(KreonFeatures.ChallengeResponse))
                    AaruLogging.WriteLine($"\t{Localization.Core.Can_do_challenge_response_with_Xbox_discs}");

                if(devInfo.KreonFeatures.HasFlag(KreonFeatures.DecryptSs))
                    AaruLogging.WriteLine($"\t{Localization.Core.Can_read_and_decrypt_SS_from_Xbox_discs}");

                if(devInfo.KreonFeatures.HasFlag(KreonFeatures.XtremeUnlock))
                    AaruLogging.WriteLine($"\t{Localization.Core.Can_set_xtreme_unlock_state_with_Xbox_discs}");

                if(devInfo.KreonFeatures.HasFlag(KreonFeatures.WxripperUnlock))
                    AaruLogging.WriteLine($"\t{Localization.Core.Can_set_wxripper_unlock_state_with_Xbox_discs}");

                if(devInfo.KreonFeatures.HasFlag(KreonFeatures.ChallengeResponse360))
                    AaruLogging.WriteLine($"\t{Localization.Core.Can_do_challenge_response_with_Xbox_360_discs}");

                if(devInfo.KreonFeatures.HasFlag(KreonFeatures.DecryptSs360))
                    AaruLogging.WriteLine($"\t{Localization.Core.Can_read_and_decrypt_SS_from_Xbox_360_discs}");

                if(devInfo.KreonFeatures.HasFlag(KreonFeatures.XtremeUnlock360))
                    AaruLogging.WriteLine($"\t{Localization.Core.Can_set_xtreme_unlock_state_with_Xbox_360_discs}");

                if(devInfo.KreonFeatures.HasFlag(KreonFeatures.WxripperUnlock360))
                    AaruLogging.WriteLine($"\t{Localization.Core.Can_set_wxripper_unlock_state_with_Xbox_360_discs}");

                if(devInfo.KreonFeatures.HasFlag(KreonFeatures.Lock))
                    AaruLogging.WriteLine($"\t{Localization.Core.Can_set_Kreon_locked_state}");

                if(devInfo.KreonFeatures.HasFlag(KreonFeatures.ErrorSkipping))
                    AaruLogging.WriteLine($"\t{Localization.Core.Kreon_Can_skip_read_errors}");
            }

            if(devInfo.BlockLimits != null)
            {
                DataFile.WriteTo(MODULE_NAME,
                                 settings.OutputPrefix,
                                 "_ssc_readblocklimits.bin",
                                 "SSC READ BLOCK LIMITS",
                                 devInfo.BlockLimits);

                AaruLogging.WriteLine(Localization.Core.Block_limits_for_device);
                AaruLogging.WriteLine(BlockLimits.Prettify(devInfo.BlockLimits));
            }

            if(devInfo.DensitySupport != null)
            {
                DataFile.WriteTo(MODULE_NAME,
                                 settings.OutputPrefix,
                                 "_ssc_reportdensitysupport.bin",
                                 "SSC REPORT DENSITY SUPPORT",
                                 devInfo.DensitySupport);

                if(devInfo.DensitySupportHeader.HasValue)
                {
                    AaruLogging.WriteLine(UI.Densities_supported_by_device);
                    AaruLogging.WriteLine(DensitySupport.PrettifyDensity(devInfo.DensitySupportHeader));
                }
            }

            if(devInfo.MediumDensitySupport != null)
            {
                DataFile.WriteTo(MODULE_NAME,
                                 settings.OutputPrefix,
                                 "_ssc_reportdensitysupport_medium.bin",
                                 "SSC REPORT DENSITY SUPPORT (MEDIUM)",
                                 devInfo.MediumDensitySupport);

                if(devInfo.MediaTypeSupportHeader.HasValue)
                {
                    AaruLogging.WriteLine(UI.Medium_types_supported_by_device);
                    AaruLogging.WriteLine(DensitySupport.PrettifyMediumType(devInfo.MediaTypeSupportHeader));
                }

                AaruLogging.WriteLine(DensitySupport.PrettifyMediumType(devInfo.MediumDensitySupport));
            }
        }

        switch(dev.Type)
        {
            case DeviceType.MMC:
            {
                var noInfo = true;

                if(devInfo.CID != null)
                {
                    noInfo = false;
                    DataFile.WriteTo(MODULE_NAME, settings.OutputPrefix, "_mmc_cid.bin", "MMC CID", devInfo.CID);
                    AaruLogging.WriteLine(Decoders.MMC.Decoders.PrettifyCID(devInfo.CID));
                }

                if(devInfo.CSD != null)
                {
                    noInfo = false;
                    DataFile.WriteTo(MODULE_NAME, settings.OutputPrefix, "_mmc_csd.bin", "MMC CSD", devInfo.CSD);
                    AaruLogging.WriteLine(Decoders.MMC.Decoders.PrettifyCSD(devInfo.CSD));
                }

                if(devInfo.OCR != null)
                {
                    noInfo = false;
                    DataFile.WriteTo(MODULE_NAME, settings.OutputPrefix, "_mmc_ocr.bin", "MMC OCR", devInfo.OCR);
                    AaruLogging.WriteLine(Decoders.MMC.Decoders.PrettifyOCR(devInfo.OCR));
                }

                if(devInfo.ExtendedCSD != null)
                {
                    noInfo = false;

                    DataFile.WriteTo(MODULE_NAME,
                                     settings.OutputPrefix,
                                     "_mmc_ecsd.bin",
                                     "MMC Extended CSD",
                                     devInfo.ExtendedCSD);

                    AaruLogging.WriteLine(Decoders.MMC.Decoders.PrettifyExtendedCSD(devInfo.ExtendedCSD));
                }

                if(noInfo) AaruLogging.Error(UI.Could_not_get_any_kind_of_information_from_the_device);
            }

                break;
            case DeviceType.SecureDigital:
            {
                var noInfo = true;

                if(devInfo.CID != null)
                {
                    noInfo = false;

                    DataFile.WriteTo(MODULE_NAME,
                                     settings.OutputPrefix,
                                     "_sd_cid.bin",
                                     "SecureDigital CID",
                                     devInfo.CID);

                    AaruLogging.WriteLine(Decoders.SecureDigital.Decoders.PrettifyCID(devInfo.CID));
                }

                if(devInfo.CSD != null)
                {
                    noInfo = false;

                    DataFile.WriteTo(MODULE_NAME,
                                     settings.OutputPrefix,
                                     "_sd_csd.bin",
                                     "SecureDigital CSD",
                                     devInfo.CSD);

                    AaruLogging.WriteLine(Decoders.SecureDigital.Decoders.PrettifyCSD(devInfo.CSD));
                }

                if(devInfo.OCR != null)
                {
                    noInfo = false;

                    DataFile.WriteTo(MODULE_NAME,
                                     settings.OutputPrefix,
                                     "_sd_ocr.bin",
                                     "SecureDigital OCR",
                                     devInfo.OCR);

                    AaruLogging.WriteLine(Decoders.SecureDigital.Decoders.PrettifyOCR(devInfo.OCR));
                }

                if(devInfo.SCR != null)
                {
                    noInfo = false;

                    DataFile.WriteTo(MODULE_NAME,
                                     settings.OutputPrefix,
                                     "_sd_scr.bin",
                                     "SecureDigital SCR",
                                     devInfo.SCR);

                    AaruLogging.WriteLine(Decoders.SecureDigital.Decoders.PrettifySCR(devInfo.SCR));
                }

                if(noInfo) AaruLogging.Error(UI.Could_not_get_any_kind_of_information_from_the_device);
            }

                break;
        }

        dev.Close();

        if(dev.IsConnectionLost) return (int)ErrorNumber.InOutError;

        AaruLogging.WriteLine();

        // Open main database
        var ctx = AaruContext.Create(Aaru.Settings.Settings.MainDbPath);

        // Search for device in main database
        Aaru.Database.Models.Device dbDev =
            ctx.Devices.FirstOrDefault(d => d.Manufacturer == dev.Manufacturer &&
                                            d.Model        == dev.Model        &&
                                            d.Revision     == dev.FirmwareRevision);

        if(dbDev is null)
            AaruLogging.WriteLine(Localization.Core.Device_not_in_database);
        else
        {
            AaruLogging.WriteLine(string.Format(Localization.Core.Device_in_database_since_0,
                                                $"{dbDev.LastSynchronized:d}"));

            if(dbDev.OptimalMultipleSectorsRead > 0)
            {
                AaruLogging.WriteLine(string.Format(UI.Optimal_multiple_read_is_0_sectors,
                                                    dbDev.OptimalMultipleSectorsRead));
            }
        }

        if(dev.ScsiType != PeripheralDeviceTypes.MultiMediaDevice) return (int)ErrorNumber.NoError;

        // Search for read offset in main database
        CdOffset cdOffset =
            ctx.CdOffsets.FirstOrDefault(d => (d.Manufacturer == dev.Manufacturer ||
                                               d.Manufacturer == dev.Manufacturer.Replace('/', '-')) &&
                                              (d.Model == dev.Model || d.Model == dev.Model.Replace('/', '-')));

        AaruLogging.WriteLine(cdOffset is null
                                  ? UI.CD_reading_offset_not_found_in_database
                                  : string.Format(UI.CD_reading_offset_is_0_samples_1_bytes,
                                                  cdOffset.Offset,
                                                  cdOffset.Offset * 4));

        return (int)ErrorNumber.NoError;
    }

    /// <summary>
    ///     Information of a KryoFlux board: Ma'at is loaded first if the board is in its boot ROM, and the board is given
    ///     back to its boot ROM at the end
    /// </summary>
    static int KryoFluxInfo(Board board)
    {
        ErrorNumber errno = KryoFluxBoardOpener.Open(board, ConsoleBoardUser.Instance, out board, out Connection connection);

        if(errno != ErrorNumber.NoError) return (int)errno;

        using(connection)
        {
            errno = connection.GetFirmwareInfo(out FirmwareInfo firmware);

            if(errno != ErrorNumber.NoError)
            {
                AaruLogging.Error(string.Format(UI.Could_not_open_device_error_0, Error.Print(errno)));

                return (int)ErrorNumber.CannotOpenDevice;
            }

            bool maat = connection.GetMaatExtensions(out MaatExtensions extensions);

            Table table = new()
            {
                Title = new TableTitle(UI.Title_KryoFlux_board)
            };

            table.HideHeaders();
            table.AddColumn("");
            table.AddColumn("");
            table.Columns[0].RightAligned();
            table.Border(TableBorder.Rounded);

            table.AddRow(UI.Title_Path, Markup.Escape(board.Path));
            table.AddRow(UI.Title_USB_port, Markup.Escape(board.UsbPort));
            table.AddRow(UI.Title_Serial_number, Markup.Escape(board.Serial));
            table.AddRow(UI.Title_Firmware, Markup.Escape($"{(maat ? "Ma'at" : "Greaseweazle")} {firmware.Major}.{firmware.Minor}"));
            table.AddRow(UI.Title_Greaseweazle_model, $"{firmware.HardwareModel}.{firmware.HardwareSubmodel}");
            table.AddRow(UI.Title_Sample_clock, $"{firmware.SampleFrequency / 1e6:F6} MHz");
            table.AddRow(UI.Title_Flux_buffer, $"{firmware.UsbBufferKb} KiB");

            if(maat)
            {
                string widths = string.Join(", ",
                                            Enumerable.Range(0, 8).Where(w => (extensions.PackedWidths >> w & 1) != 0));

                table.AddRow(UI.Title_Packed_flux_encoding,
                             (extensions.Features & 1) != 0
                                 ? string.Format(UI.Code_widths_0, widths)
                                 : UI.Not_supported);
            }

            AnsiConsole.Write(table);

            ShowDrives(connection, firmware.SampleFrequency);

            // The board is left as it is found when plugged in, for other software and the next session
            if(maat) Maat.Release(connection);
        }

        return (int)ErrorNumber.NoError;
    }

    /// <summary>
    ///     Shows the drives a board has on each select line of a PC cable, and what they hold: nothing is written, and
    ///     every drive is left stopped
    /// </summary>
    static void ShowDrives(IFloppyBoard connection, uint sampleFrequency)
    {
        DriveProbe[] drives = [];

        Core.Spectre.ProgressSingleSpinner(ctx =>
        {
            ctx.AddTask(UI.Looking_for_drives_on_board_WithMarkup).IsIndeterminate();
            drives = Drives.Probe(connection, sampleFrequency);
        });

        Table drivesTable = new()
        {
            Title = new TableTitle(UI.Title_Drives)
        };

        drivesTable.AddColumn(UI.Title_Drive);
        drivesTable.AddColumn("");
        drivesTable.AddColumn(UI.Title_Rotation);
        drivesTable.AddColumn(UI.Title_Disk);
        drivesTable.Border(TableBorder.Rounded);

        foreach(DriveProbe drive in drives)
        {
            drivesTable.AddRow(drive.Unit.ToString(),
                               drive.Answers ? UI.Drive_found : UI.No_drive,
                               !drive.Answers
                                   ? ""
                                   : drive.Rpm is {} rpm
                                       ? string.Format(UI.Rpm_0, rpm)
                                       : drive.RevolutionTooLong
                                           ? UI.Revolution_too_long_for_board
                                           : UI.No_index_pulses_no_disk,
                               drive.WriteProtected switch
                               {
                                   true  => UI.Write_protected,
                                   false => UI.Writable,
                                   _     => ""
                               });
        }

        AnsiConsole.Write(drivesTable);

        if(drives.Any(static d => d.Overflowed))
            AaruLogging.Error(UI.Flux_overflowed_try_another_USB_port_WithMarkup);
    }

    /// <summary>
    ///     Information of a Greaseweazle board, and the drives it has. A board in its bootloader, or with firmware too
    ///     old, is only described; it is left as it is found.
    /// </summary>
    static int GreaseweazleInfo(GreaseweazleBoard board)
    {
        ErrorNumber errno = GreaseweazleBoardOpener.Open(board, ConsoleBoardUser.Instance, out Connection connection,
                                                     out FirmwareInfo firmware);

        if(errno != ErrorNumber.NoError) return (int)errno;

        using(connection)
        {
            Table table = new()
            {
                Title = new TableTitle(UI.Title_Greaseweazle_board)
            };

            table.HideHeaders();
            table.AddColumn("");
            table.AddColumn("");
            table.Columns[0].RightAligned();
            table.Border(TableBorder.Rounded);

            string model = Models.Name(firmware.HardwareModel, firmware.HardwareSubmodel) ??
                           string.Format(UI.Unknown_number_0, $"{firmware.HardwareModel}.{firmware.HardwareSubmodel}");

            string version = $"{firmware.Major}.{firmware.Minor}";

            string mcu = Models.Microcontroller(firmware) ?? string.Format(UI.Unknown_number_0, firmware.McuId);

            table.AddRow(UI.Title_Path,               Markup.Escape(board.Path));
            table.AddRow(UI.Title_USB_port,           Markup.Escape(board.UsbPort));
            table.AddRow(UI.Title_Serial_number,      Markup.Escape(board.Serial));
            table.AddRow(UI.Title_Greaseweazle_model, Markup.Escape(model));

            table.AddRow(UI.Title_Firmware,
                         Markup.Escape(firmware.IsMainFirmware != 0
                                           ? version
                                           : string.Format(UI.Firmware_0_bootloader, version)));

            table.AddRow(UI.Title_USB_speed,
                         Markup.Escape(firmware.UsbSpeed switch
                                       {
                                           0 => UI.Usb_full_speed,
                                           1 => UI.Usb_high_speed,
                                           _ => string.Format(UI.Unknown_number_0, firmware.UsbSpeed)
                                       }));

            table.AddRow(UI.Title_Microcontroller,
                         Markup.Escape(string.Format(UI.Microcontroller_0_at_1_MHz_2_KiB_of_SRAM, mcu,
                                                     firmware.McuMhz, firmware.McuSramKb)));

            // The bootloader sends no sample clock: its place holds whether the update jumper is fitted
            if(firmware.IsMainFirmware != 0)
                table.AddRow(UI.Title_Sample_clock, $"{firmware.SampleFrequency / 1e6:F6} MHz");

            table.AddRow(UI.Title_Flux_buffer, $"{firmware.UsbBufferKb} KiB");
            table.AddRow(UI.Title_Floppy_bus,  Markup.Escape(UI.Floppy_bus_IBM_PC_drives_0_and_1));
            table.AddRow(UI.Title_Packed_flux_encoding, UI.Not_supported);

            AnsiConsole.Write(table);

            if(!GreaseweazleBoardOpener.IsUsable(firmware, ConsoleBoardUser.Instance)) return (int)ErrorNumber.NotSupported;

            ShowDrives(connection, firmware.SampleFrequency);
        }

        // The board is left in its main firmware: sending it to its bootloader would leave it updating, not idle
        return (int)ErrorNumber.NoError;
    }

    /// <summary>
    ///     Information of a SuperCard Pro, and the drives it has. Nothing is written, and the board is left as it is
    ///     found.
    /// </summary>
    static int SuperCardProInfo(SuperCardProBoard board)
    {
        ErrorNumber errno = SuperCardProBoardOpener.Open(board, ConsoleBoardUser.Instance,
                                                         out SuperCardProConnection connection, out byte hardware,
                                                         out byte firmware);

        if(errno != ErrorNumber.NoError) return (int)errno;

        using(connection)
        {
            Table table = new()
            {
                Title = new TableTitle(UI.Title_SuperCard_Pro_board)
            };

            table.HideHeaders();
            table.AddColumn("");
            table.AddColumn("");
            table.Columns[0].RightAligned();
            table.Border(TableBorder.Rounded);

            table.AddRow(UI.Title_Path,             Markup.Escape(board.Path));
            table.AddRow(UI.Title_USB_port,         Markup.Escape(board.UsbPort));
            table.AddRow(UI.Title_Serial_number,    Markup.Escape(board.Serial));
            table.AddRow(UI.Title_Hardware_version, SuperCardProProtocol.Version(hardware));
            table.AddRow(UI.Title_Firmware,         SuperCardProProtocol.Version(firmware));
            table.AddRow(UI.Title_Sample_clock,     $"{SuperCardProProtocol.SAMPLE_FREQUENCY / 1e6:F6} MHz");
            table.AddRow(UI.Title_Flux_buffer,      $"{SuperCardProProtocol.RAM_SIZE / 1024} KiB");
            table.AddRow(UI.Title_Floppy_bus,       Markup.Escape(UI.Floppy_bus_IBM_PC_drives_0_and_1));
            table.AddRow(UI.Title_Packed_flux_encoding, UI.Not_supported);

            AnsiConsole.Write(table);

            ShowDrives(connection, SuperCardProProtocol.SAMPLE_FREQUENCY);
        }

        return (int)ErrorNumber.NoError;
    }

    /// <summary>
    ///     Information of a floppy board on an aaruremote server, and the drives it has: one table from what the server
    ///     tells of it, whatever the board. A KryoFlux board gets Ma'at loaded and is given back to its boot ROM at the
    ///     end; a Greaseweazle the server can not drive is only described.
    /// </summary>
    static int RemoteFloppyBoardInfo(RemoteFloppyBoardDescriptor found)
    {
        ErrorNumber errno = RemoteFloppyBoardOpener.Open(found, ConsoleBoardUser.Instance, out RemoteFloppyBoard board);

        if(errno != ErrorNumber.NoError) return (int)errno;

        using(board)
        {
            Statistics.AddRemote(board.Remote.ServerApplication,
                                 board.Remote.ServerVersion,
                                 board.Remote.ServerOperatingSystem,
                                 board.Remote.ServerOperatingSystemVersion,
                                 board.Remote.ServerArchitecture);

            Table table = new()
            {
                Title = new TableTitle(RemoteFloppyBoardInformation.Title(board))
            };

            table.HideHeaders();
            table.AddColumn("");
            table.AddColumn("");
            table.Columns[0].RightAligned();
            table.Border(TableBorder.Rounded);

            foreach((string label, string value) in RemoteFloppyBoardInformation.Rows(board))
                table.AddRow(label, Markup.Escape(value));

            AnsiConsole.Write(table);

            if(!RemoteFloppyBoardOpener.IsUsable(board, ConsoleBoardUser.Instance))
                return (int)ErrorNumber.NotSupported;

            board.GetSampleFrequency(out uint sampleFrequency);
            ShowDrives(board, sampleFrequency);

            // A KryoFlux board is left as it is found when plugged in, for other software and the next session
            if(board.Entry.Fixed.board_type == AaruFloppyBoardType.KryoFlux) Maat.Release(board);
        }

        return (int)ErrorNumber.NoError;
    }

#region Nested type: Settings

    public class Settings : DeviceFamily
    {
        [LocalizedDescription(nameof(UI.Prefix_for_saving_binary_information))]
        [CommandOption("-w|--output-prefix")]
        public string OutputPrefix { get; init; }

        [LocalizedDescription(nameof(UI.Device_path))]
        [CommandArgument(0, "<device-path>")]
        public string Path { get; init; }
    }

#endregion
}