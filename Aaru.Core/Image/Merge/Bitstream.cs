using System;
using System.Collections.Generic;
using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Localization;

namespace Aaru.Core.Image;

public sealed partial class Merger
{
    /// <summary>
    ///     Merges the bitstreams, one per track: the primary image's, and the secondary image's for the tracks the primary
    ///     has none of.
    /// </summary>
    /// <remarks>Which of two bitstreams of a track is better is told by decoding them, which is not done here.</remarks>
    ErrorNumber MergeBitstreams(IBitstreamImage primary, IBitstreamImage secondary, IWritableBitstreamImage output)
    {
        Dictionary<(uint head, ushort track, byte subTrack), (IBitstreamImage image, BitstreamInfo info)> chosen = [];

        foreach(IBitstreamImage image in new[] { secondary, primary })
        {
            if(image is null) continue;

            ErrorNumber error = image.GetAllBitstreams(out List<BitstreamInfo> list);

            if(error != ErrorNumber.NoError) return error;

            // The primary image goes last, so its bitstreams win
            foreach(BitstreamInfo info in list ?? []) chosen[(info.Head, info.Track, info.SubTrack)] = (image, info);
        }

        List<(IBitstreamImage image, BitstreamInfo info)> ordered = chosen.OrderBy(static c => c.Key.track)
                                                                          .ThenBy(static c => c.Key.head)
                                                                          .ThenBy(static c => c.Key.subTrack)
                                                                          .Select(static c => c.Value)
                                                                          .ToList();

        InitProgress?.Invoke();

        for(int i = 0; i < ordered.Count; i++)
        {
            if(_aborted) break;

            (IBitstreamImage image, BitstreamInfo info) = ordered[i];

            UpdateProgress?.Invoke(string.Format(UI.Merging_bitstream_of_track_0_head_1, info.Track, info.Head),
                                   i + 1,
                                   ordered.Count);

            ErrorNumber error = BitstreamCopy.Copy(image, info, output, out string reason);

            if(error == ErrorNumber.NoError) continue;

            string message = string.Format(UI.Could_not_merge_bitstream_of_track_0_head_1_2, info.Track, info.Head, reason);

            if(!force)
            {
                StoppingErrorMessage?.Invoke(message + Environment.NewLine + UI.If_you_dont_care_use_force_option);
                EndProgress?.Invoke();

                return error;
            }

            ErrorMessage?.Invoke(message);
        }

        EndProgress?.Invoke();

        return ErrorNumber.NoError;
    }
}