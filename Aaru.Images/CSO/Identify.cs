using Aaru.CommonTypes.Interfaces;
using Aaru.Helpers;
using System.IO;

namespace Aaru.Images;

public partial class Cso
{
    #region IOpticalMediaImage Members

    /// <inheritdoc />
    public bool Identify(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();

        if(stream.Length < HEADER_LENGTH) return false;

        stream.Seek(0, SeekOrigin.Begin);

        var headerBytes = new byte[HEADER_LENGTH];
        stream.EnsureRead(headerBytes, 0, HEADER_LENGTH);

        CsoHeader header = Marshal.SpanToStructureLittleEndian<CsoHeader>(headerBytes);

        if((header.Magic != CSO_MAGIC && header.Magic != ZSO_MAGIC) ||
            header.Version > 1 ||
            header.HeaderSize > HEADER_LENGTH ||
            header.Align > 31 ||
            header.TotalBytes > long.MaxValue ||
            header.TotalBytes % ISO_LOGICAL_SECTOR_SIZE != 0 ||
            header.BlockSize == 0 ||
            header.BlockSize > MAX_BLOCK_SIZE ||
            header.BlockSize % ISO_LOGICAL_SECTOR_SIZE != 0) return false;

        return true;
    }
    #endregion
}