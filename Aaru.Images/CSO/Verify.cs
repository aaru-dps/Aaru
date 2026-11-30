using System.Collections.Generic;

namespace Aaru.Images;

public partial class Cso
{
#region IOpticalMediaImage Members

    /// <inheritdoc />
    public bool? VerifySector(ulong sectorAddress) => null;

    /// <inheritdoc />
    public bool? VerifySectors(ulong sectorAddress, uint length, out List<ulong> failingLbas,
                               out List<ulong> unknownLbas)
    {
        failingLbas = [];
        unknownLbas = [];

        for(ulong i = 0; i < length; i++) unknownLbas.Add(sectorAddress + i);

        return null;
    }

    /// <inheritdoc />
    public bool? VerifySectors(ulong sectorAddress, uint length, uint track, out List<ulong> failingLbas,
                               out List<ulong> unknownLbas) =>
        VerifySectors(sectorAddress, length, out failingLbas, out unknownLbas);

#endregion
}