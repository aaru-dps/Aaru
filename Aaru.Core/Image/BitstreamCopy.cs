using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;

namespace Aaru.Core.Image;

/// <summary>Copies a bitstream from one image to another, with what the destination can store of it</summary>
static class BitstreamCopy
{
    /// <summary>Reads a bitstream and writes it, with the weak mask, cell times, sources and provenance it has that
    /// the output format can store.</summary>
    /// <param name="input">Image to read from</param>
    /// <param name="bitstream">Bitstream to copy, as the input lists it</param>
    /// <param name="output">Image to write to</param>
    /// <param name="reason">Why it could not be copied</param>
    /// <returns>Error number</returns>
    internal static ErrorNumber Copy(IBitstreamImage input, BitstreamInfo bitstream, IWritableBitstreamImage output,
                                     out string reason)
    {
        ErrorNumber error = input.ReadBitstream(bitstream.Head,
                                                bitstream.Track,
                                                bitstream.SubTrack,
                                                out BitstreamInfo info,
                                                out byte[] bits,
                                                out uint[] index);

        reason = error.ToString();

        if(error != ErrorNumber.NoError) return error;

        BitstreamImageCapabilities can = output.BitstreamCapabilities;

        // Only what the output can store is read; what is lost was reported before
        byte[]             weak       = null;
        BitstreamCellRun[] cellTimes  = null;
        BitstreamSource[]  sources    = null;
        string             provenance = null;

        if(can.HasFlag(BitstreamImageCapabilities.CanStoreWeakMasks) &&
           input.ReadBitstreamWeakMask(info.Head, info.Track, info.SubTrack, out byte[] mask) == ErrorNumber.NoError)
            weak = mask;

        // A format that cannot store changing cell times refuses a track that has them, rather than lose them
        if(input.ReadBitstreamCellTimes(info.Head, info.Track, info.SubTrack, out BitstreamCellRun[] runs) ==
           ErrorNumber.NoError)
            cellTimes = runs;

        if(can.HasFlag(BitstreamImageCapabilities.CanStoreSources) &&
           input.ReadBitstreamSources(info.Head, info.Track, info.SubTrack, out BitstreamSource[] from) ==
           ErrorNumber.NoError)
            sources = from;

        // Given even to formats that cannot store it: an image a bitstream was imported from can be rebuilt from it
        if(input.ReadBitstreamProvenance(info.Head, info.Track, info.SubTrack, out string made) == ErrorNumber.NoError)
            provenance = made;

        if(!can.HasFlag(BitstreamImageCapabilities.CanStoreWriteSplice))
        {
            info.Flags       &= ~BitstreamFlags.HasWriteSplice;
            info.WriteSplice =  0;
        }

        error = output.WriteBitstream(info, bits, index, weak, cellTimes, sources, provenance);

        if(error != ErrorNumber.NoError) reason = output.ErrorMessage ?? error.ToString();

        return error;
    }
}