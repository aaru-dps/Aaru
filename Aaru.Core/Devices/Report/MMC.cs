// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : MMC.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Creates reports from SCSI MultiMedia devices.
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

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Aaru.CommonTypes.Metadata;
using Aaru.Decoders.CD;
using Aaru.Decoders.SCSI;
using Aaru.Decoders.SCSI.MMC;
using Aaru.Devices;
using Aaru.Helpers;
using Aaru.Logging;
using Sentry;
using Spectre.Console;

namespace Aaru.Core.Devices.Report;

public sealed partial class DeviceReport
{
    static byte[] ClearMmcFeatures(byte[] response)
    {
        uint offset = 8;

        while(offset + 4 < response.Length)
        {
            var code = (ushort)((response[offset + 0] << 8) + response[offset + 1]);
            var data = new byte[response[offset + 3] + 4];

            if(code != 0x0108)
            {
                offset += (uint)data.Length;

                continue;
            }

            if(data.Length + offset > response.Length) data = new byte[response.Length - offset];

            Array.Copy(data, 4, response, offset + 4, data.Length - 4);
            offset += (uint)data.Length;
        }

        return response;
    }

    static byte[] CompressBuffer(byte[] data)
    {
        using(var output = new MemoryStream())
        {
            using(var gzip = new GZipStream(output, CompressionLevel.Optimal))
            {
                gzip.Write(data, 0, data.Length);
            }

            return output.ToArray();
        }
    }

    /// <summary>Creates a report for the GET CONFIGURATION response of an MMC device</summary>
    /// <returns>MMC features report</returns>
    public MmcFeatures ReportMmcFeatures()
    {
        var    sense  = true;
        byte[] buffer = [];

        Spectre.ProgressSingleSpinner(ctx =>
        {
            ctx.AddTask(Localization.Core.Querying_MMC_GET_CONFIGURATION).IsIndeterminate();
            sense = _dev.GetConfiguration(out buffer, out _, _dev.Timeout, out _);
        });

        if(sense) return null;

        Features.SeparatedFeatures ftr = Features.Separate(buffer);

        if(ftr.Descriptors is not { Length: > 0 }) return null;

        var report = new MmcFeatures
        {
            BinaryData = ClearMmcFeatures(buffer)
        };

        foreach(Features.FeatureDescriptor desc in ftr.Descriptors)
        {
            switch(desc.Code)
            {
                case 0x0001:
                {
                    Feature_0001? ftr0001 = Features.Decode_0001(desc.Data);

                    if(ftr0001.HasValue)
                    {
                        report.PhysicalInterfaceStandardNumber = (uint)ftr0001.Value.PhysicalInterfaceStandard;

                        report.SupportsDeviceBusyEvent = ftr0001.Value.DBE;
                    }
                }

                    break;
                case 0x0003:
                {
                    Feature_0003? ftr0003 = Features.Decode_0003(desc.Data);

                    if(ftr0003.HasValue)
                    {
                        report.LoadingMechanismType = ftr0003.Value.LoadingMechanismType;
                        report.CanLoad              = ftr0003.Value.Load;
                        report.CanEject             = ftr0003.Value.Eject;
                        report.PreventJumper        = ftr0003.Value.PreventJumper;
                        report.DBML                 = ftr0003.Value.DBML;
                        report.Locked               = ftr0003.Value.Lock;
                    }
                }

                    break;
                case 0x0004:
                {
                    Feature_0004? ftr0004 = Features.Decode_0004(desc.Data);

                    if(ftr0004.HasValue)
                    {
                        report.SupportsWriteProtectPAC = ftr0004.Value.DWP;
                        report.SupportsWriteInhibitDCB = ftr0004.Value.WDCB;
                        report.SupportsPWP             = ftr0004.Value.SPWP;
                        report.SupportsSWPP            = ftr0004.Value.SSWPP;
                    }
                }

                    break;
                case 0x0010:
                {
                    Feature_0010? ftr0010 = Features.Decode_0010(desc.Data);

                    if(ftr0010.HasValue)
                    {
                        if(ftr0010.Value.LogicalBlockSize > 0) report.LogicalBlockSize = ftr0010.Value.LogicalBlockSize;

                        if(ftr0010.Value.Blocking > 0) report.BlocksPerReadableUnit = ftr0010.Value.Blocking;

                        report.ErrorRecoveryPage = ftr0010.Value.PP;
                    }
                }

                    break;
                case 0x001D:
                    report.MultiRead = true;

                    break;
                case 0x001E:
                {
                    report.CanReadCD = true;
                    Feature_001E? ftr001E = Features.Decode_001E(desc.Data);

                    if(ftr001E.HasValue)
                    {
                        report.SupportsDAP         = ftr001E.Value.DAP;
                        report.SupportsC2          = ftr001E.Value.C2;
                        report.CanReadLeadInCDText = ftr001E.Value.CDText;
                    }
                }

                    break;
                case 0x001F:
                {
                    report.CanReadDVD = true;
                    Feature_001F? ftr001F = Features.Decode_001F(desc.Data);

                    if(ftr001F.HasValue)
                    {
                        report.DVDMultiRead     = ftr001F.Value.MULTI110;
                        report.CanReadAllDualRW = ftr001F.Value.DualRW;
                        report.CanReadAllDualR  = ftr001F.Value.DualR;
                    }
                }

                    break;
                case 0x0022:
                    report.CanEraseSector = true;

                    break;
                case 0x0023:
                {
                    report.CanFormat = true;
                    Feature_0023? ftr0023 = Features.Decode_0023(desc.Data);

                    if(ftr0023.HasValue)
                    {
                        report.CanFormatBDREWithoutSpare = ftr0023.Value.RENoSA;
                        report.CanExpandBDRESpareArea    = ftr0023.Value.Expand;
                        report.CanFormatQCert            = ftr0023.Value.QCert;
                        report.CanFormatCert             = ftr0023.Value.Cert;
                        report.CanFormatFRF              = ftr0023.Value.FRF;
                        report.CanFormatRRM              = ftr0023.Value.RRM;
                    }
                }

                    break;
                case 0x0024:
                    report.CanReadSpareAreaInformation = true;

                    break;
                case 0x0027:
                    report.CanWriteCDRWCAV = true;

                    break;
                case 0x0028:
                {
                    report.CanReadCDMRW = true;
                    Feature_0028? ftr0028 = Features.Decode_0028(desc.Data);

                    if(ftr0028.HasValue)
                    {
                        report.CanReadDVDPlusMRW  = ftr0028.Value.DVDPRead;
                        report.CanWriteDVDPlusMRW = ftr0028.Value.DVDPWrite;
                        report.CanWriteCDMRW      = ftr0028.Value.Write;
                    }
                }

                    break;
                case 0x002A:
                {
                    report.CanReadDVDPlusRW = true;
                    Feature_002A? ftr002A = Features.Decode_002A(desc.Data);

                    if(ftr002A.HasValue) report.CanWriteDVDPlusRW = ftr002A.Value.Write;
                }

                    break;
                case 0x002B:
                {
                    report.CanReadDVDPlusR = true;
                    Feature_002B? ftr002B = Features.Decode_002B(desc.Data);

                    if(ftr002B.HasValue) report.CanWriteDVDPlusR = ftr002B.Value.Write;
                }

                    break;
                case 0x002D:
                {
                    report.CanWriteCDTAO = true;
                    Feature_002D? ftr002D = Features.Decode_002D(desc.Data);

                    if(ftr002D.HasValue)
                    {
                        report.BufferUnderrunFreeInTAO       = ftr002D.Value.BUF;
                        report.CanWriteRawSubchannelInTAO    = ftr002D.Value.RWRaw;
                        report.CanWritePackedSubchannelInTAO = ftr002D.Value.RWPack;
                        report.CanTestWriteInTAO             = ftr002D.Value.TestWrite;
                        report.CanOverwriteTAOTrack          = ftr002D.Value.CDRW;
                        report.CanWriteRWSubchannelInTAO     = ftr002D.Value.RWSubchannel;
                    }
                }

                    break;
                case 0x002E:
                {
                    report.CanWriteCDSAO = true;
                    Feature_002E? ftr002E = Features.Decode_002E(desc.Data);

                    if(ftr002E.HasValue)
                    {
                        report.BufferUnderrunFreeInSAO   = ftr002E.Value.BUF;
                        report.CanWriteRawMultiSession   = ftr002E.Value.RAWMS;
                        report.CanWriteRaw               = ftr002E.Value.RAW;
                        report.CanTestWriteInSAO         = ftr002E.Value.TestWrite;
                        report.CanOverwriteSAOTrack      = ftr002E.Value.CDRW;
                        report.CanWriteRWSubchannelInSAO = ftr002E.Value.RW;
                    }
                }

                    break;
                case 0x002F:
                {
                    report.CanWriteDVDR = true;
                    Feature_002F? ftr002F = Features.Decode_002F(desc.Data);

                    if(ftr002F.HasValue)
                    {
                        report.BufferUnderrunFreeInDVD = ftr002F.Value.BUF;
                        report.CanWriteDVDRDL          = ftr002F.Value.RDL;
                        report.CanTestWriteDVD         = ftr002F.Value.TestWrite;
                        report.CanWriteDVDRW           = ftr002F.Value.DVDRW;
                    }
                }

                    break;
                case 0x0030:
                    report.CanReadDDCD = true;

                    break;
                case 0x0031:
                {
                    report.CanWriteDDCDR = true;
                    Feature_0031? ftr0031 = Features.Decode_0031(desc.Data);

                    if(ftr0031.HasValue) report.CanTestWriteDDCDR = ftr0031.Value.TestWrite;
                }

                    break;
                case 0x0032:
                    report.CanWriteDDCDRW = true;

                    break;
                case 0x0037:
                    report.CanWriteCDRW = true;

                    break;
                case 0x0038:
                    report.CanPseudoOverwriteBDR = true;

                    break;
                case 0x003A:
                {
                    report.CanReadDVDPlusRWDL = true;
                    Feature_003A? ftr003A = Features.Decode_003A(desc.Data);

                    if(ftr003A.HasValue) report.CanWriteDVDPlusRWDL = ftr003A.Value.Write;
                }

                    break;
                case 0x003B:
                {
                    report.CanReadDVDPlusRDL = true;
                    Feature_003B? ftr003B = Features.Decode_003B(desc.Data);

                    if(ftr003B.HasValue) report.CanWriteDVDPlusRDL = ftr003B.Value.Write;
                }

                    break;
                case 0x0040:
                {
                    report.CanReadBD = true;
                    Feature_0040? ftr0040 = Features.Decode_0040(desc.Data);

                    if(ftr0040.HasValue)
                    {
                        report.CanReadBluBCA   = ftr0040.Value.BCA;
                        report.CanReadBDRE2    = ftr0040.Value.RE2;
                        report.CanReadBDRE1    = ftr0040.Value.RE1;
                        report.CanReadOldBDRE  = ftr0040.Value.OldRE;
                        report.CanReadBDR      = ftr0040.Value.R;
                        report.CanReadOldBDR   = ftr0040.Value.OldR;
                        report.CanReadBDROM    = ftr0040.Value.ROM;
                        report.CanReadOldBDROM = ftr0040.Value.OldROM;
                    }
                }

                    break;
                case 0x0041:
                {
                    report.CanWriteBD = true;
                    Feature_0041? ftr0041 = Features.Decode_0041(desc.Data);

                    if(ftr0041.HasValue)
                    {
                        report.CanWriteBDRE2   = ftr0041.Value.RE2;
                        report.CanWriteBDRE1   = ftr0041.Value.RE1;
                        report.CanWriteOldBDRE = ftr0041.Value.OldRE;
                        report.CanWriteBDR     = ftr0041.Value.R;
                        report.CanWriteOldBDR  = ftr0041.Value.OldR;
                    }
                }

                    break;
                case 0x0050:
                {
                    report.CanReadHDDVD = true;
                    Feature_0050? ftr0050 = Features.Decode_0050(desc.Data);

                    if(ftr0050.HasValue)
                    {
                        report.CanReadHDDVDR   = ftr0050.Value.HDDVDR;
                        report.CanReadHDDVDRAM = ftr0050.Value.HDDVDRAM;
                    }
                }

                    break;
                case 0x0051:
                {
                    // TODO: Write HD DVD-RW
                    Feature_0051? ftr0051 = Features.Decode_0051(desc.Data);

                    if(ftr0051.HasValue)
                    {
                        report.CanWriteHDDVDR   = ftr0051.Value.HDDVDR;
                        report.CanWriteHDDVDRAM = ftr0051.Value.HDDVDRAM;
                    }
                }

                    break;
                case 0x0080:
                    report.SupportsHybridDiscs = true;

                    break;
                case 0x0101:
                    report.SupportsModePage1Ch = true;

                    break;
                case 0x0102:
                {
                    report.EmbeddedChanger = true;
                    Feature_0102? ftr0102 = Features.Decode_0102(desc.Data);

                    if(ftr0102.HasValue)
                    {
                        report.ChangerIsSideChangeCapable = ftr0102.Value.SCC;
                        report.ChangerSupportsDiscPresent = ftr0102.Value.SDP;
                        report.ChangerSlots               = (byte)(ftr0102.Value.HighestSlotNumber + 1);
                    }
                }

                    break;
                case 0x0103:
                {
                    report.CanPlayCDAudio = true;
                    Feature_0103? ftr0103 = Features.Decode_0103(desc.Data);

                    if(ftr0103.HasValue)
                    {
                        report.CanAudioScan            = ftr0103.Value.Scan;
                        report.CanMuteSeparateChannels = ftr0103.Value.SCM;
                        report.SupportsSeparateVolume  = ftr0103.Value.SV;

                        if(ftr0103.Value.VolumeLevels > 0) report.VolumeLevels = ftr0103.Value.VolumeLevels;
                    }
                }

                    break;
                case 0x0104:
                    report.CanUpgradeFirmware = true;

                    break;
                case 0x0106:
                {
                    report.SupportsCSS = true;
                    Feature_0106? ftr0106 = Features.Decode_0106(desc.Data);

                    if(ftr0106?.CSSVersion > 0) report.CSSVersion = ftr0106.Value.CSSVersion;
                }

                    break;
                case 0x0108:
                    report.CanReportDriveSerial = true;

                    break;
                case 0x0109:
                    report.CanReportMediaSerial = true;

                    break;
                case 0x010B:
                {
                    report.SupportsCPRM = true;
                    Feature_010B? ftr010B = Features.Decode_010B(desc.Data);

                    if(ftr010B?.CPRMVersion > 0) report.CPRMVersion = ftr010B.Value.CPRMVersion;
                }

                    break;
                case 0x010C:
                {
                    Feature_010C? ftr010C = Features.Decode_010C(desc.Data);

                    if(ftr010C.HasValue)
                    {
                        var temp = new byte[4];
                        temp[0] = (byte)((ftr010C.Value.Century & 0xFF00) >> 8);
                        temp[1] = (byte)(ftr010C.Value.Century & 0xFF);
                        temp[2] = (byte)((ftr010C.Value.Year & 0xFF00) >> 8);
                        temp[3] = (byte)(ftr010C.Value.Year & 0xFF);
                        string syear = Encoding.ASCII.GetString(temp);
                        temp    = new byte[2];
                        temp[0] = (byte)((ftr010C.Value.Month & 0xFF00) >> 8);
                        temp[1] = (byte)(ftr010C.Value.Month & 0xFF);
                        string smonth = Encoding.ASCII.GetString(temp);
                        temp    = new byte[2];
                        temp[0] = (byte)((ftr010C.Value.Day & 0xFF00) >> 8);
                        temp[1] = (byte)(ftr010C.Value.Day & 0xFF);
                        string sday = Encoding.ASCII.GetString(temp);
                        temp    = new byte[2];
                        temp[0] = (byte)((ftr010C.Value.Hour & 0xFF00) >> 8);
                        temp[1] = (byte)(ftr010C.Value.Hour & 0xFF);
                        string shour = Encoding.ASCII.GetString(temp);
                        temp    = new byte[2];
                        temp[0] = (byte)((ftr010C.Value.Minute & 0xFF00) >> 8);
                        temp[1] = (byte)(ftr010C.Value.Minute & 0xFF);
                        string sminute = Encoding.ASCII.GetString(temp);
                        temp    = new byte[2];
                        temp[0] = (byte)((ftr010C.Value.Second & 0xFF00) >> 8);
                        temp[1] = (byte)(ftr010C.Value.Second & 0xFF);
                        string ssecond = Encoding.ASCII.GetString(temp);

                        try
                        {
                            report.FirmwareDate = new DateTime(int.Parse(syear),
                                                               int.Parse(smonth),
                                                               int.Parse(sday),
                                                               int.Parse(shour),
                                                               int.Parse(sminute),
                                                               int.Parse(ssecond),
                                                               DateTimeKind.Utc);
                        }
                        catch(Exception ex)
                        {
                            SentrySdk.CaptureException(ex);
                        }
                    }
                }

                    break;
                case 0x010D:
                {
                    report.SupportsAACS = true;
                    Feature_010D? ftr010D = Features.Decode_010D(desc.Data);

                    if(ftr010D.HasValue)
                    {
                        report.CanReadDriveAACSCertificate = ftr010D.Value.RDC;
                        report.CanReadCPRM_MKB             = ftr010D.Value.RMC;
                        report.CanWriteBusEncryptedBlocks  = ftr010D.Value.WBE;
                        report.SupportsBusEncryption       = ftr010D.Value.BEC;
                        report.CanGenerateBindingNonce     = ftr010D.Value.BNG;

                        if(ftr010D.Value.BindNonceBlocks > 0) report.BindingNonceBlocks = ftr010D.Value.BindNonceBlocks;

                        if(ftr010D.Value.AGIDs > 0) report.AGIDs = ftr010D.Value.AGIDs;

                        if(ftr010D.Value.AACSVersion > 0) report.AACSVersion = ftr010D.Value.AACSVersion;
                    }
                }

                    break;
                case 0x010E:
                    report.CanWriteCSSManagedDVD = true;

                    break;
                case 0x0113:
                    report.SupportsSecurDisc = true;

                    break;
                case 0x0142:
                    report.SupportsOSSC = true;

                    break;
                case 0x0110:
                    report.SupportsVCPS = true;

                    break;
            }
        }

        return report;
    }

