using System.Collections.Generic;
using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Localization;

namespace Aaru.Core.Image;

public partial class Convert
{
    /// <summary>Copies every bitstream, with what the output format can store of it.</summary>
    /// <remarks>
    ///     A bitstream the output format refuses stops the conversion, unless forced: the format cannot hold that track,
    ///     as an extra-density track in HFE.
    /// </remarks>
    ErrorNumber ConvertBitstreams(IBitstreamImage input, IWritableBitstreamImage output)
    {
        ErrorNumber error = input.GetAllBitstreams(out List<BitstreamInfo> bitstreams);

        if(error != ErrorNumber.NoError) return error;

        if(bitstreams is null || bitstreams.Count == 0) return ErrorNumber.NoError;

        bitstreams = bitstreams.OrderBy(static b => b.Track).ThenBy(static b => b.Head).ThenBy(static b => b.SubTrack)
                               .ToList();

        InitProgress?.Invoke();

        for(int i = 0; i < bitstreams.Count; i++)
        {
            if(_aborted) break;

            BitstreamInfo bitstream = bitstreams[i];

            UpdateProgress?.Invoke(string.Format(UI.Converting_bitstream_of_track_0_head_1,
                                                 bitstream.Track,
                                                 bitstream.Head),
                                   i + 1,
                                   bitstreams.Count);

            error = BitstreamCopy.Copy(input, bitstream, output, out string reason);

            if(error == ErrorNumber.NoError) continue;

            if(!_force)
            {
                StoppingErrorMessage?.Invoke(string.Format(UI.Could_not_convert_bitstream_of_track_0_head_1_2,
                                                           bitstream.Track,
                                                           bitstream.Head,
                                                           reason) +
                                             System.Environment.NewLine +
                                             UI.If_you_dont_care_use_force_option);

                EndProgress?.Invoke();

                return error;
            }

            ErrorMessage?.Invoke(string.Format(UI.Could_not_convert_bitstream_of_track_0_head_1_2,
                                               bitstream.Track,
                                               bitstream.Head,
                                               reason));
        }

        EndProgress?.Invoke();

        return ErrorNumber.NoError;
    }
}