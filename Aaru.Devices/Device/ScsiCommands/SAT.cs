// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : SAT.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : SCSI commands.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains SCSI / ATA Translation (SAT) ATA PASS-THROUGH commands.
//
// --[ License ] --------------------------------------------------------------
//
//     This library is free software; you can redistribute it and/or modify
//     it under the terms of the GNU Lesser General Public License as
//     published by the Free Software Foundation; either version 2.1 of the
//     License, or (at your option) any later version.
//
//     This library is distributed in the hope that it will be useful, but
//     WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU
//     Lesser General Public License for more details.
//
//     You should have received a copy of the GNU Lesser General Public
//     License along with this library; if not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;
using Aaru.Decoders.ATA;
using Aaru.Logging;

namespace Aaru.Devices;

public partial class Device
{
    /// <summary>
    ///     Sends an ATA command wrapped in a SCSI ATA PASS-THROUGH (16) command, as defined by SCSI / ATA Translation
    ///     (SAT), using CHS addressing
    /// </summary>
    /// <returns>
    ///     <c>true</c> if the command failed and <paramref name="errorRegisters" /> contains the error
    ///     registers.
    /// </returns>
    /// <param name="registers">ATA registers.</param>
    /// <param name="errorRegisters">Status/error registers.</param>
    /// <param name="protocol">ATA Protocol.</param>
    /// <param name="transferRegister">Indicates which register indicates the transfer length</param>
    /// <param name="buffer">Buffer for ATA/ATAPI command response</param>
    /// <param name="timeout">Timeout in seconds</param>
    /// <param name="transferBlocks">
    ///     If set to <c>true</c>, transfer is indicated in blocks, otherwise, it is indicated in
    ///     bytes.
    /// </param>
    /// <param name="duration">Time it took to execute the command in milliseconds</param>
    public bool SatAtaPassThrough16(AtaRegistersChs registers, out AtaErrorRegistersChs errorRegisters,
                                    AtaProtocol protocol, AtaTransferRegister transferRegister, ref byte[] buffer,
                                    uint timeout, bool transferBlocks, out double duration)
    {
        var cdb = new byte[16];
        cdb[0]  = (byte)ScsiCommands.AtaPassThrough16;
        cdb[1]  = (byte)((byte)protocol << 1 & 0x1E);
        cdb[2]  = SatFlags(protocol, transferRegister, transferBlocks);
        cdb[4]  = registers.Feature;
        cdb[6]  = registers.SectorCount;
        cdb[8]  = registers.Sector;
        cdb[10] = registers.CylinderLow;
        cdb[12] = registers.CylinderHigh;
        cdb[13] = registers.DeviceHead;
        cdb[14] = registers.Command;

        return SendSatCommand(cdb, out errorRegisters, protocol, ref buffer, timeout, out duration);
    }

    /// <summary>
    ///     Sends an ATA command wrapped in a SCSI ATA PASS-THROUGH (12) command, as defined by SCSI / ATA Translation
    ///     (SAT), using CHS addressing
    /// </summary>
    /// <remarks>
    ///     The ATA PASS-THROUGH (12) operation code (A1h) is the same as MMC BLANK. A bridge or device that does not
    ///     implement SAT may interpret this command as a request to blank the inserted media. Make sure no media is
    ///     inserted in MMC devices before sending it.
    /// </remarks>
    /// <returns>
    ///     <c>true</c> if the command failed and <paramref name="errorRegisters" /> contains the error
    ///     registers.
    /// </returns>
    /// <param name="registers">ATA registers.</param>
    /// <param name="errorRegisters">Status/error registers.</param>
    /// <param name="protocol">ATA Protocol.</param>
    /// <param name="transferRegister">Indicates which register indicates the transfer length</param>
    /// <param name="buffer">Buffer for ATA/ATAPI command response</param>
    /// <param name="timeout">Timeout in seconds</param>
    /// <param name="transferBlocks">
    ///     If set to <c>true</c>, transfer is indicated in blocks, otherwise, it is indicated in
    ///     bytes.
    /// </param>
    /// <param name="duration">Time it took to execute the command in milliseconds</param>
    public bool SatAtaPassThrough12(AtaRegistersChs registers, out AtaErrorRegistersChs errorRegisters,
                                    AtaProtocol protocol, AtaTransferRegister transferRegister, ref byte[] buffer,
                                    uint timeout, bool transferBlocks, out double duration)
    {
        var cdb = new byte[12];
        cdb[0] = (byte)ScsiCommands.AtaPassThrough;
        cdb[1] = (byte)((byte)protocol << 1 & 0x1E);
        cdb[2] = SatFlags(protocol, transferRegister, transferBlocks);
        cdb[3] = registers.Feature;
        cdb[4] = registers.SectorCount;
        cdb[5] = registers.Sector;
        cdb[6] = registers.CylinderLow;
        cdb[7] = registers.CylinderHigh;
        cdb[8] = registers.DeviceHead;
        cdb[9] = registers.Command;

        return SendSatCommand(cdb, out errorRegisters, protocol, ref buffer, timeout, out duration);
    }