    /// <summary>Creates a report for media inserted into an MMC device</summary>
    /// <param name="mediaType">Expected media type name</param>
    /// <param name="tryPlextor">Try Plextor vendor commands</param>
    /// <param name="tryPioneer">Try Pioneer vendor commands</param>
    /// <param name="tryNec">Try NEC vendor commands</param>
    /// <param name="tryHldtst">Try HL-DT-ST vendor commands</param>
    /// <param name="tryMediaTekF106">Try MediaTek vendor commands</param>
    /// <param name="tryReadBuffer3C">Try ReadBuffer 3C vendor commands</param>
    /// <returns></returns>
    public TestedMedia ReportMmcMedia(string mediaType, bool tryPlextor, bool tryPioneer, bool tryNec, bool tryHldtst,
                                      bool   tryMediaTekF106, bool tryReadBuffer3C)
    {
        var                sense       = true;
        byte[]             buffer      = [];
        ReadOnlySpan<byte> senseBuffer = [];
        var                mediaTest   = new TestedMedia();

        Spectre.ProgressSingleSpinner(ctx =>
        {
            ctx.AddTask(Localization.Core.Querying_SCSI_READ_CAPACITY).IsIndeterminate();
            sense = _dev.ReadCapacity(out buffer, out _, _dev.Timeout, out _);
        });

        if(!sense && !_dev.Error)
        {
            mediaTest.SupportsReadCapacity = true;

            mediaTest.Blocks = ((ulong)((buffer[0] << 24) + (buffer[1] << 16) + (buffer[2] << 8) + buffer[3]) &
                                0xFFFFFFFF) +
                               1;

            mediaTest.BlockSize = (uint)((buffer[4] << 24) + (buffer[5] << 16) + (buffer[6] << 8) + buffer[7]);
        }

        Spectre.ProgressSingleSpinner(ctx =>
        {
            ctx.AddTask(Localization.Core.Querying_SCSI_READ_CAPACITY_16).IsIndeterminate();
            sense = _dev.ReadCapacity16(out buffer, out _, _dev.Timeout, out _);
        });

        if(!sense && !_dev.Error)
        {
            mediaTest.SupportsReadCapacity16 = true;
            var temp = new byte[8];
            Array.Copy(buffer, 0, temp, 0, 8);
            Array.Reverse(temp);
            mediaTest.Blocks    = BitConverter.ToUInt64(temp, 0) + 1;
            mediaTest.BlockSize = (uint)((buffer[8] << 24) + (buffer[9] << 16) + (buffer[10] << 8) + buffer[11]);
        }

        Modes.DecodedMode? decMode = null;

        Spectre.ProgressSingleSpinner(ctx =>
        {
            ctx.AddTask(Localization.Core.Querying_SCSI_MODE_SENSE_10).IsIndeterminate();

            sense = _dev.ModeSense10(out buffer,
                                     out _,
                                     false,
                                     true,
                                     ScsiModeSensePageControl.Current,
                                     0x3F,
                                     0x00,
                                     _dev.Timeout,
                                     out _);
        });

        if(!sense && !_dev.Error)
        {
            decMode = Modes.DecodeMode10(buffer, _dev.ScsiType);

            mediaTest.ModeSense10Data = buffer;
        }

        Spectre.ProgressSingleSpinner(ctx =>
        {
            ctx.AddTask(Localization.Core.Querying_SCSI_MODE_SENSE).IsIndeterminate();
            sense = _dev.ModeSense(out buffer, out _, _dev.Timeout, out _);
        });

        if(!sense && !_dev.Error)
        {
            decMode ??= Modes.DecodeMode6(buffer, _dev.ScsiType);

            mediaTest.ModeSense6Data = buffer;
        }

        if(decMode != null)
        {
            mediaTest.MediumType = (byte?)decMode?.Header.MediumType;

            if(decMode?.Header.BlockDescriptors?.Length > 0)
                mediaTest.Density = (byte?)decMode?.Header.BlockDescriptors?[0].Density;
        }

        if(mediaType.StartsWith("CD-",   StringComparison.Ordinal) ||
           mediaType.StartsWith("DDCD-", StringComparison.Ordinal) ||
           mediaType == "Audio CD")
        {
            Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(Localization.Core.Querying_CD_TOC).IsIndeterminate();

                mediaTest.CanReadTOC = !_dev.ReadTocPmaAtip(out buffer, out _, false, 0, 0, _dev.Timeout, out _);
            });

            AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.CanReadTOC);
            mediaTest.TocData = buffer;

            Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(Localization.Core.Querying_CD_Full_TOC).IsIndeterminate();
                mediaTest.CanReadFullTOC = !_dev.ReadRawToc(out buffer, out _, 1, _dev.Timeout, out _);
            });

            AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.CanReadFullTOC);
            mediaTest.FullTocData = buffer;

            // Some drives fail READ CAPACITY with some discs, get the media size from the lead-out in the TOC
            if(mediaTest.Blocks is null && mediaTest.CanReadTOC == true)
            {
                TOC.CDTOC? toc = TOC.Decode(mediaTest.TocData);

                if(toc?.TrackDescriptors != null)
                {
                    foreach(TOC.CDTOCTrackDataDescriptor descriptor in toc.Value.TrackDescriptors)
                    {
                        if(descriptor.TrackNumber != 0xAA || descriptor.TrackStartAddress == 0) continue;

                        mediaTest.Blocks = descriptor.TrackStartAddress;

                        AaruLogging.Debug(SCSI_MODULE_NAME,
                                          Localization.Core.Using_TOC_lead_out_0_as_media_size,
                                          mediaTest.Blocks);

                        break;
                    }
                }
            }
        }

        if(mediaType.StartsWith("CD-R",   StringComparison.Ordinal) ||
           mediaType.StartsWith("DDCD-R", StringComparison.Ordinal))
        {
            Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(Localization.Core.Querying_CD_ATIP).IsIndeterminate();
                mediaTest.CanReadATIP = !_dev.ReadAtip(out buffer, out _, _dev.Timeout, out _);
            });

            AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.CanReadATIP);

            mediaTest.AtipData = buffer;

            Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(Localization.Core.Querying_CD_PMA).IsIndeterminate();
                mediaTest.CanReadPMA = !_dev.ReadPma(out buffer, out _, _dev.Timeout, out _);
            });

            AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.CanReadPMA);

            mediaTest.PmaData = buffer;
        }

        if(mediaType.StartsWith("DVD-",    StringComparison.Ordinal) ||
           mediaType.StartsWith("DVD+",    StringComparison.Ordinal) ||
           mediaType.StartsWith("HD DVD-", StringComparison.Ordinal) ||
           mediaType.StartsWith("PD-",     StringComparison.Ordinal))
        {
            Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(Localization.Core.Querying_DVD_PFI).IsIndeterminate();

                mediaTest.CanReadPFI = !_dev.ReadDiscStructure(out buffer,
                                                               out _,
                                                               MmcDiscStructureMediaType.Dvd,
                                                               0,
                                                               0,
                                                               MmcDiscStructureFormat.PhysicalInformation,
                                                               0,
                                                               _dev.Timeout,
                                                               out _);
            });

            AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.CanReadPFI);

            mediaTest.PfiData = buffer;

            Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(Localization.Core.Querying_DVD_DMI).IsIndeterminate();

                mediaTest.CanReadDMI = !_dev.ReadDiscStructure(out buffer,
                                                               out _,
                                                               MmcDiscStructureMediaType.Dvd,
                                                               0,
                                                               0,
                                                               MmcDiscStructureFormat.DiscManufacturingInformation,
                                                               0,
                                                               _dev.Timeout,
                                                               out _);
            });

            AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.CanReadDMI);

            mediaTest.DmiData = buffer;
        }

        if(mediaType == "DVD-ROM")
        {
            Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(Localization.Core.Querying_DVD_CMI).IsIndeterminate();

                mediaTest.CanReadCMI = !_dev.ReadDiscStructure(out buffer,
                                                               out _,
                                                               MmcDiscStructureMediaType.Dvd,
                                                               0,
                                                               0,
                                                               MmcDiscStructureFormat.CopyrightInformation,
                                                               0,
                                                               _dev.Timeout,
                                                               out _);
            });

            AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.CanReadCMI);

            mediaTest.CmiData = buffer;
        }

        switch(mediaType)
        {
            case "DVD-ROM":
            case "HD DVD-ROM":
                Spectre.ProgressSingleSpinner(ctx =>
                {
                    ctx.AddTask(Localization.Core.Querying_DVD_BCA).IsIndeterminate();

                    mediaTest.CanReadBCA = !_dev.ReadDiscStructure(out buffer,
                                                                   out _,
                                                                   MmcDiscStructureMediaType.Dvd,
                                                                   0,
                                                                   0,
                                                                   MmcDiscStructureFormat.BurstCuttingArea,
                                                                   0,
                                                                   _dev.Timeout,
                                                                   out _);
                });

                AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.CanReadBCA);

                mediaTest.DvdBcaData = buffer;

                Spectre.ProgressSingleSpinner(ctx =>
                {
                    ctx.AddTask(Localization.Core.Querying_DVD_AACS).IsIndeterminate();

                    mediaTest.CanReadAACS = !_dev.ReadDiscStructure(out buffer,
                                                                    out _,
                                                                    MmcDiscStructureMediaType.Dvd,
                                                                    0,
                                                                    0,
                                                                    MmcDiscStructureFormat.DvdAacs,
                                                                    0,
                                                                    _dev.Timeout,
                                                                    out _);
                });

                AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.CanReadAACS);

                mediaTest.DvdAacsData = buffer;

                break;
            case "Nintendo GameCube game":
            case "Nintendo Wii game":
                Spectre.ProgressSingleSpinner(ctx =>
                {
                    ctx.AddTask(Localization.Core.Querying_DVD_BCA).IsIndeterminate();

                    mediaTest.CanReadBCA = !_dev.ReadDiscStructure(out buffer,
                                                                   out _,
                                                                   MmcDiscStructureMediaType.Dvd,
                                                                   0,
                                                                   0,
                                                                   MmcDiscStructureFormat.BurstCuttingArea,
                                                                   0,
                                                                   _dev.Timeout,
                                                                   out _);
                });

                AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.CanReadBCA);

                mediaTest.DvdBcaData = buffer;

                Spectre.ProgressSingleSpinner(ctx =>
                {
                    ctx.AddTask(Localization.Core.Querying_DVD_PFI).IsIndeterminate();

                    mediaTest.CanReadPFI = !_dev.ReadDiscStructure(out buffer,
                                                                   out _,
                                                                   MmcDiscStructureMediaType.Dvd,
                                                                   0,
                                                                   0,
                                                                   MmcDiscStructureFormat.PhysicalInformation,
                                                                   0,
                                                                   _dev.Timeout,
                                                                   out _);
                });

                AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.CanReadPFI);

                mediaTest.PfiData = buffer;

                Spectre.ProgressSingleSpinner(ctx =>
                {
                    ctx.AddTask(Localization.Core.Querying_DVD_DMI).IsIndeterminate();

                    mediaTest.CanReadDMI = !_dev.ReadDiscStructure(out buffer,
                                                                   out _,
                                                                   MmcDiscStructureMediaType.Dvd,
                                                                   0,
                                                                   0,
                                                                   MmcDiscStructureFormat.DiscManufacturingInformation,
                                                                   0,
                                                                   _dev.Timeout,
                                                                   out _);
                });

                AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.CanReadDMI);

                mediaTest.DmiData = buffer;

                break;
            case "BD-ROM":
            case "Ultra HD Blu-ray movie":
            case "PlayStation 3 game":
            case "PlayStation 4 game":
            case "PlayStation 5 game":
            case "Xbox One game":
            case "Nintendo Wii U game":
                Spectre.ProgressSingleSpinner(ctx =>
                {
                    ctx.AddTask(Localization.Core.Querying_BD_BCA).IsIndeterminate();

                    mediaTest.CanReadBCA = !_dev.ReadDiscStructure(out buffer,
                                                                   out _,
                                                                   MmcDiscStructureMediaType.Bd,
                                                                   0,
                                                                   0,
                                                                   MmcDiscStructureFormat.BdBurstCuttingArea,
                                                                   0,
                                                                   _dev.Timeout,
                                                                   out _);
                });

                AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.CanReadBCA);

                mediaTest.BluBcaData = buffer;

                break;
            case "DVD-RAM (1st gen, marked 2.6Gb or 5.2Gb)":
            case "DVD-RAM (2nd gen, marked 4.7Gb or 9.4Gb)":
            case "HD DVD-RAM":
            case "PD-650":
                Spectre.ProgressSingleSpinner(ctx =>
                {
                    ctx.AddTask(Localization.Core.Querying_Disc_Definition_Structure).IsIndeterminate();

                    mediaTest.CanReadDDS = !_dev.ReadDiscStructure(out buffer,
                                                                   out _,
                                                                   MmcDiscStructureMediaType.Dvd,
                                                                   0,
                                                                   0,
                                                                   MmcDiscStructureFormat.DvdramDds,
                                                                   0,
                                                                   _dev.Timeout,
                                                                   out _);
                });

                AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.CanReadDDS);

                mediaTest.DvdDdsData = buffer;

                Spectre.ProgressSingleSpinner(ctx =>
                {
                    ctx.AddTask(Localization.Core.Querying_Spare_Area_Information).IsIndeterminate();

                    mediaTest.CanReadSpareAreaInformation =
                        !_dev.ReadDiscStructure(out buffer,
                                                out _,
                                                MmcDiscStructureMediaType.Dvd,
                                                0,
                                                0,
                                                MmcDiscStructureFormat.DvdramSpareAreaInformation,
                                                0,
                                                _dev.Timeout,
                                                out _);
                });

                AaruLogging.Debug(SCSI_MODULE_NAME,
                                  Localization.Core.Sense_equals_0,
                                  !mediaTest.CanReadSpareAreaInformation);

                mediaTest.DvdSaiData = buffer;

                break;
        }

        if(mediaType.StartsWith("BD-R", StringComparison.Ordinal) && mediaType != "BD-ROM")
        {
            Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(Localization.Core.Querying_BD_DDS).IsIndeterminate();

                mediaTest.CanReadDDS = !_dev.ReadDiscStructure(out buffer,
                                                               out _,
                                                               MmcDiscStructureMediaType.Bd,
                                                               0,
                                                               0,
                                                               MmcDiscStructureFormat.BdDds,
                                                               0,
                                                               _dev.Timeout,
                                                               out _);
            });

            AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.CanReadDDS);

            mediaTest.BluDdsData = buffer;

            Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(Localization.Core.Querying_BD_SAI).IsIndeterminate();

                mediaTest.CanReadSpareAreaInformation =
                    !_dev.ReadDiscStructure(out buffer,
                                            out _,
                                            MmcDiscStructureMediaType.Bd,
                                            0,
                                            0,
                                            MmcDiscStructureFormat.BdSpareAreaInformation,
                                            0,
                                            _dev.Timeout,
                                            out _);
            });

            AaruLogging.Debug(SCSI_MODULE_NAME,
                              Localization.Core.Sense_equals_0,
                              !mediaTest.CanReadSpareAreaInformation);

            mediaTest.BluSaiData = buffer;
        }

        if(mediaType is "DVD-R" or "DVD-RW")
        {
            Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(Localization.Core.Querying_DVD_PRI).IsIndeterminate();

                mediaTest.CanReadPRI = !_dev.ReadDiscStructure(out buffer,
                                                               out _,
                                                               MmcDiscStructureMediaType.Dvd,
                                                               0,
                                                               0,
                                                               MmcDiscStructureFormat.PreRecordedInfo,
                                                               0,
                                                               _dev.Timeout,
                                                               out _);
            });

            AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.CanReadPRI);

            mediaTest.PriData = buffer;
        }

        if(mediaType is "DVD-R" or "DVD-RW" or "HD DVD-R")
        {
            Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(Localization.Core.Querying_DVD_Media_ID).IsIndeterminate();

                mediaTest.CanReadMediaID = !_dev.ReadDiscStructure(out buffer,
                                                                   out _,
                                                                   MmcDiscStructureMediaType.Dvd,
                                                                   0,
                                                                   0,
                                                                   MmcDiscStructureFormat.DvdrMediaIdentifier,
                                                                   0,
                                                                   _dev.Timeout,
                                                                   out _);
            });

            AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.CanReadMediaID);

            Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(Localization.Core.Querying_DVD_Embossed_PFI).IsIndeterminate();

                mediaTest.CanReadRecordablePFI = !_dev.ReadDiscStructure(out buffer,
                                                                         out _,
                                                                         MmcDiscStructureMediaType.Dvd,
                                                                         0,
                                                                         0,
                                                                         MmcDiscStructureFormat.DvdrPhysicalInformation,
                                                                         0,
                                                                         _dev.Timeout,
                                                                         out _);
            });

            AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.CanReadRecordablePFI);

            mediaTest.EmbossedPfiData = buffer;
        }

        if(mediaType.StartsWith("DVD+R", StringComparison.Ordinal) || mediaType == "DVD+MRW")
        {
            Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(Localization.Core.Querying_DVD_ADIP).IsIndeterminate();

                mediaTest.CanReadADIP = !_dev.ReadDiscStructure(out buffer,
                                                                out _,
                                                                MmcDiscStructureMediaType.Dvd,
                                                                0,
                                                                0,
                                                                MmcDiscStructureFormat.Adip,
                                                                0,
                                                                _dev.Timeout,
                                                                out _);
            });

            AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.CanReadADIP);

            mediaTest.AdipData = buffer;

            Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(Localization.Core.Querying_DVD_DCB).IsIndeterminate();

                mediaTest.CanReadDCB = !_dev.ReadDiscStructure(out buffer,
                                                               out _,
                                                               MmcDiscStructureMediaType.Dvd,
                                                               0,
                                                               0,
                                                               MmcDiscStructureFormat.Dcb,
                                                               0,
                                                               _dev.Timeout,
                                                               out _);
            });

            AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.CanReadDCB);

            mediaTest.DcbData = buffer;
        }

        if(mediaType == "HD DVD-ROM")
        {
            Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(Localization.Core.Querying_HD_DVD_CMI).IsIndeterminate();

                mediaTest.CanReadHDCMI = !_dev.ReadDiscStructure(out buffer,
                                                                 out _,
                                                                 MmcDiscStructureMediaType.Dvd,
                                                                 0,
                                                                 0,
                                                                 MmcDiscStructureFormat.HddvdCopyrightInformation,
                                                                 0,
                                                                 _dev.Timeout,
                                                                 out _);
            });

            AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.CanReadHDCMI);

            mediaTest.HdCmiData = buffer;
        }

        if(mediaType.EndsWith(" DL", StringComparison.Ordinal))
        {
            Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(Localization.Core.Querying_DVD_Layer_Capacity).IsIndeterminate();

                mediaTest.CanReadLayerCapacity = !_dev.ReadDiscStructure(out buffer,
                                                                         out _,
                                                                         MmcDiscStructureMediaType.Dvd,
                                                                         0,
                                                                         0,
                                                                         MmcDiscStructureFormat.DvdrLayerCapacity,
                                                                         0,
                                                                         _dev.Timeout,
                                                                         out _);
            });

            AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.CanReadLayerCapacity);

            mediaTest.DvdLayerData = buffer;
        }

        if(mediaType.StartsWith("BD-R", StringComparison.Ordinal) ||
           mediaType is "Ultra HD Blu-ray movie"
                     or "PlayStation 3 game"
                     or "PlayStation 4 game"
                     or "PlayStation 5 game"
                     or "Xbox One game"
                     or "Nintendo Wii U game")
        {
            Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(Localization.Core.Querying_BD_Disc_Information).IsIndeterminate();

                mediaTest.CanReadDiscInformation = !_dev.ReadDiscStructure(out buffer,
                                                                           out _,
                                                                           MmcDiscStructureMediaType.Bd,
                                                                           0,
                                                                           0,
                                                                           MmcDiscStructureFormat.DiscInformation,
                                                                           0,
                                                                           _dev.Timeout,
                                                                           out _);
            });

            AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.CanReadDiscInformation);

            mediaTest.BluDiData = buffer;

            Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(Localization.Core.Querying_BD_PAC).IsIndeterminate();

                mediaTest.CanReadPAC = !_dev.ReadDiscStructure(out buffer,
                                                               out _,
                                                               MmcDiscStructureMediaType.Bd,
                                                               0,
                                                               0,
                                                               MmcDiscStructureFormat.Pac,
                                                               0,
                                                               _dev.Timeout,
                                                               out _);
            });

            AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.CanReadPAC);

            mediaTest.BluPacData = buffer;
        }

        if(mediaType.StartsWith("CD-", StringComparison.Ordinal))
        {
            Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(Localization.Core.Trying_SCSI_READ_CD_scrambled).IsIndeterminate();

                mediaTest.CanReadCdScrambled = !_dev.ReadCd(out buffer,
                                                            out _,
                                                            16,
                                                            2352,
                                                            1,
                                                            MmcSectorTypes.Cdda,
                                                            false,
                                                            false,
                                                            false,
                                                            MmcHeaderCodes.None,
                                                            true,
                                                            false,
                                                            MmcErrorField.None,
                                                            MmcSubchannel.None,
                                                            _dev.Timeout,
                                                            out _);
            });

            mediaTest.ReadCdScrambledData = buffer;
        }

        if(mediaType.StartsWith("PD-", StringComparison.Ordinal))
        {
            Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(Localization.Core.Trying_SCSI_READ_6).IsIndeterminate();
                mediaTest.SupportsRead6 = !_dev.Read6(out buffer, out _, 16, 512, _dev.Timeout, out _);
            });

            AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.SupportsRead6);

            mediaTest.Read6Data = buffer;

            Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(Localization.Core.Trying_SCSI_READ_10).IsIndeterminate();

                mediaTest.SupportsRead10 = !_dev.Read10(out buffer,
                                                        out _,
                                                        0,
                                                        false,
                                                        true,
                                                        false,
                                                        false,
                                                        16,
                                                        512,
                                                        0,
                                                        1,
                                                        _dev.Timeout,
                                                        out _);
            });

            AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.SupportsRead10);

            mediaTest.Read10Data = buffer;

            Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(Localization.Core.Trying_SCSI_READ_12).IsIndeterminate();

                mediaTest.SupportsRead12 = !_dev.Read12(out buffer,
                                                        out _,
                                                        0,
                                                        false,
                                                        true,
                                                        false,
                                                        false,
                                                        16,
                                                        512,
                                                        0,
                                                        1,
                                                        false,
                                                        _dev.Timeout,
                                                        out _);
            });

            AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.SupportsRead12);

            mediaTest.Read12Data = buffer;

            Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(Localization.Core.Trying_SCSI_READ_16).IsIndeterminate();

                mediaTest.SupportsRead16 = !_dev.Read16(out buffer,
                                                        out _,
                                                        0,
                                                        false,
                                                        true,
                                                        false,
                                                        16,
                                                        512,
                                                        0,
                                                        1,
                                                        false,
                                                        _dev.Timeout,
                                                        out _);
            });

            AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.SupportsRead16);

            mediaTest.Read16Data = buffer;
        }
        else
        {
            Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(Localization.Core.Trying_SCSI_READ_6).IsIndeterminate();
                mediaTest.SupportsRead6 = !_dev.Read6(out buffer, out _, 16, 2048, _dev.Timeout, out _);
            });

            AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.SupportsRead6);

            mediaTest.Read6Data = buffer;

            Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(Localization.Core.Trying_SCSI_READ_10).IsIndeterminate();

                mediaTest.SupportsRead10 = !_dev.Read10(out buffer,
                                                        out _,
                                                        0,
                                                        false,
                                                        true,
                                                        false,
                                                        false,
                                                        16,
                                                        2048,
                                                        0,
                                                        1,
                                                        _dev.Timeout,
                                                        out _);
            });

            AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.SupportsRead10);

            mediaTest.Read10Data = buffer;

            Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(Localization.Core.Trying_SCSI_READ_12).IsIndeterminate();

                mediaTest.SupportsRead12 = !_dev.Read12(out buffer,
                                                        out _,
                                                        0,
                                                        false,
                                                        true,
                                                        false,
                                                        false,
                                                        16,
                                                        2048,
                                                        0,
                                                        1,
                                                        false,
                                                        _dev.Timeout,
                                                        out _);
            });

            AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.SupportsRead12);

            mediaTest.Read12Data = buffer;

            Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(Localization.Core.Trying_SCSI_READ_16).IsIndeterminate();

                mediaTest.SupportsRead16 = !_dev.Read16(out buffer,
                                                        out _,
                                                        0,
                                                        false,
                                                        true,
                                                        false,
                                                        16,
                                                        2048,
                                                        0,
                                                        1,
                                                        false,
                                                        _dev.Timeout,
                                                        out _);
            });

            AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.SupportsRead16);

            mediaTest.Read16Data = buffer;
        }

        if(mediaType.StartsWith("CD-",   StringComparison.Ordinal) ||
           mediaType.StartsWith("DDCD-", StringComparison.Ordinal) ||
           mediaType == "Audio CD")
        {
            if(mediaType == "Audio CD")
            {
                Spectre.ProgressSingleSpinner(ctx =>
                {
                    ctx.AddTask(Localization.Core.Trying_SCSI_READ_CD).IsIndeterminate();

                    mediaTest.SupportsReadCd = !_dev.ReadCd(out buffer,
                                                            out _,
                                                            16,
                                                            2352,
                                                            1,
                                                            MmcSectorTypes.Cdda,
                                                            false,
                                                            false,
                                                            false,
                                                            MmcHeaderCodes.None,
                                                            true,
                                                            false,
                                                            MmcErrorField.None,
                                                            MmcSubchannel.None,
                                                            _dev.Timeout,
                                                            out _);
                });

                AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.SupportsReadCd);

                mediaTest.ReadCdFullData = buffer;

                Spectre.ProgressSingleSpinner(ctx =>
                {
                    ctx.AddTask(Localization.Core.Trying_SCSI_READ_CD_MSF).IsIndeterminate();

                    mediaTest.SupportsReadCdMsf = !_dev.ReadCdMsf(out buffer,
                                                                  out _,
                                                                  0x00000210,
                                                                  0x00000211,
                                                                  2352,
                                                                  MmcSectorTypes.Cdda,
                                                                  false,
                                                                  false,
                                                                  MmcHeaderCodes.None,
                                                                  true,
                                                                  false,
                                                                  MmcErrorField.None,
                                                                  MmcSubchannel.None,
                                                                  _dev.Timeout,
                                                                  out _);
                });

                AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.SupportsReadCdMsf);

                mediaTest.ReadCdMsfFullData = buffer;
            }
            else
            {
                Spectre.ProgressSingleSpinner(ctx =>
                {
                    ctx.AddTask(Localization.Core.Trying_SCSI_READ_CD).IsIndeterminate();

                    mediaTest.SupportsReadCd = !_dev.ReadCd(out buffer,
                                                            out _,
                                                            16,
                                                            2048,
                                                            1,
                                                            MmcSectorTypes.AllTypes,
                                                            false,
                                                            false,
                                                            false,
                                                            MmcHeaderCodes.None,
                                                            true,
                                                            false,
                                                            MmcErrorField.None,
                                                            MmcSubchannel.None,
                                                            _dev.Timeout,
                                                            out _);
                });

                AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.SupportsReadCd);

                mediaTest.ReadCdData = buffer;

                Spectre.ProgressSingleSpinner(ctx =>
                {
                    ctx.AddTask(Localization.Core.Trying_SCSI_READ_CD_MSF).IsIndeterminate();

                    mediaTest.SupportsReadCdMsf = !_dev.ReadCdMsf(out buffer,
                                                                  out _,
                                                                  0x00000210,
                                                                  0x00000211,
                                                                  2048,
                                                                  MmcSectorTypes.AllTypes,
                                                                  false,
                                                                  false,
                                                                  MmcHeaderCodes.None,
                                                                  true,
                                                                  false,
                                                                  MmcErrorField.None,
                                                                  MmcSubchannel.None,
                                                                  _dev.Timeout,
                                                                  out _);
                });

                AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.SupportsReadCdMsf);

                mediaTest.ReadCdMsfData = buffer;

                Spectre.ProgressSingleSpinner(ctx =>
                {
                    ctx.AddTask(Localization.Core.Trying_SCSI_READ_CD_full_sector).IsIndeterminate();

                    mediaTest.SupportsReadCdRaw = !_dev.ReadCd(out buffer,
                                                               out _,
                                                               16,
                                                               2352,
                                                               1,
                                                               MmcSectorTypes.AllTypes,
                                                               false,
                                                               false,
                                                               true,
                                                               MmcHeaderCodes.AllHeaders,
                                                               true,
                                                               true,
                                                               MmcErrorField.None,
                                                               MmcSubchannel.None,
                                                               _dev.Timeout,
                                                               out _);
                });

                AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.SupportsReadCdRaw);

                mediaTest.ReadCdFullData = buffer;

                Spectre.ProgressSingleSpinner(ctx =>
                {
                    ctx.AddTask(Localization.Core.Trying_SCSI_READ_CD_MSF_full_sector).IsIndeterminate();

                    mediaTest.SupportsReadCdMsfRaw = !_dev.ReadCdMsf(out buffer,
                                                                     out _,
                                                                     0x00000210,
                                                                     0x00000211,
                                                                     2352,
                                                                     MmcSectorTypes.AllTypes,
                                                                     false,
                                                                     false,
                                                                     MmcHeaderCodes.AllHeaders,
                                                                     true,
                                                                     true,
                                                                     MmcErrorField.None,
                                                                     MmcSubchannel.None,
                                                                     _dev.Timeout,
                                                                     out _);
                });

                AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.SupportsReadCdMsfRaw);

                mediaTest.ReadCdMsfFullData = buffer;
            }

            if(mediaTest.SupportsReadCdRaw == true || mediaType == "Audio CD")
            {
                Spectre.ProgressSingleSpinner(ctx =>
                {
                    ctx.AddTask(Localization.Core.Trying_to_read_CD_Track_1_pre_gap).IsIndeterminate();

                    for(int i = -10; i < 0; i++)
                    {
                        // ReSharper disable IntVariableOverflowInUncheckedContext
                        if(mediaType == "Audio CD")
                        {
                            sense = _dev.ReadCd(out buffer,
                                                out _,
                                                (uint)i,
                                                2352,
                                                1,
                                                MmcSectorTypes.Cdda,
                                                false,
                                                false,
                                                false,
                                                MmcHeaderCodes.None,
                                                true,
                                                false,
                                                MmcErrorField.None,
                                                MmcSubchannel.None,
                                                _dev.Timeout,
                                                out _);
                        }
                        else
                        {
                            sense = _dev.ReadCd(out buffer,
                                                out _,
                                                (uint)i,
                                                2352,
                                                1,
                                                MmcSectorTypes.AllTypes,
                                                false,
                                                false,
                                                true,
                                                MmcHeaderCodes.AllHeaders,
                                                true,
                                                true,
                                                MmcErrorField.None,
                                                MmcSubchannel.None,
                                                _dev.Timeout,
                                                out _);
                        }

                        // ReSharper restore IntVariableOverflowInUncheckedContext

                        AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, sense);

                        mediaTest.Track1PregapData = buffer;

                        if(sense) continue;

                        mediaTest.CanReadFirstTrackPreGap = true;

                        break;
                    }
                });

                mediaTest.CanReadFirstTrackPreGap ??= false;

                Spectre.ProgressSingleSpinner(ctx =>
                {
                    ctx.AddTask(Localization.Core.Trying_to_read_CD_Lead_In).IsIndeterminate();

                    foreach(int i in new[]
                            {
                                -5000, -4000, -3000, -2000, -1000, -500, -250
                            })
                    {
                        if(mediaType == "Audio CD")
                        {
                            sense = _dev.ReadCd(out buffer,
                                                out _,
                                                (uint)i,
                                                2352,
                                                1,
                                                MmcSectorTypes.Cdda,
                                                false,
                                                false,
                                                false,
                                                MmcHeaderCodes.None,
                                                true,
                                                false,
                                                MmcErrorField.None,
                                                MmcSubchannel.None,
                                                _dev.Timeout,
                                                out _);
                        }
                        else
                        {
                            sense = _dev.ReadCd(out buffer,
                                                out _,
                                                (uint)i,
                                                2352,
                                                1,
                                                MmcSectorTypes.AllTypes,
                                                false,
                                                false,
                                                true,
                                                MmcHeaderCodes.AllHeaders,
                                                true,
                                                true,
                                                MmcErrorField.None,
                                                MmcSubchannel.None,
                                                _dev.Timeout,
                                                out _);
                        }

                        AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, sense);

                        mediaTest.LeadInData = buffer;

                        if(sense) continue;

                        mediaTest.CanReadLeadIn = true;

                        break;
                    }
                });

                mediaTest.CanReadLeadIn ??= false;

                if(mediaTest.Blocks is null)
                    AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Cannot_test_lead_out_without_media_size);
                else
                {
                    Spectre.ProgressSingleSpinner(ctx =>
                    {
                        ctx.AddTask(Localization.Core.Trying_to_read_CD_Lead_Out).IsIndeterminate();

                        if(mediaType == "Audio CD")
                        {
                            mediaTest.CanReadLeadOut = !_dev.ReadCd(out buffer,
                                                                    out _,
                                                                    (uint)(mediaTest.Blocks + 1),
                                                                    2352,
                                                                    1,
                                                                    MmcSectorTypes.Cdda,
                                                                    false,
                                                                    false,
                                                                    false,
                                                                    MmcHeaderCodes.None,
                                                                    true,
                                                                    false,
                                                                    MmcErrorField.None,
                                                                    MmcSubchannel.None,
                                                                    _dev.Timeout,
                                                                    out _);
                        }
                        else
                        {
                            mediaTest.CanReadLeadOut = !_dev.ReadCd(out buffer,
                                                                    out _,
                                                                    (uint)(mediaTest.Blocks + 1),
                                                                    2352,
                                                                    1,
                                                                    MmcSectorTypes.AllTypes,
                                                                    false,
                                                                    false,
                                                                    true,
                                                                    MmcHeaderCodes.AllHeaders,
                                                                    true,
                                                                    true,
                                                                    MmcErrorField.None,
                                                                    MmcSubchannel.None,
                                                                    _dev.Timeout,
                                                                    out _);
                        }
                    });

                    AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.CanReadLeadOut);

                    mediaTest.LeadOutData = buffer;
                }
            }

            if(mediaType == "Audio CD")
            {
                Spectre.ProgressSingleSpinner(ctx =>
                {
                    ctx.AddTask(Localization.Core.Trying_to_read_C2_Pointers).IsIndeterminate();

                    // They return OK, but then all following commands make the drive fail miserably.
                    if(_dev.Model.StartsWith("iHOS104", StringComparison.Ordinal))
                        mediaTest.CanReadC2Pointers = false;
                    else
                    {
                        mediaTest.CanReadC2Pointers = !_dev.ReadCd(out buffer,
                                                                   out _,
                                                                   11,
                                                                   2646,
                                                                   1,
                                                                   MmcSectorTypes.Cdda,
                                                                   false,
                                                                   false,
                                                                   false,
                                                                   MmcHeaderCodes.None,
                                                                   true,
                                                                   false,
                                                                   MmcErrorField.C2Pointers,
                                                                   MmcSubchannel.None,
                                                                   _dev.Timeout,
                                                                   out _);

                        if(mediaTest.CanReadC2Pointers == false)
                        {
                            mediaTest.CanReadC2Pointers = !_dev.ReadCd(out buffer,
                                                                       out _,
                                                                       11,
                                                                       2648,
                                                                       1,
                                                                       MmcSectorTypes.Cdda,
                                                                       false,
                                                                       false,
                                                                       false,
                                                                       MmcHeaderCodes.None,
                                                                       true,
                                                                       false,
                                                                       MmcErrorField.C2PointersAndBlock,
                                                                       MmcSubchannel.None,
                                                                       _dev.Timeout,
                                                                       out _);
                        }

                        AaruLogging.Debug(SCSI_MODULE_NAME,
                                          Localization.Core.Sense_equals_0,
                                          !mediaTest.CanReadC2Pointers);

                        mediaTest.C2PointersData = buffer;
                    }
                });

                Spectre.ProgressSingleSpinner(ctx =>
                {
                    ctx.AddTask(Localization.Core.Trying_to_read_subchannels).IsIndeterminate();

                    mediaTest.CanReadPQSubchannel = !_dev.ReadCd(out buffer,
                                                                 out _,
                                                                 11,
                                                                 2368,
                                                                 1,
                                                                 MmcSectorTypes.Cdda,
                                                                 false,
                                                                 false,
                                                                 false,
                                                                 MmcHeaderCodes.None,
                                                                 true,
                                                                 false,
                                                                 MmcErrorField.None,
                                                                 MmcSubchannel.Q16,
                                                                 _dev.Timeout,
                                                                 out _);

                    AaruLogging.Debug(SCSI_MODULE_NAME,
                                      Localization.Core.Sense_equals_0,
                                      !mediaTest.CanReadPQSubchannel);

                    mediaTest.PQSubchannelData = buffer;

                    mediaTest.CanReadRWSubchannel = !_dev.ReadCd(out buffer,
                                                                 out _,
                                                                 11,
                                                                 2448,
                                                                 1,
                                                                 MmcSectorTypes.Cdda,
                                                                 false,
                                                                 false,
                                                                 false,
                                                                 MmcHeaderCodes.None,
                                                                 true,
                                                                 false,
                                                                 MmcErrorField.None,
                                                                 MmcSubchannel.Raw,
                                                                 _dev.Timeout,
                                                                 out _);

                    AaruLogging.Debug(SCSI_MODULE_NAME,
                                      Localization.Core.Sense_equals_0,
                                      !mediaTest.CanReadRWSubchannel);

                    mediaTest.RWSubchannelData = buffer;

                    // AccessTek/Optorite DD0203 returns OK but then the firmware dies
                    if(_dev.Model.StartsWith("DVD RW 4XMax", StringComparison.Ordinal))
                        mediaTest.CanReadCorrectedSubchannel = false;
                    else
                    {
                        mediaTest.CanReadCorrectedSubchannel = !_dev.ReadCd(out buffer,
                                                                            out _,
                                                                            11,
                                                                            2448,
                                                                            1,
                                                                            MmcSectorTypes.Cdda,
                                                                            false,
                                                                            false,
                                                                            false,
                                                                            MmcHeaderCodes.None,
                                                                            true,
                                                                            false,
                                                                            MmcErrorField.None,
                                                                            MmcSubchannel.Rw,
                                                                            _dev.Timeout,
                                                                            out _);

                        AaruLogging.Debug(SCSI_MODULE_NAME,
                                          Localization.Core.Sense_equals_0,
                                          !mediaTest.CanReadCorrectedSubchannel);

                        mediaTest.CorrectedSubchannelData = buffer;
                    }
                });

                Spectre.ProgressSingleSpinner(ctx =>
                {
                    ctx.AddTask(Localization.Core.Trying_to_read_subchannels_with_C2_Pointers).IsIndeterminate();

                    // They return OK, but then all following commands make the drive fail miserably.
                    if(_dev.Model.StartsWith("iHOS104", StringComparison.Ordinal))
                    {
                        mediaTest.CanReadPQSubchannelWithC2        = false;
                        mediaTest.CanReadRWSubchannelWithC2        = false;
                        mediaTest.CanReadCorrectedSubchannelWithC2 = false;
                    }
                    else
                    {
                        mediaTest.CanReadPQSubchannelWithC2 = !_dev.ReadCd(out buffer,
                                                                           out _,
                                                                           11,
                                                                           2662,
                                                                           1,
                                                                           MmcSectorTypes.Cdda,
                                                                           false,
                                                                           false,
                                                                           false,
                                                                           MmcHeaderCodes.None,
                                                                           true,
                                                                           false,
                                                                           MmcErrorField.C2Pointers,
                                                                           MmcSubchannel.Q16,
                                                                           _dev.Timeout,
                                                                           out _);

                        if(mediaTest.CanReadPQSubchannelWithC2 == false)
                        {
                            mediaTest.CanReadPQSubchannelWithC2 = !_dev.ReadCd(out buffer,
                                                                               out _,
                                                                               11,
                                                                               2664,
                                                                               1,
                                                                               MmcSectorTypes.Cdda,
                                                                               false,
                                                                               false,
                                                                               false,
                                                                               MmcHeaderCodes.None,
                                                                               true,
                                                                               false,
                                                                               MmcErrorField.C2PointersAndBlock,
                                                                               MmcSubchannel.Q16,
                                                                               _dev.Timeout,
                                                                               out _);
                        }

                        AaruLogging.Debug(SCSI_MODULE_NAME,
                                          Localization.Core.Sense_equals_0,
                                          !mediaTest.CanReadPQSubchannelWithC2);

                        mediaTest.PQSubchannelWithC2Data = buffer;

                        mediaTest.CanReadRWSubchannelWithC2 = !_dev.ReadCd(out buffer,
                                                                           out _,
                                                                           11,
                                                                           2712,
                                                                           1,
                                                                           MmcSectorTypes.Cdda,
                                                                           false,
                                                                           false,
                                                                           false,
                                                                           MmcHeaderCodes.None,
                                                                           true,
                                                                           false,
                                                                           MmcErrorField.C2Pointers,
                                                                           MmcSubchannel.Raw,
                                                                           _dev.Timeout,
                                                                           out _);

                        if(mediaTest.CanReadRWSubchannelWithC2 == false)
                        {
                            mediaTest.CanReadRWSubchannelWithC2 = !_dev.ReadCd(out buffer,
                                                                               out _,
                                                                               11,
                                                                               2714,
                                                                               1,
                                                                               MmcSectorTypes.Cdda,
                                                                               false,
                                                                               false,
                                                                               false,
                                                                               MmcHeaderCodes.None,
                                                                               true,
                                                                               false,
                                                                               MmcErrorField.C2PointersAndBlock,
                                                                               MmcSubchannel.Raw,
                                                                               _dev.Timeout,
                                                                               out _);
                        }

                        AaruLogging.Debug(SCSI_MODULE_NAME,
                                          Localization.Core.Sense_equals_0,
                                          !mediaTest.CanReadRWSubchannelWithC2);

                        mediaTest.RWSubchannelWithC2Data = buffer;

                        mediaTest.CanReadCorrectedSubchannelWithC2 = !_dev.ReadCd(out buffer,
                                                                         out _,
                                                                         11,
                                                                         2712,
                                                                         1,
                                                                         MmcSectorTypes.Cdda,
                                                                         false,
                                                                         false,
                                                                         false,
                                                                         MmcHeaderCodes.None,
                                                                         true,
                                                                         false,
                                                                         MmcErrorField.C2Pointers,
                                                                         MmcSubchannel.Rw,
                                                                         _dev.Timeout,
                                                                         out _);

                        if(mediaTest.CanReadCorrectedSubchannelWithC2 == false)
                        {
                            mediaTest.CanReadCorrectedSubchannelWithC2 = !_dev.ReadCd(out buffer,
                                                                             out _,
                                                                             11,
                                                                             2714,
                                                                             1,
                                                                             MmcSectorTypes.Cdda,
                                                                             false,
                                                                             false,
                                                                             false,
                                                                             MmcHeaderCodes.None,
                                                                             true,
                                                                             false,
                                                                             MmcErrorField.C2PointersAndBlock,
                                                                             MmcSubchannel.Rw,
                                                                             _dev.Timeout,
                                                                             out _);
                        }

                        AaruLogging.Debug(SCSI_MODULE_NAME,
                                          Localization.Core.Sense_equals_0,
                                          !mediaTest.CanReadCorrectedSubchannelWithC2);

                        mediaTest.CorrectedSubchannelWithC2Data = buffer;
                    }
                });
            }
            else if(mediaTest.SupportsReadCdRaw == true)
            {
                Spectre.ProgressSingleSpinner(ctx =>
                {
                    ctx.AddTask(Localization.Core.Trying_to_read_C2_Pointers).IsIndeterminate();

                    // They return OK, but then all following commands make the drive fail miserably.
                    if(_dev.Model.StartsWith("iHOS104", StringComparison.Ordinal))
                        mediaTest.CanReadC2Pointers = false;
                    else
                    {
                        mediaTest.CanReadC2Pointers = !_dev.ReadCd(out buffer,
                                                                   out _,
                                                                   16,
                                                                   2646,
                                                                   1,
                                                                   MmcSectorTypes.AllTypes,
                                                                   false,
                                                                   false,
                                                                   true,
                                                                   MmcHeaderCodes.AllHeaders,
                                                                   true,
                                                                   true,
                                                                   MmcErrorField.C2Pointers,
                                                                   MmcSubchannel.None,
                                                                   _dev.Timeout,
                                                                   out _);

                        if(mediaTest.CanReadC2Pointers == false)
                        {
                            mediaTest.CanReadC2Pointers = !_dev.ReadCd(out buffer,
                                                                       out _,
                                                                       16,
                                                                       2648,
                                                                       1,
                                                                       MmcSectorTypes.AllTypes,
                                                                       false,
                                                                       false,
                                                                       true,
                                                                       MmcHeaderCodes.AllHeaders,
                                                                       true,
                                                                       true,
                                                                       MmcErrorField.C2PointersAndBlock,
                                                                       MmcSubchannel.None,
                                                                       _dev.Timeout,
                                                                       out _);
                        }

                        AaruLogging.Debug(SCSI_MODULE_NAME,
                                          Localization.Core.Sense_equals_0,
                                          !mediaTest.CanReadC2Pointers);

                        mediaTest.C2PointersData = buffer;
                    }
                });

                Spectre.ProgressSingleSpinner(ctx =>
                {
                    ctx.AddTask(Localization.Core.Trying_to_read_subchannels).IsIndeterminate();

                    mediaTest.CanReadPQSubchannel = !_dev.ReadCd(out buffer,
                                                                 out _,
                                                                 16,
                                                                 2368,
                                                                 1,
                                                                 MmcSectorTypes.AllTypes,
                                                                 false,
                                                                 false,
                                                                 true,
                                                                 MmcHeaderCodes.AllHeaders,
                                                                 true,
                                                                 true,
                                                                 MmcErrorField.None,
                                                                 MmcSubchannel.Q16,
                                                                 _dev.Timeout,
                                                                 out _);

                    AaruLogging.Debug(SCSI_MODULE_NAME,
                                      Localization.Core.Sense_equals_0,
                                      !mediaTest.CanReadPQSubchannel);

                    mediaTest.PQSubchannelData = buffer;

                    mediaTest.CanReadRWSubchannel = !_dev.ReadCd(out buffer,
                                                                 out _,
                                                                 16,
                                                                 2448,
                                                                 1,
                                                                 MmcSectorTypes.AllTypes,
                                                                 false,
                                                                 false,
                                                                 true,
                                                                 MmcHeaderCodes.AllHeaders,
                                                                 true,
                                                                 true,
                                                                 MmcErrorField.None,
                                                                 MmcSubchannel.Raw,
                                                                 _dev.Timeout,
                                                                 out _);

                    AaruLogging.Debug(SCSI_MODULE_NAME,
                                      Localization.Core.Sense_equals_0,
                                      !mediaTest.CanReadRWSubchannel);

                    mediaTest.RWSubchannelData = buffer;

                    // AccessTek/Optorite DD0203 returns OK but then the firmware dies
                    if(_dev.Model.StartsWith("DVD RW 4XMax", StringComparison.Ordinal))
                        mediaTest.CanReadCorrectedSubchannel = false;
                    else
                    {
                        mediaTest.CanReadCorrectedSubchannel = !_dev.ReadCd(out buffer,
                                                                            out _,
                                                                            16,
                                                                            2448,
                                                                            1,
                                                                            MmcSectorTypes.AllTypes,
                                                                            false,
                                                                            false,
                                                                            true,
                                                                            MmcHeaderCodes.AllHeaders,
                                                                            true,
                                                                            true,
                                                                            MmcErrorField.None,
                                                                            MmcSubchannel.Rw,
                                                                            _dev.Timeout,
                                                                            out _);

                        AaruLogging.Debug(SCSI_MODULE_NAME,
                                          Localization.Core.Sense_equals_0,
                                          !mediaTest.CanReadCorrectedSubchannel);

                        mediaTest.CorrectedSubchannelData = buffer;
                    }
                });

                Spectre.ProgressSingleSpinner(ctx =>
                {
                    ctx.AddTask(Localization.Core.Trying_to_read_subchannels_with_C2_Pointers).IsIndeterminate();

                    if(_dev.Model.StartsWith("iHOS104", StringComparison.Ordinal))
                    {
                        mediaTest.CanReadPQSubchannelWithC2        = false;
                        mediaTest.CanReadRWSubchannelWithC2        = false;
                        mediaTest.CanReadCorrectedSubchannelWithC2 = false;
                    }
                    else
                    {
                        mediaTest.CanReadPQSubchannelWithC2 = !_dev.ReadCd(out buffer,
                                                                           out _,
                                                                           16,
                                                                           2662,
                                                                           1,
                                                                           MmcSectorTypes.AllTypes,
                                                                           false,
                                                                           false,
                                                                           true,
                                                                           MmcHeaderCodes.AllHeaders,
                                                                           true,
                                                                           true,
                                                                           MmcErrorField.C2Pointers,
                                                                           MmcSubchannel.Q16,
                                                                           _dev.Timeout,
                                                                           out _);

                        if(mediaTest.CanReadPQSubchannelWithC2 == false)
                        {
                            mediaTest.CanReadPQSubchannelWithC2 = !_dev.ReadCd(out buffer,
                                                                               out _,
                                                                               16,
                                                                               2664,
                                                                               1,
                                                                               MmcSectorTypes.AllTypes,
                                                                               false,
                                                                               false,
                                                                               true,
                                                                               MmcHeaderCodes.AllHeaders,
                                                                               true,
                                                                               true,
                                                                               MmcErrorField.C2PointersAndBlock,
                                                                               MmcSubchannel.Q16,
                                                                               _dev.Timeout,
                                                                               out _);
                        }

                        AaruLogging.Debug(SCSI_MODULE_NAME,
                                          Localization.Core.Sense_equals_0,
                                          !mediaTest.CanReadPQSubchannelWithC2);

                        mediaTest.PQSubchannelWithC2Data = buffer;

                        mediaTest.CanReadRWSubchannelWithC2 = !_dev.ReadCd(out buffer,
                                                                           out _,
                                                                           16,
                                                                           2712,
                                                                           1,
                                                                           MmcSectorTypes.AllTypes,
                                                                           false,
                                                                           false,
                                                                           true,
                                                                           MmcHeaderCodes.AllHeaders,
                                                                           true,
                                                                           true,
                                                                           MmcErrorField.C2Pointers,
                                                                           MmcSubchannel.Raw,
                                                                           _dev.Timeout,
                                                                           out _);

                        if(mediaTest.CanReadRWSubchannelWithC2 == false)
                        {
                            mediaTest.CanReadRWSubchannelWithC2 = !_dev.ReadCd(out buffer,
                                                                               out _,
                                                                               16,
                                                                               2714,
                                                                               1,
                                                                               MmcSectorTypes.AllTypes,
                                                                               false,
                                                                               false,
                                                                               true,
                                                                               MmcHeaderCodes.AllHeaders,
                                                                               true,
                                                                               true,
                                                                               MmcErrorField.C2PointersAndBlock,
                                                                               MmcSubchannel.Raw,
                                                                               _dev.Timeout,
                                                                               out _);
                        }

                        AaruLogging.Debug(SCSI_MODULE_NAME,
                                          Localization.Core.Sense_equals_0,
                                          !mediaTest.CanReadRWSubchannelWithC2);

                        mediaTest.RWSubchannelWithC2Data = buffer;

                        // AccessTek/Optorite DD0203 returns OK but then the firmware dies
                        if(_dev.Model.StartsWith("DVD RW 4XMax", StringComparison.Ordinal))
                            mediaTest.CanReadCorrectedSubchannelWithC2 = false;
                        else
                        {
                            mediaTest.CanReadCorrectedSubchannelWithC2 = !_dev.ReadCd(out buffer,
                                                                             out _,
                                                                             16,
                                                                             2712,
                                                                             1,
                                                                             MmcSectorTypes.AllTypes,
                                                                             false,
                                                                             false,
                                                                             true,
                                                                             MmcHeaderCodes.AllHeaders,
                                                                             true,
                                                                             true,
                                                                             MmcErrorField.C2Pointers,
                                                                             MmcSubchannel.Rw,
                                                                             _dev.Timeout,
                                                                             out _);

                            if(mediaTest.CanReadCorrectedSubchannelWithC2 == false)
                            {
                                mediaTest.CanReadCorrectedSubchannelWithC2 = !_dev.ReadCd(out buffer,
                                                                                 out _,
                                                                                 16,
                                                                                 2714,
                                                                                 1,
                                                                                 MmcSectorTypes.AllTypes,
                                                                                 false,
                                                                                 false,
                                                                                 true,
                                                                                 MmcHeaderCodes.AllHeaders,
                                                                                 true,
                                                                                 true,
                                                                                 MmcErrorField.C2PointersAndBlock,
                                                                                 MmcSubchannel.Rw,
                                                                                 _dev.Timeout,
                                                                                 out _);
                            }

                            AaruLogging.Debug(SCSI_MODULE_NAME,
                                              Localization.Core.Sense_equals_0,
                                              !mediaTest.CanReadCorrectedSubchannelWithC2);

                            mediaTest.CorrectedSubchannelWithC2Data = buffer;
                        }
                    }
                });
            }
            else
            {
                if(_dev.Model.StartsWith("iHOS104", StringComparison.Ordinal))
                    mediaTest.CanReadC2Pointers = false;
                else
                {
                    Spectre.ProgressSingleSpinner(ctx =>
                    {
                        ctx.AddTask(Localization.Core.Trying_to_read_C2_Pointers).IsIndeterminate();

                        mediaTest.CanReadC2Pointers = !_dev.ReadCd(out buffer,
                                                                   out _,
                                                                   16,
                                                                   2342,
                                                                   1,
                                                                   MmcSectorTypes.AllTypes,
                                                                   false,
                                                                   false,
                                                                   false,
                                                                   MmcHeaderCodes.None,
                                                                   true,
                                                                   false,
                                                                   MmcErrorField.C2Pointers,
                                                                   MmcSubchannel.None,
                                                                   _dev.Timeout,
                                                                   out _);

                        if(mediaTest.CanReadC2Pointers == false)
                        {
                            mediaTest.CanReadC2Pointers = !_dev.ReadCd(out buffer,
                                                                       out _,
                                                                       16,
                                                                       2344,
                                                                       1,
                                                                       MmcSectorTypes.AllTypes,
                                                                       false,
                                                                       false,
                                                                       false,
                                                                       MmcHeaderCodes.None,
                                                                       true,
                                                                       false,
                                                                       MmcErrorField.C2PointersAndBlock,
                                                                       MmcSubchannel.None,
                                                                       _dev.Timeout,
                                                                       out _);
                        }
                    });

                    AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.CanReadC2Pointers);

                    mediaTest.C2PointersData = buffer;
                }

                Spectre.ProgressSingleSpinner(ctx =>
                {
                    ctx.AddTask(Localization.Core.Trying_to_read_subchannels).IsIndeterminate();

                    mediaTest.CanReadPQSubchannel = !_dev.ReadCd(out buffer,
                                                                 out _,
                                                                 16,
                                                                 2064,
                                                                 1,
                                                                 MmcSectorTypes.AllTypes,
                                                                 false,
                                                                 false,
                                                                 false,
                                                                 MmcHeaderCodes.None,
                                                                 true,
                                                                 false,
                                                                 MmcErrorField.None,
                                                                 MmcSubchannel.Q16,
                                                                 _dev.Timeout,
                                                                 out _);

                    AaruLogging.Debug(SCSI_MODULE_NAME,
                                      Localization.Core.Sense_equals_0,
                                      !mediaTest.CanReadPQSubchannel);

                    mediaTest.PQSubchannelData = buffer;

                    mediaTest.CanReadRWSubchannel = !_dev.ReadCd(out buffer,
                                                                 out _,
                                                                 16,
                                                                 2144,
                                                                 1,
                                                                 MmcSectorTypes.AllTypes,
                                                                 false,
                                                                 false,
                                                                 false,
                                                                 MmcHeaderCodes.None,
                                                                 true,
                                                                 false,
                                                                 MmcErrorField.None,
                                                                 MmcSubchannel.Raw,
                                                                 _dev.Timeout,
                                                                 out _);

                    AaruLogging.Debug(SCSI_MODULE_NAME,
                                      Localization.Core.Sense_equals_0,
                                      !mediaTest.CanReadRWSubchannel);

                    mediaTest.RWSubchannelData = buffer;

                    // AccessTek/Optorite DD0203 returns OK but then the firmware dies
                    if(_dev.Model.StartsWith("DVD RW 4XMax", StringComparison.Ordinal))
                        mediaTest.CanReadCorrectedSubchannel = false;
                    else
                    {
                        mediaTest.CanReadCorrectedSubchannel = !_dev.ReadCd(out buffer,
                                                                            out _,
                                                                            16,
                                                                            2144,
                                                                            1,
                                                                            MmcSectorTypes.AllTypes,
                                                                            false,
                                                                            false,
                                                                            false,
                                                                            MmcHeaderCodes.None,
                                                                            true,
                                                                            false,
                                                                            MmcErrorField.None,
                                                                            MmcSubchannel.Rw,
                                                                            _dev.Timeout,
                                                                            out _);

                        AaruLogging.Debug(SCSI_MODULE_NAME,
                                          Localization.Core.Sense_equals_0,
                                          !mediaTest.CanReadCorrectedSubchannel);

                        mediaTest.CorrectedSubchannelData = buffer;
                    }
                });

                Spectre.ProgressSingleSpinner(ctx =>
                {
                    ctx.AddTask(Localization.Core.Trying_to_read_subchannels_with_C2_Pointers).IsIndeterminate();

                    if(_dev.Model.StartsWith("iHOS104", StringComparison.Ordinal))
                    {
                        mediaTest.CanReadPQSubchannelWithC2        = false;
                        mediaTest.CanReadRWSubchannelWithC2        = false;
                        mediaTest.CanReadCorrectedSubchannelWithC2 = false;
                    }
                    else
                    {
                        mediaTest.CanReadPQSubchannelWithC2 = !_dev.ReadCd(out buffer,
                                                                           out _,
                                                                           16,
                                                                           2358,
                                                                           1,
                                                                           MmcSectorTypes.AllTypes,
                                                                           false,
                                                                           false,
                                                                           false,
                                                                           MmcHeaderCodes.None,
                                                                           true,
                                                                           false,
                                                                           MmcErrorField.C2Pointers,
                                                                           MmcSubchannel.Q16,
                                                                           _dev.Timeout,
                                                                           out _);

                        if(mediaTest.CanReadPQSubchannelWithC2 == false)
                        {
                            mediaTest.CanReadPQSubchannelWithC2 = !_dev.ReadCd(out buffer,
                                                                               out _,
                                                                               16,
                                                                               2360,
                                                                               1,
                                                                               MmcSectorTypes.AllTypes,
                                                                               false,
                                                                               false,
                                                                               false,
                                                                               MmcHeaderCodes.None,
                                                                               true,
                                                                               false,
                                                                               MmcErrorField.C2PointersAndBlock,
                                                                               MmcSubchannel.Q16,
                                                                               _dev.Timeout,
                                                                               out _);
                        }

                        AaruLogging.Debug(SCSI_MODULE_NAME,
                                          Localization.Core.Sense_equals_0,
                                          !mediaTest.CanReadPQSubchannelWithC2);

                        mediaTest.PQSubchannelWithC2Data = buffer;

                        mediaTest.CanReadRWSubchannelWithC2 = !_dev.ReadCd(out buffer,
                                                                           out _,
                                                                           16,
                                                                           2438,
                                                                           1,
                                                                           MmcSectorTypes.AllTypes,
                                                                           false,
                                                                           false,
                                                                           false,
                                                                           MmcHeaderCodes.None,
                                                                           true,
                                                                           false,
                                                                           MmcErrorField.C2Pointers,
                                                                           MmcSubchannel.Raw,
                                                                           _dev.Timeout,
                                                                           out _);

                        if(mediaTest.CanReadRWSubchannelWithC2 == false)
                        {
                            mediaTest.CanReadRWSubchannelWithC2 = !_dev.ReadCd(out buffer,
                                                                               out _,
                                                                               16,
                                                                               2440,
                                                                               1,
                                                                               MmcSectorTypes.AllTypes,
                                                                               false,
                                                                               false,
                                                                               false,
                                                                               MmcHeaderCodes.None,
                                                                               true,
                                                                               false,
                                                                               MmcErrorField.C2PointersAndBlock,
                                                                               MmcSubchannel.Raw,
                                                                               _dev.Timeout,
                                                                               out _);
                        }

                        AaruLogging.Debug(SCSI_MODULE_NAME,
                                          Localization.Core.Sense_equals_0,
                                          !mediaTest.CanReadRWSubchannelWithC2);

                        mediaTest.RWSubchannelWithC2Data = buffer;

                        mediaTest.CanReadCorrectedSubchannelWithC2 = !_dev.ReadCd(out buffer,
                                                                         out _,
                                                                         16,
                                                                         2438,
                                                                         1,
                                                                         MmcSectorTypes.AllTypes,
                                                                         false,
                                                                         false,
                                                                         false,
                                                                         MmcHeaderCodes.None,
                                                                         true,
                                                                         false,
                                                                         MmcErrorField.C2Pointers,
                                                                         MmcSubchannel.Rw,
                                                                         _dev.Timeout,
                                                                         out _);

                        if(mediaTest.CanReadCorrectedSubchannelWithC2 == false)
                        {
                            mediaTest.CanReadCorrectedSubchannelWithC2 = !_dev.ReadCd(out buffer,
                                                                             out _,
                                                                             16,
                                                                             2440,
                                                                             1,
                                                                             MmcSectorTypes.AllTypes,
                                                                             false,
                                                                             false,
                                                                             false,
                                                                             MmcHeaderCodes.None,
                                                                             true,
                                                                             false,
                                                                             MmcErrorField.C2PointersAndBlock,
                                                                             MmcSubchannel.Rw,
                                                                             _dev.Timeout,
                                                                             out _);
                        }

                        AaruLogging.Debug(SCSI_MODULE_NAME,
                                          Localization.Core.Sense_equals_0,
                                          !mediaTest.CanReadCorrectedSubchannelWithC2);

                        mediaTest.CorrectedSubchannelWithC2Data = buffer;
                    }
                });
            }

            if(tryPlextor)
            {
                Spectre.ProgressSingleSpinner(ctx =>
                {
                    ctx.AddTask(Localization.Core.Plextor_READ_CD_DA).IsIndeterminate();

                    mediaTest.SupportsPlextorReadCDDA =
                        !_dev.PlextorReadCdDa(out buffer,
                                              out _,
                                              16,
                                              2352,
                                              1,
                                              PlextorSubchannel.None,
                                              _dev.Timeout,
                                              out _);
                });

                AaruLogging.Debug(SCSI_MODULE_NAME,
                                  Localization.Core.Sense_equals_0,
                                  !mediaTest.SupportsPlextorReadCDDA);

                mediaTest.PlextorReadCddaData = buffer;
            }

            if(tryPioneer)
            {
                Spectre.ProgressSingleSpinner(ctx =>
                {
                    ctx.AddTask(Localization.Core.Trying_Pioneer_READ_CD_DA).IsIndeterminate();

                    mediaTest.SupportsPioneerReadCDDA =
                        !_dev.PioneerReadCdDa(out buffer,
                                              out _,
                                              16,
                                              2352,
                                              1,
                                              PioneerSubchannel.None,
                                              _dev.Timeout,
                                              out _);
                });

                AaruLogging.Debug(SCSI_MODULE_NAME,
                                  Localization.Core.Sense_equals_0,
                                  !mediaTest.SupportsPioneerReadCDDA);

                mediaTest.PioneerReadCddaData = buffer;

                Spectre.ProgressSingleSpinner(ctx =>
                {
                    ctx.AddTask(Localization.Core.Trying_Pioneer_READ_CD_DA_MSF).IsIndeterminate();

                    mediaTest.SupportsPioneerReadCDDAMSF =
                        !_dev.PioneerReadCdDaMsf(out buffer,
                                                 out _,
                                                 0x00000210,
                                                 0x00000211,
                                                 2352,
                                                 PioneerSubchannel.None,
                                                 _dev.Timeout,
                                                 out _);
                });

                AaruLogging.Debug(SCSI_MODULE_NAME,
                                  Localization.Core.Sense_equals_0,
                                  !mediaTest.SupportsPioneerReadCDDAMSF);

                mediaTest.PioneerReadCddaMsfData = buffer;
            }

            if(tryNec)
            {
                Spectre.ProgressSingleSpinner(ctx =>
                {
                    ctx.AddTask(Localization.Core.Trying_NEC_READ_CD_DA).IsIndeterminate();

                    mediaTest.SupportsNECReadCDDA = !_dev.NecReadCdDa(out buffer, out _, 16, 1, _dev.Timeout, out _);
                });

                AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.SupportsNECReadCDDA);

                mediaTest.NecReadCddaData = buffer;
            }
        }

        mediaTest.LongBlockSize = mediaTest.BlockSize;
        byte[] senseBytes = [];

        Spectre.ProgressSingleSpinner(ctx =>
        {
            ctx.AddTask(Localization.Core.Trying_SCSI_READ_LONG_10).IsIndeterminate();

            sense = _dev.ReadLong10(out buffer,
                                    out ReadOnlySpan<byte> localSense,
                                    false,
                                    false,
                                    16,
                                    0xFFFF,
                                    _dev.Timeout,
                                    out _);

            senseBytes = localSense.ToArray();
        });

        if(sense && !_dev.Error)
        {
            DecodedSense? decSense = Sense.Decode(senseBytes);

            if(decSense is { SenseKey: SenseKeys.IllegalRequest, ASC: 0x24, ASCQ: 0x00 })
            {
                mediaTest.SupportsReadLong = true;

                bool valid       = decSense?.Fixed?.InformationValid == true;
                bool ili         = decSense?.Fixed?.ILI              == true;
                uint information = decSense?.Fixed?.Information ?? 0;

                if(decSense?.Descriptor.HasValue == true &&
                   decSense.Value.Descriptor.Value.Descriptors.TryGetValue(0, out byte[] desc00))
                {
                    valid       = true;
                    ili         = true;
                    information = (uint)Sense.DecodeDescriptor00(desc00);
                }

                if(valid && ili) mediaTest.LongBlockSize = 0xFFFF - (information & 0xFFFF);
            }
        }

        if(mediaTest.SupportsReadLong == true && mediaTest.LongBlockSize == mediaTest.BlockSize)
        {
            // DVDs
            sense = _dev.ReadLong10(out buffer, out _, false, false, 16, 37856, _dev.Timeout, out _);

            if(!sense && !_dev.Error)
            {
                mediaTest.ReadLong10Data   = buffer;
                mediaTest.SupportsReadLong = true;
                mediaTest.LongBlockSize    = 37856;
            }
        }

        if(tryPlextor)
        {
            Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(Localization.Core.Trying_Plextor_trick_to_raw_read_DVDs).IsIndeterminate();

                mediaTest.SupportsPlextorReadRawDVD =
                    !_dev.PlextorReadRawDvd(out buffer, out _, 16, 1, _dev.Timeout, out _);
            });

            AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.SupportsPlextorReadRawDVD);

            if(mediaTest.SupportsPlextorReadRawDVD == true)
                mediaTest.SupportsPlextorReadRawDVD = !ArrayHelpers.ArrayIsNullOrEmpty(buffer);

            if(mediaTest.SupportsPlextorReadRawDVD == true) mediaTest.PlextorReadRawDVDData = buffer;
        }

        if(tryHldtst)
        {
            Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(Localization.Core.Trying_HL_DT_ST_aka_LG_trick_to_raw_read_DVDs).IsIndeterminate();

                mediaTest.SupportsHLDTSTReadRawDVD =
                    !_dev.HlDtStReadRawDvd(out buffer, out _, 16, 1, _dev.Timeout, out _, 0xffff, false);
            });

            AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.SupportsHLDTSTReadRawDVD);

            if(mediaTest.SupportsHLDTSTReadRawDVD == true)
                mediaTest.SupportsHLDTSTReadRawDVD = !ArrayHelpers.ArrayIsNullOrEmpty(buffer);

            if(mediaTest.SupportsHLDTSTReadRawDVD == true) mediaTest.HLDTSTReadRawDVDData = buffer;
        }

        if(tryReadBuffer3C)
        {
            Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(Localization.Core.Trying_ReadBuffer_3C_trick_to_raw_read_DVDs).IsIndeterminate();

                mediaTest.SupportsReadBuffer3CRawDVD =
                    !_dev.ReadBuffer3CRawDvd(out buffer, out _, 16, 1, _dev.Timeout, out _, 0xffff, false);
            });

            AaruLogging.Debug(SCSI_MODULE_NAME,
                              Localization.Core.Sense_equals_0,
                              !mediaTest.SupportsReadBuffer3CRawDVD);

            if(mediaTest.SupportsReadBuffer3CRawDVD == true)
                mediaTest.SupportsReadBuffer3CRawDVD = !ArrayHelpers.ArrayIsNullOrEmpty(buffer);

            if(mediaTest.SupportsReadBuffer3CRawDVD == true)
                mediaTest.ReadBuffer3CRawDVDData = buffer;
            else
            {
                // Fallback: try multiple ReadBuffer 3C variants
                mediaTest.ReadBuffer3CReadBufferData = new List<CompressedBufferRead>();

                // Try variant 3c 00 00
                // First fill buffer with Read12
                Spectre.ProgressSingleSpinner(ctx =>
                {
                    ctx.AddTask("Trying ReadBuffer 3C variant 3c 00 00").IsIndeterminate();

                    _dev.Read12(out _,
                                out _,
                                0,
                                false,
                                false,
                                false,
                                false,
                                16,
                                2048,
                                0,
                                16,
                                false,
                                _dev.Timeout,
                                out _);

                    bool success = !_dev.ScsiReadBuffer(out buffer, out _, 0, 61440, _dev.Timeout, out _, 0x00, 0x00);

                    if(success && !ArrayHelpers.ArrayIsNullOrEmpty(buffer))
                    {
                        mediaTest.ReadBuffer3CReadBufferData.Add(new CompressedBufferRead
                        {
                            CommandVariant   = "3c0000",
                            CompressedData   = CompressBuffer(buffer),
                            UncompressedSize = 61440
                        });
                    }
                });

                // Try variant 3c 01 00
                Spectre.ProgressSingleSpinner(ctx =>
                {
                    ctx.AddTask("Trying ReadBuffer 3C variant 3c 01 00").IsIndeterminate();

                    bool success = !_dev.ScsiReadBuffer(out buffer, out _, 0, 61440, _dev.Timeout, out _, 0x01, 0x00);

                    if(success && !ArrayHelpers.ArrayIsNullOrEmpty(buffer))
                    {
                        mediaTest.ReadBuffer3CReadBufferData.Add(new CompressedBufferRead
                        {
                            CommandVariant   = "3c0100",
                            CompressedData   = CompressBuffer(buffer),
                            UncompressedSize = 61440
                        });
                    }
                });

                // Try variant 3c 01 01
                Spectre.ProgressSingleSpinner(ctx =>
                {
                    ctx.AddTask("Trying ReadBuffer 3C variant 3c 01 01").IsIndeterminate();

                    bool success = !_dev.ScsiReadBuffer(out buffer, out _, 0, 61440, _dev.Timeout, out _, 0x01, 0x01);

                    if(success && !ArrayHelpers.ArrayIsNullOrEmpty(buffer))
                    {
                        mediaTest.ReadBuffer3CReadBufferData.Add(new CompressedBufferRead
                        {
                            CommandVariant   = "3c0101",
                            CompressedData   = CompressBuffer(buffer),
                            UncompressedSize = 61440
                        });
                    }
                });

                // Try variant 3c 01 02
                Spectre.ProgressSingleSpinner(ctx =>
                {
                    ctx.AddTask("Trying ReadBuffer 3C variant 3c 01 02").IsIndeterminate();

                    bool success = !_dev.ScsiReadBuffer(out buffer, out _, 0, 61440, _dev.Timeout, out _, 0x01, 0x02);

                    if(success && !ArrayHelpers.ArrayIsNullOrEmpty(buffer))
                    {
                        mediaTest.ReadBuffer3CReadBufferData.Add(new CompressedBufferRead
                        {
                            CommandVariant   = "3c0102",
                            CompressedData   = CompressBuffer(buffer),
                            UncompressedSize = 61440
                        });
                    }
                });

                // Try variant 3c 02 00
                Spectre.ProgressSingleSpinner(ctx =>
                {
                    ctx.AddTask("Trying ReadBuffer 3C variant 3c 02 00").IsIndeterminate();

                    bool success = !_dev.ScsiReadBuffer(out buffer, out _, 0, 61440, _dev.Timeout, out _, 0x02, 0x00);

                    if(success && !ArrayHelpers.ArrayIsNullOrEmpty(buffer))
                    {
                        mediaTest.ReadBuffer3CReadBufferData.Add(new CompressedBufferRead
                        {
                            CommandVariant   = "3c0200",
                            CompressedData   = CompressBuffer(buffer),
                            UncompressedSize = 61440
                        });
                    }
                });
            }
        }

        if(tryMediaTekF106)
        {
            var triedLba0    = false;
            var triedLeadOut = false;

            Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(Localization.Core.Trying_MediaTek_READ_DRAM_command).IsIndeterminate();

                if(mediaType == "Audio CD" && mediaTest.SupportsReadCd == true)
                {
                    _dev.ReadCd(out _,
                                out _,
                                0,
                                2352,
                                1,
                                MmcSectorTypes.Cdda,
                                false,
                                false,
                                false,
                                MmcHeaderCodes.None,
                                true,
                                false,
                                MmcErrorField.None,
                                MmcSubchannel.None,
                                _dev.Timeout,
                                out _);

                    triedLba0 = true;
                }
                else if((mediaType.StartsWith("CD", StringComparison.OrdinalIgnoreCase) ||
                         mediaType == "Enhanced CD (aka E-CD, CD-Plus or CD+)") &&
                        mediaTest.SupportsReadCdRaw == true)
                {
                    _dev.ReadCd(out _,
                                out _,
                                0,
                                2352,
                                1,
                                MmcSectorTypes.AllTypes,
                                false,
                                false,
                                true,
                                MmcHeaderCodes.AllHeaders,
                                true,
                                true,
                                MmcErrorField.None,
                                MmcSubchannel.None,
                                _dev.Timeout,
                                out _);

                    triedLba0 = true;
                }
                else if((mediaType.StartsWith("CD", StringComparison.OrdinalIgnoreCase) ||
                         mediaType == "Enhanced CD (aka E-CD, CD-Plus or CD+)") &&
                        mediaTest.SupportsReadCd == true)
                {
                    _dev.ReadCd(out _,
                                out _,
                                0,
                                2048,
                                1,
                                MmcSectorTypes.AllTypes,
                                false,
                                false,
                                false,
                                MmcHeaderCodes.None,
                                true,
                                false,
                                MmcErrorField.None,
                                MmcSubchannel.None,
                                _dev.Timeout,
                                out _);

                    triedLba0 = true;
                }
                else if(mediaTest.SupportsRead6 == true)
                {
                    _dev.Read6(out _, out _, 0, 2048, _dev.Timeout, out _);
                    triedLba0 = true;
                }
                else if(mediaTest.SupportsRead10 == true)
                {
                    _dev.Read10(out _, out _, 0, false, true, false, false, 0, 2048, 0, 1, _dev.Timeout, out _);
                    triedLba0 = true;
                }
                else if(mediaTest.SupportsRead12 == true)
                {
                    _dev.Read12(out _, out _, 0, false, true, false, false, 0, 2048, 0, 1, false, _dev.Timeout, out _);

                    triedLba0 = true;
                }
                else if(mediaTest.SupportsRead16 == true)
                {
                    _dev.Read16(out _, out _, 0, false, true, false, 0, 2048, 0, 1, false, _dev.Timeout, out _);
                    triedLba0 = true;
                }

                if(!triedLba0) return;

                mediaTest.CanReadF1_06 =
                    !_dev.MediaTekReadDram(out buffer,
                                           out ReadOnlySpan<byte> localSense,
                                           0,
                                           0xB00,
                                           _dev.Timeout,
                                           out _);

                mediaTest.ReadF1_06Data = mediaTest.CanReadF1_06 == true ? buffer : localSense.ToArray();

                AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.CanReadF1_06);
            });

            Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(Localization.Core.Trying_MediaTek_READ_DRAM_command_for_Lead_Out).IsIndeterminate();

                if(!(mediaTest.Blocks > 0)) return;

                if(mediaType == "Audio CD" && mediaTest.SupportsReadCd == true)
                {
                    _dev.ReadCd(out _,
                                out _,
                                (uint)(mediaTest.Blocks + 1),
                                2352,
                                1,
                                MmcSectorTypes.Cdda,
                                false,
                                false,
                                false,
                                MmcHeaderCodes.None,
                                true,
                                false,
                                MmcErrorField.None,
                                MmcSubchannel.None,
                                _dev.Timeout,
                                out _);

                    triedLeadOut = true;
                }
                else if((mediaType.StartsWith("CD", StringComparison.OrdinalIgnoreCase) ||
                         mediaType == "Enhanced CD (aka E-CD, CD-Plus or CD+)") &&
                        mediaTest.SupportsReadCdRaw == true)
                {
                    _dev.ReadCd(out _,
                                out _,
                                (uint)(mediaTest.Blocks + 1),
                                2352,
                                1,
                                MmcSectorTypes.AllTypes,
                                false,
                                false,
                                true,
                                MmcHeaderCodes.AllHeaders,
                                true,
                                true,
                                MmcErrorField.None,
                                MmcSubchannel.None,
                                _dev.Timeout,
                                out _);

                    triedLeadOut = true;
                }
                else if((mediaType.StartsWith("CD", StringComparison.OrdinalIgnoreCase) ||
                         mediaType == "Enhanced CD (aka E-CD, CD-Plus or CD+)") &&
                        mediaTest.SupportsReadCd == true)
                {
                    _dev.ReadCd(out _,
                                out _,
                                (uint)(mediaTest.Blocks + 1),
                                2048,
                                1,
                                MmcSectorTypes.AllTypes,
                                false,
                                false,
                                false,
                                MmcHeaderCodes.None,
                                true,
                                false,
                                MmcErrorField.None,
                                MmcSubchannel.None,
                                _dev.Timeout,
                                out _);

                    triedLeadOut = true;
                }
                else if(mediaTest.SupportsRead6 == true)
                {
                    _dev.Read6(out _, out _, (uint)(mediaTest.Blocks + 1), 2048, _dev.Timeout, out _);
                    triedLeadOut = true;
                }
                else if(mediaTest.SupportsRead10 == true)
                {
                    _dev.Read10(out _,
                                out _,
                                0,
                                false,
                                true,
                                false,
                                false,
                                (uint)(mediaTest.Blocks + 1),
                                2048,
                                0,
                                1,
                                _dev.Timeout,
                                out _);

                    triedLeadOut = true;
                }
                else if(mediaTest.SupportsRead12 == true)
                {
                    _dev.Read12(out _,
                                out _,
                                0,
                                false,
                                true,
                                false,
                                false,
                                (uint)(mediaTest.Blocks + 1),
                                2048,
                                0,
                                1,
                                false,
                                _dev.Timeout,
                                out _);

                    triedLeadOut = true;
                }
                else if(mediaTest.SupportsRead16 == true)
                {
                    _dev.Read16(out _,
                                out _,
                                0,
                                false,
                                true,
                                false,
                                (ulong)(mediaTest.Blocks + 1),
                                2048,
                                0,
                                1,
                                false,
                                _dev.Timeout,
                                out _);

                    triedLeadOut = true;
                }

                if(!triedLeadOut) return;

                mediaTest.CanReadF1_06LeadOut =
                    !_dev.MediaTekReadDram(out buffer,
                                           out ReadOnlySpan<byte> localSense,
                                           0,
                                           0xB00,
                                           _dev.Timeout,
                                           out _);

                mediaTest.ReadF1_06LeadOutData = mediaTest.CanReadF1_06LeadOut == true ? buffer : localSense.ToArray();

                // This means it has returned the same as previous read, so not really lead-out.
                if(mediaTest.CanReadF1_06        == true &&
                   mediaTest.CanReadF1_06LeadOut == true &&
                   mediaTest.ReadF1_06Data.SequenceEqual(mediaTest.ReadF1_06LeadOutData))
                {
                    mediaTest.CanReadF1_06LeadOut  = false;
                    mediaTest.ReadF1_06LeadOutData = localSense.ToArray();
                }

                AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.CanReadF1_06LeadOut);
            });
        }

        // This is for checking multi-session support, and inter-session lead-in/out reading, as Enhanced CD are
        if(mediaType == "Enhanced CD (aka E-CD, CD-Plus or CD+)")
        {
            Spectre.ProgressSingleSpinner(ctx =>
            {
                ctx.AddTask(Localization.Core.Querying_CD_Full_TOC).IsIndeterminate();
                mediaTest.CanReadFullTOC = !_dev.ReadRawToc(out buffer, out _, 1, _dev.Timeout, out _);
            });

            AaruLogging.Debug(SCSI_MODULE_NAME, Localization.Core.Sense_equals_0, !mediaTest.CanReadFullTOC);

            mediaTest.FullTocData = buffer;

            if(mediaTest.CanReadFullTOC == true)
            {
                FullTOC.CDFullTOC? decodedTocNullable = FullTOC.Decode(buffer);

                mediaTest.CanReadFullTOC = decodedTocNullable.HasValue;

                if(mediaTest.CanReadFullTOC == true)
                {
                    FullTOC.CDFullTOC decodedToc = decodedTocNullable.Value;

                    if(!decodedToc.TrackDescriptors.Any(static t => t.SessionNumber > 1))
                    {
                        AaruLogging.Error(Localization.Core
                                                      .Could_not_find_second_session_Have_you_inserted_the_correct_type_of_disc);

                        return null;
                    }

                    FullTOC.TrackDataDescriptor firstSessionLeadOutTrack =
                        decodedToc.TrackDescriptors.FirstOrDefault(static t => t is { SessionNumber: 1, POINT: 0xA2 });

                    FullTOC.TrackDataDescriptor secondSessionFirstTrack =
                        decodedToc.TrackDescriptors.FirstOrDefault(static t => t is
                                                                               {
                                                                                   SessionNumber: > 1, POINT: <= 99
                                                                               });

                    if(firstSessionLeadOutTrack.SessionNumber == 0 || secondSessionFirstTrack.SessionNumber == 0)
                    {
                        AaruLogging.Error(Localization.Core
                                                      .Could_not_find_second_session_Have_you_inserted_the_correct_type_of_disc);

                        return null;
                    }

                    AaruLogging.Debug(SCSI_MODULE_NAME,
                                      Localization.Core.First_session_Lead_Out_starts_at_0_1_2,
                                      firstSessionLeadOutTrack.PMIN,
                                      firstSessionLeadOutTrack.PSEC,
                                      firstSessionLeadOutTrack.PFRAME);

                    AaruLogging.Debug(SCSI_MODULE_NAME,
                                      Localization.Core.Second_session_starts_at_0_1_2,
                                      secondSessionFirstTrack.PMIN,
                                      secondSessionFirstTrack.PSEC,
                                      secondSessionFirstTrack.PFRAME);

                    // MSF to LBA (-150), then skip Lead-Out pre-gap (+150)
                    var firstSessionLeadOutLba = (uint)(firstSessionLeadOutTrack.PMIN * 60 * 75 +
                                                        firstSessionLeadOutTrack.PSEC * 75      +
                                                        firstSessionLeadOutTrack.PFRAME);

                    // Skip second session track pre-gap
                    var secondSessionLeadInLba = (uint)(secondSessionFirstTrack.PMIN * 60 * 75 +
                                                        secondSessionFirstTrack.PSEC * 75      +
                                                        secondSessionFirstTrack.PFRAME -
                                                        300);

                    Spectre.ProgressSingleSpinner(ctx =>
                    {
                        ctx.AddTask(Localization.Core.Trying_SCSI_READ_CD_in_first_session_Lead_Out).IsIndeterminate();

                        mediaTest.CanReadingIntersessionLeadOut = !_dev.ReadCd(out buffer,
                                                                               out _,
                                                                               firstSessionLeadOutLba,
                                                                               2448,
                                                                               1,
                                                                               MmcSectorTypes.AllTypes,
                                                                               false,
                                                                               false,
                                                                               true,
                                                                               MmcHeaderCodes.AllHeaders,
                                                                               true,
                                                                               true,
                                                                               MmcErrorField.None,
                                                                               MmcSubchannel.Raw,
                                                                               _dev.Timeout,
                                                                               out _);

                        if(mediaTest.CanReadingIntersessionLeadOut != false) return;

                        mediaTest.CanReadingIntersessionLeadOut = !_dev.ReadCd(out buffer,
                                                                               out _,
                                                                               firstSessionLeadOutLba,
                                                                               2368,
                                                                               1,
                                                                               MmcSectorTypes.AllTypes,
                                                                               false,
                                                                               false,
                                                                               true,
                                                                               MmcHeaderCodes.AllHeaders,
                                                                               true,
                                                                               true,
                                                                               MmcErrorField.None,
                                                                               MmcSubchannel.Q16,
                                                                               _dev.Timeout,
                                                                               out _);

                        if(mediaTest.CanReadingIntersessionLeadOut == false)
                        {
                            mediaTest.CanReadingIntersessionLeadOut = !_dev.ReadCd(out buffer,
                                                                          out _,
                                                                          firstSessionLeadOutLba,
                                                                          2352,
                                                                          1,
                                                                          MmcSectorTypes.AllTypes,
                                                                          false,
                                                                          false,
                                                                          true,
                                                                          MmcHeaderCodes.AllHeaders,
                                                                          true,
                                                                          true,
                                                                          MmcErrorField.None,
                                                                          MmcSubchannel.None,
                                                                          _dev.Timeout,
                                                                          out _);
                        }
                    });

                    AaruLogging.Debug(SCSI_MODULE_NAME,
                                      Localization.Core.Sense_equals_0,
                                      !mediaTest.CanReadingIntersessionLeadOut);

                    mediaTest.IntersessionLeadOutData = buffer;

                    Spectre.ProgressSingleSpinner(ctx =>
                    {
                        ctx.AddTask(Localization.Core.Trying_SCSI_READ_CD_in_second_session_Lead_In).IsIndeterminate();

                        mediaTest.CanReadingIntersessionLeadIn = !_dev.ReadCd(out buffer,
                                                                              out _,
                                                                              secondSessionLeadInLba,
                                                                              2448,
                                                                              1,
                                                                              MmcSectorTypes.AllTypes,
                                                                              false,
                                                                              false,
                                                                              true,
                                                                              MmcHeaderCodes.AllHeaders,
                                                                              true,
                                                                              true,
                                                                              MmcErrorField.None,
                                                                              MmcSubchannel.Raw,
                                                                              _dev.Timeout,
                                                                              out _);

                        if(mediaTest.CanReadingIntersessionLeadIn != false) return;

                        mediaTest.CanReadingIntersessionLeadIn = !_dev.ReadCd(out buffer,
                                                                              out _,
                                                                              secondSessionLeadInLba,
                                                                              2368,
                                                                              1,
                                                                              MmcSectorTypes.AllTypes,
                                                                              false,
                                                                              false,
                                                                              true,
                                                                              MmcHeaderCodes.AllHeaders,
                                                                              true,
                                                                              true,
                                                                              MmcErrorField.None,
                                                                              MmcSubchannel.Q16,
                                                                              _dev.Timeout,
                                                                              out _);

                        if(mediaTest.CanReadingIntersessionLeadIn == false)
                        {
                            mediaTest.CanReadingIntersessionLeadIn = !_dev.ReadCd(out buffer,
                                                                         out _,
                                                                         secondSessionLeadInLba,
                                                                         2352,
                                                                         1,
                                                                         MmcSectorTypes.AllTypes,
                                                                         false,
                                                                         false,
                                                                         true,
                                                                         MmcHeaderCodes.AllHeaders,
                                                                         true,
                                                                         true,
                                                                         MmcErrorField.None,
                                                                         MmcSubchannel.None,
                                                                         _dev.Timeout,
                                                                         out _);
                        }
                    });

                    AaruLogging.Debug(SCSI_MODULE_NAME,
                                      Localization.Core.Sense_equals_0,
                                      !mediaTest.CanReadingIntersessionLeadIn);

                    mediaTest.IntersessionLeadInData = buffer;
                }
            }
        }

        mediaTest.Blocks = null;

        return mediaTest;
    }
}