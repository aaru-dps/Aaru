// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DecodeOptions.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI data models.
//
// --[ Description ] ----------------------------------------------------------
//
//     What the decode window asks for, and how it becomes an image decode.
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

using System.Collections.Generic;
using System.Globalization;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Core;
using Aaru.Flux.Recovery;
using Aaru.Images;
using Aaru.Localization;
using Decode = Aaru.Core.Image.Decode;

namespace Aaru.Gui.Models;

/// <summary>What an input image holds and what an output format can hold, as far as a decode is concerned</summary>
/// <param name="InputHasFlux">The input holds flux captures</param>
/// <param name="InputHasBitstreams">The input holds bitstreams</param>
/// <param name="OutputHoldsBitstreams">The output format stores bitstreams</param>
/// <param name="OutputHoldsFlux">The output format stores flux captures</param>
/// <param name="OutputHoldsSectors">The output format stores the sectors a decode makes (AaruFormat only)</param>
internal readonly record struct DecodeCapabilities(bool InputHasFlux, bool InputHasBitstreams,
                                                   bool OutputHoldsBitstreams, bool OutputHoldsFlux,
                                                   bool OutputHoldsSectors)
{
    /// <summary>The input can be decoded: it holds flux captures or bitstreams</summary>
    public bool InputDecodable => InputHasFlux || InputHasBitstreams;

    /// <summary>The output format can hold at least one of the layers a decode writes</summary>
    public bool OutputUseful => OutputHoldsBitstreams || OutputHoldsFlux || OutputHoldsSectors;

    /// <summary>Why the bitstreams cannot be made, <c>null</c> if they can</summary>
    public string BitstreamsReason
    {
        get
        {
            // An input of bitstreams is decoded into sectors: its bitstreams are kept, not made again
            if(!InputHasFlux) return UI.Decode_input_is_bitstreams_keep_them_instead;

            return OutputHoldsBitstreams ? null : UI.Decode_output_cannot_hold_bitstreams;
        }
    }

    /// <summary>Why the sectors cannot be made, <c>null</c> if they can</summary>
    public string SectorsReason => OutputHoldsSectors ? null : UI.Decode_sectors_need_AaruFormat;

    /// <summary>Why the input's flux captures cannot be kept, <c>null</c> if they can</summary>
    public string KeepFluxReason
    {
        get
        {
            if(!InputHasFlux) return UI.Decode_input_has_no_flux_to_keep;

            return OutputHoldsFlux ? null : UI.Decode_output_cannot_hold_flux;
        }
    }

    /// <summary>Why the input's bitstreams cannot be kept, <c>null</c> if they can</summary>
    public string KeepBitstreamReason
    {
        get
        {
            if(!InputHasBitstreams) return UI.Decode_input_has_no_bitstreams_to_keep;

            return OutputHoldsBitstreams ? null : UI.Decode_output_cannot_hold_bitstreams;
        }
    }

    /// <summary>What an input and an output format are capable of</summary>
    /// <param name="input">Input image</param>
    /// <param name="output">Output format, <c>null</c> if none is chosen</param>
    /// <returns>The capabilities</returns>
    public static DecodeCapabilities Of(IBaseImage input, IBaseWritableImage output) =>
        new(DecodeOptions.HasFlux(input), DecodeOptions.HasBitstreams(input), output is IWritableBitstreamImage,
            output is IWritableFluxImage, output is AaruFormat);
}

/// <summary>
///     The choices of the decode window, the same as the options of <c>aaru image decode</c>, and their mapping to
///     <see cref="Decode" />. Plan R42.
/// </summary>
internal sealed class DecodeOptions
{
    /// <summary>Make bitstreams from the flux captures</summary>
    public bool Bitstreams { get; set; }

    /// <summary>Decode into sectors</summary>
    public bool Sectors { get; set; }

    /// <summary>Write the input's flux captures too</summary>
    public bool KeepFlux { get; set; }

    /// <summary>Write the input's bitstreams too</summary>
    public bool KeepBitstream { get; set; }

    /// <summary>Vote the failed reads of a sector, off unless asked for</summary>
    public bool Voting { get; set; }

    /// <summary>Splice parts of several revolutions, off unless asked for</summary>
    public bool Splice { get; set; }

    /// <summary>Repair sectors with their check, off unless asked for</summary>
    public bool Repair { get; set; }

    /// <summary>Repair also the sectors whose check is weak, implies <see cref="Repair" /></summary>
    public bool RepairWeakChecks { get; set; }

    /// <summary>Sequence detection on the revolutions with sectors not read yet</summary>
    public bool SequenceDetection { get; set; } = true;

    /// <summary>Highest chance of being wrong a reconstructed sector may have to be kept</summary>
    public double RiskThreshold { get; set; } = RecoveryOptions.CALIBRATED_RISK_THRESHOLD;

    /// <summary>Manufacturer of the drive that captured the flux</summary>
    public string DriveManufacturer { get; set; }

    /// <summary>Model of the drive that captured the flux</summary>
    public string DriveModel { get; set; }

    /// <summary>Serial number of the drive that captured the flux</summary>
    public string DriveSerialNumber { get; set; }