    /// <summary>
    ///     Sends the ATA IDENTIFY PACKET DEVICE command to the device wrapped in a SCSI ATA PASS-THROUGH command, as
    ///     defined by SCSI / ATA Translation (SAT)
    /// </summary>
    /// <remarks>
    ///     When <paramref name="use12" /> is <c>true</c> see the remarks in
    ///     <see cref="SatAtaPassThrough12" /> about MMC BLANK.
    /// </remarks>
    /// <returns>
    ///     <c>true</c> if the command failed and <paramref name="statusRegisters" /> contains the error
    ///     registers.
    /// </returns>
    /// <param name="use12">
    ///     If set to <c>true</c>, uses ATA PASS-THROUGH (12), otherwise uses ATA PASS-THROUGH
    ///     (16).
    /// </param>
    /// <param name="buffer">Buffer.</param>
    /// <param name="statusRegisters">Status registers.</param>
    /// <param name="timeout">Timeout.</param>
    /// <param name="duration">Duration.</param>
    public bool SatAtapiIdentify(bool use12, out byte[] buffer, out AtaErrorRegistersChs statusRegisters,
                                 uint timeout, out double duration)
    {
        buffer = new byte[512];

        var registers = new AtaRegistersChs
        {
            Command     = (byte)AtaCommands.IdentifyPacketDevice,
            SectorCount = 1
        };

        bool sense = use12
                         ? SatAtaPassThrough12(registers,
                                               out statusRegisters,
                                               AtaProtocol.PioIn,
                                               AtaTransferRegister.SectorCount,
                                               ref buffer,
                                               timeout,
                                               true,
                                               out duration)
                         : SatAtaPassThrough16(registers,
                                               out statusRegisters,
                                               AtaProtocol.PioIn,
                                               AtaTransferRegister.SectorCount,
                                               ref buffer,
                                               timeout,
                                               true,
                                               out duration);

        AaruLogging.Debug(SCSI_MODULE_NAME,
                          Localization.IDENTIFY_PACKET_DEVICE_through_ATA_PASS_THROUGH_1_took_0_ms,
                          duration,
                          use12 ? 12 : 16);

        return sense;
    }

    static byte SatFlags(AtaProtocol protocol, AtaTransferRegister transferRegister, bool transferBlocks)
    {
        byte flags = 0;

        if(transferRegister != AtaTransferRegister.NoTransfer && protocol != AtaProtocol.NonData)
        {
            if(protocol is AtaProtocol.PioIn or AtaProtocol.UDmaIn) flags |= 0x08;

            if(transferBlocks) flags |= 0x04;

            flags |= (byte)((int)transferRegister & 0x03);
        }

        // CK_COND, request the ATA registers to be returned in sense data
        flags |= 0x20;

        return flags;
    }

    bool SendSatCommand(Span<byte> cdb, out AtaErrorRegistersChs errorRegisters, AtaProtocol protocol,
                        ref byte[] buffer, uint timeout, out double duration)
    {
        if(timeout == 0) timeout = Timeout > 0 ? Timeout : 15;

        errorRegisters = new AtaErrorRegistersChs();
        duration       = 0;

        if(buffer == null) return true;

        ScsiDirection direction = protocol switch
                                  {
                                      AtaProtocol.PioIn or AtaProtocol.UDmaIn   => ScsiDirection.In,
                                      AtaProtocol.PioOut or AtaProtocol.UDmaOut => ScsiDirection.Out,
                                      _                                         => ScsiDirection.Unspecified
                                  };

        LastError = SendScsiCommand(cdb, ref buffer, timeout, direction, out duration, out bool sense);
        Error     = LastError != 0;

        if(!ParseSatReturn(ref errorRegisters)) return sense;

        return errorRegisters.Error != 0 || (errorRegisters.Status & 0xA5) != 0;
    }

    /// <summary>Parses the ATA registers returned in SCSI sense data by a SAT device</summary>
    /// <returns><c>true</c> if ATA registers were found in sense data</returns>
    bool ParseSatReturn(ref AtaErrorRegistersChs errorRegisters)
    {
        if(SenseBuffer is not { Length: >= 18 }) return false;

        switch(SenseBuffer[0] & 0x7F)
        {
            // Descriptor format, ATA Status Return descriptor
            case 0x72 or 0x73:
                if(SenseBuffer.Length < 22 || SenseBuffer[8] != 0x09 || SenseBuffer[9] != 0x0C) return false;

                errorRegisters.Error        = SenseBuffer[11];
                errorRegisters.SectorCount  = SenseBuffer[13];
                errorRegisters.Sector       = SenseBuffer[15];
                errorRegisters.CylinderLow  = SenseBuffer[17];
                errorRegisters.CylinderHigh = SenseBuffer[19];
                errorRegisters.DeviceHead   = SenseBuffer[20];
                errorRegisters.Status       = SenseBuffer[21];

                return true;

            // Fixed format, ATA PASS-THROUGH INFORMATION AVAILABLE
            case 0x70 or 0x71:
                if(SenseBuffer[12] != 0x00 || SenseBuffer[13] != 0x1D) return false;

                errorRegisters.Error        = SenseBuffer[3];
                errorRegisters.Status       = SenseBuffer[4];
                errorRegisters.DeviceHead   = SenseBuffer[5];
                errorRegisters.SectorCount  = SenseBuffer[6];
                errorRegisters.Sector       = SenseBuffer[9];
                errorRegisters.CylinderLow  = SenseBuffer[10];
                errorRegisters.CylinderHigh = SenseBuffer[11];

                return true;
            default:
                return false;
        }
    }
}