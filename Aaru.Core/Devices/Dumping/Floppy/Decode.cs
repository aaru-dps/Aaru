// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Decode.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Decodes a floppy dump's flux into bitstreams, sectors or both, in the
//     same image, when the user asks for it.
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
using System.IO;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Images;
using Aaru.Localization;

namespace Aaru.Core.Devices.Dumping;

partial class Dump
{
    /// <summary>The decode running after a floppy dump, to stop it with the dump</summary>
    volatile Image.Decode _floppyDecode;

    /// <summary>Whether the user asked to decode the floppy dump's flux after dumping</summary>
    bool FloppyDecodeAsked => _floppy.DecodeBitstreams || _floppy.DecodeSectors;

    /// <summary>
    ///     Decodes the flux just dumped into bitstreams, sectors or both, in the same image: only AaruFormat holds them
    ///     all. The flux image is moved aside and read, a new image with the flux and what was decoded takes its place,
    ///     and the flux image is put back if that fails, so the dump is never lost.
    /// </summary>
    void DecodeFloppy()
    {
        string fluxPath = _outputPath + ".flux.tmp";

        if(File.Exists(fluxPath))
        {
            ErrorMessage?.Invoke(string.Format(Localization.Core.Floppy_decode_0_exists_not_decoding_WithMarkup,
                                               fluxPath));

            return;
        }

        UpdateStatus?.Invoke(Localization.Core.Floppy_decoding_flux_dumped_WithMarkup);

        File.Move(_outputPath, fluxPath);

        AaruFormat  input   = new();
        ErrorNumber errno   = ErrorNumber.CannotOpenFile;
        bool        decoded = false;

        try
        {
            IFilter filter = PluginRegister.Singleton.GetFilter(fluxPath);

            if(filter is not null) errno = input.Open(filter);

            if(errno == ErrorNumber.NoError)
            {
                // The drive is in the flux image's dump hardware already
                Image.Decode decode = new(input, new AaruFormat(), _outputPath, _formatOptions,
                                          _floppy.DecodeBitstreams, _floppy.DecodeSectors, true, false,
                                          _floppy.Recovery, null, null, null);

                long progress = 0;

                decode.UpdateStatus         += text => UpdateStatus?.Invoke(text);
                decode.ErrorMessage         += text => ErrorMessage?.Invoke(text);
                decode.StoppingErrorMessage += text => ErrorMessage?.Invoke(text);
                decode.InitProgress         += () => InitProgress?.Invoke();
                decode.EndProgress          += () => EndProgress?.Invoke();

                // Tracks are decoded many at a time: the progress shown only goes forward
                decode.UpdateProgress += (text, current, maximum) =>
                {
                    lock(decode)
                    {
                        if(current < progress && current > 1) return;

                        progress = current;
                        UpdateProgress?.Invoke(text, current, maximum);
                    }
                };

                _floppyDecode = decode;

                if(!_aborted) errno = decode.Start();

                decoded = errno == ErrorNumber.NoError && !_aborted && File.Exists(_outputPath);
            }
        }
        catch(Exception ex)
        {
            ErrorMessage?.Invoke(ex.Message);
        }
        finally
        {
            _floppyDecode = null;
            input.Close();
        }

        if(decoded)
        {
            File.Delete(fluxPath);
            UpdateStatus?.Invoke(Localization.Core.Floppy_decoded_into_image_WithMarkup);

            return;
        }

        // What was decoded is incomplete: the flux image is the dump
        if(File.Exists(_outputPath)) File.Delete(_outputPath);

        File.Move(fluxPath, _outputPath);

        ErrorMessage?.Invoke(Localization.Core.Floppy_not_decoded_flux_kept_WithMarkup);
    }
}