    /// <summary>Size of the drive that captured the flux</summary>
    public FloppyDriveType DriveType { get; set; } = FloppyDriveType.Unknown;

    /// <summary>Options of the output format, as <c>name=value,name=value</c></summary>
    public string OutputOptions { get; set; }

    /// <summary>Path of the image to write</summary>
    public string OutputPath { get; set; }

    /// <summary>Whether an image holds flux captures</summary>
    /// <param name="image">Image</param>
    /// <returns><c>true</c> if it holds any</returns>
    public static bool HasFlux(IBaseImage image) => image is IFluxImage flux                                       &&
                                                    flux.GetAllFluxCaptures(out List<FluxCapture> captures) ==
                                                    ErrorNumber.NoError                                        &&
                                                    captures is { Count: > 0 };

    /// <summary>Whether an image holds bitstreams</summary>
    /// <param name="image">Image</param>
    /// <returns><c>true</c> if it holds any</returns>
    public static bool HasBitstreams(IBaseImage image) =>
        image is IBitstreamImage bits                                                   &&
        bits.GetAllBitstreams(out List<BitstreamInfo> bitstreams) == ErrorNumber.NoError &&
        bitstreams is { Count: > 0 };

    /// <summary>Whether the window is offered for an image: it holds flux captures or bitstreams</summary>
    /// <param name="image">Image</param>
    /// <returns><c>true</c> if it can be decoded</returns>
    public static bool CanDecode(IBaseImage image) => HasFlux(image) || HasBitstreams(image);

    /// <summary>Reads a risk threshold as the user typed it</summary>
    /// <param name="text">Text, with the invariant or the current culture's decimal separator</param>
    /// <param name="risk">The risk, if the text is one</param>
    /// <returns><c>true</c> if it is a number greater than 0 and less than 1</returns>
    public static bool TryParseRisk(string text, out double risk)
    {
        risk = 0;

        if(string.IsNullOrWhiteSpace(text)) return false;

        bool parsed = double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out risk) ||
                      double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture,   out risk);

        return parsed && IsValidRisk(risk);
    }

    /// <summary>Whether a risk threshold is accepted: greater than 0 and less than 1</summary>
    /// <param name="risk">Risk threshold</param>
    /// <returns><c>true</c> if it is</returns>
    public static bool IsValidRisk(double risk) => risk is > 0 and < 1;

    /// <summary>
    ///     Whether a risk threshold is above the one the engine was calibrated up to and a technique is on, so
    ///     reconstructed sectors are wrong more often than their risk says
    /// </summary>
    public bool RiskAboveCalibrated =>
        RiskThreshold > RecoveryOptions.CALIBRATED_RISK_THRESHOLD && (Voting || Splice || Repair || RepairWeakChecks);

    /// <summary>What was asked, but cannot be done: what the command would refuse before decoding</summary>
    /// <param name="capabilities">What the input holds and the output can hold</param>
    /// <returns>The reason it cannot be done, or <c>null</c></returns>
    public string Validate(DecodeCapabilities capabilities)
    {
        if(!Bitstreams && !Sectors) return UI.Decode_choose_bitstreams_sectors_or_both;

        if(!IsValidRisk(RiskThreshold)) return UI.Risk_threshold_must_be_between_0_and_1;

        if(!capabilities.InputDecodable) return UI.Decode_input_has_no_flux_nor_bitstreams;

        if(Bitstreams && capabilities.BitstreamsReason != null) return capabilities.BitstreamsReason;

        if(Bitstreams && KeepBitstream) return UI.Decode_bitstreams_made_or_kept_not_both;

        if(KeepBitstream && capabilities.KeepBitstreamReason != null) return capabilities.KeepBitstreamReason;

        if(Sectors && capabilities.SectorsReason != null) return capabilities.SectorsReason;

        if(KeepFlux && capabilities.KeepFluxReason != null) return capabilities.KeepFluxReason;

        return null;
    }

    /// <summary>The recovery engine's switches; techniques that can keep a wrong sector are off unless asked</summary>
    /// <returns>The recovery options</returns>
    public RecoveryOptions ToRecovery() => new()
    {
        Voting            = Voting,
        Splice            = Splice,
        Repair            = Repair || RepairWeakChecks,
        RepairWeakChecks  = RepairWeakChecks,
        SequenceDetection = SequenceDetection,
        RiskThreshold     = RiskThreshold
    };

    /// <summary>The options of the output format</summary>
    /// <returns>Name and value of each</returns>
    public Dictionary<string, string> ParseOutputOptions() => Options.Parse(OutputOptions);

    /// <summary>Creates the decode these options ask for</summary>
    /// <param name="input">Input image</param>
    /// <param name="output">Output format, not yet created</param>
    /// <returns>The decode, to be checked with <see cref="Decode.Check" /> before it is started</returns>
    public Decode CreateDecode(IBaseImage input, IBaseWritableImage output) =>
        new(input, output, OutputPath, ParseOutputOptions(), Bitstreams, Sectors, KeepFlux, KeepBitstream,
            ToRecovery(), DriveManufacturer, DriveModel, DriveSerialNumber, DriveType);
}