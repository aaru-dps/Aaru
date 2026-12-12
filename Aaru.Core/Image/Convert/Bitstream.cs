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

        BitstreamImageCapabilities can = output.BitstreamCapabilities;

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

            error = input.ReadBitstream(bitstream.Head,
                                        bitstream.Track,
                                        bitstream.SubTrack,
                                        out BitstreamInfo info,
                                        out byte[] bits,
                                        out uint[] index);

            string reason = error.ToString();

            if(error == ErrorNumber.NoError)
            {
                // Only what the output can store is read; the losses were already reported
                byte[]             weak       = null;
                BitstreamCellRun[] cellTimes  = null;
                BitstreamSource[]  sources    = null;
                string             provenance = null;

                if(can.HasFlag(BitstreamImageCapabilities.CanStoreWeakMasks) &&
                   input.ReadBitstreamWeakMask(info.Head, info.Track, info.SubTrack, out byte[] mask) ==
                   ErrorNumber.NoError)
                    weak = mask;

                if(input.ReadBitstreamCellTimes(info.Head, info.Track, info.SubTrack, out BitstreamCellRun[] runs) ==
                   ErrorNumber.NoError)
                    cellTimes = runs;

                if(can.HasFlag(BitstreamImageCapabilities.CanStoreSources) &&
                   input.ReadBitstreamSources(info.Head, info.Track, info.SubTrack, out BitstreamSource[] from) ==
                   ErrorNumber.NoError)
                    sources = from;

                if(input.ReadBitstreamProvenance(info.Head, info.Track, info.SubTrack, out string made) ==
                   ErrorNumber.NoError)
                    provenance = made;

                if(!can.HasFlag(BitstreamImageCapabilities.CanStoreWriteSplice))
                {
                    info.Flags       &= ~BitstreamFlags.HasWriteSplice;
                    info.WriteSplice =  0;
                }

                error = output.WriteBitstream(info, bits, index, weak, cellTimes, sources, provenance);

                if(error == ErrorNumber.NoError) continue;

                reason = output.ErrorMessage ?? error.ToString();
            }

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