using System;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Localization;

namespace Aaru.Core.Image;

public partial class Convert
{
    /// <summary>
    ///     Configures output format for tape image handling
    ///     Calls SetTape() on output to initialize tape mode if both input and output support tapes
    /// </summary>
    /// <returns>Error if tape mode initialization fails</returns>
    ErrorNumber SetupTapeImage(ITapeImage inputTape, IWritableTapeImage outputTape)
    {
        if(_aborted || inputTape?.IsTape != true || outputTape == null) return ErrorNumber.NoError;

        bool ret = outputTape.SetTape();

        // Cannot set image to tape mode
        if(ret) return ErrorNumber.NoError;

        StoppingErrorMessage?.Invoke(UI.Error_setting_output_image_in_tape_mode +
                                     Environment.NewLine                        +
                                     _outputImage.ErrorMessage);

        return ErrorNumber.WriteError;
    }
}