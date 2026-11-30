using System;
using System.IO;
using System.Text;
using Aaru.CommonTypes.Interfaces;
using Aaru.Helpers;
using Aaru.Logging;

namespace Aaru.Archives;

public sealed partial class Arc
{
#region IArchive Members

    /// <inheritdoc />
    public bool Identify(IFilter filter)
    {
        if(filter.DataForkLength < Marshal.SizeOf<Header>()) return false;

        Stream stream = filter.GetDataForkStream();
        stream.Position = 0;

        var hdr = new byte[Marshal.SizeOf<Header>()];

        stream.ReadExactly(hdr, 0, hdr.Length);

        Header header = Marshal.ByteArrayToStructureLittleEndian<Header>(hdr);

        // Not a valid marker
        if(header.marker != MARKER) return false;

        // Filename must be NUL terminated and cannot contain control characters, this prevents LHA archives with a
        // 26 byte header from being taken as ARC
        int nul = Array.IndexOf(header.filename, (byte)0);

        if(nul < 0) return false;

        for(var i = 0; i < nul; i++)
            if(header.filename[i] < 0x20)
                return false;

        return (int)header.method switch
               {
                   // Not a valid compression method
                   // Not a valid informational item
                   // Not a valid control item
                   > 12 and < 20 or > 22 and < 30 or > 31 => false,

                   // Compressed size is larger than file size
                   // Hope for the best
                   _ => header.compressed < stream.Length
               };
    }

    /// <inheritdoc />
    public void GetInformation(IFilter filter, Encoding encoding, out string information)
    {
        information = "";

        if(filter.DataForkLength < Marshal.SizeOf<Header>()) return;

        Stream stream = filter.GetDataForkStream();
        stream.Position = 0;

        var hdr = new byte[Marshal.SizeOf<Header>()];

        stream.ReadExactly(hdr, 0, hdr.Length);

        Header header = Marshal.ByteArrayToStructureLittleEndian<Header>(hdr);

        AaruLogging.Debug(MODULE_NAME, "[navy]header.marker[/] = [teal]0x{0:X2}[/]", header.marker);
        AaruLogging.Debug(MODULE_NAME, "[navy]header.method[/] = [teal]{0}[/]",      header.method);

        AaruLogging.Debug(MODULE_NAME,
                          "[navy]header.filename[/] = [green]\"{0}\"[/]",
                          StringHandlers.CToString(header.filename));

        AaruLogging.Debug(MODULE_NAME, "[navy]header.compressed[/] = [teal]{0}[/]",   header.compressed);
        AaruLogging.Debug(MODULE_NAME, "[navy]header.date[/] = [teal]{0}[/]",         header.date);
        AaruLogging.Debug(MODULE_NAME, "[navy]header.time[/] = [teal]{0}[/]",         header.time);
        AaruLogging.Debug(MODULE_NAME, "[navy]header.crc[/] = [teal]0x{0:X4}[/]",     header.crc);
        AaruLogging.Debug(MODULE_NAME, "[navy]header.uncompressed[/] = [teal]{0}[/]", header.uncompressed);

        // Not a valid marker
        if(header.marker != MARKER) return;

        switch((int)header.method)
        {
            // Not a valid compression method
            case > 12 and < 20:
            // Not a valid informational item
            case > 22 and < 30:
            // Not a valid control item
            case > 31:
                return;
        }

        // Compressed size is larger than file size
        if(header.compressed >= stream.Length) return;

        // Hope for the best

        var sb = new StringBuilder();
        sb.AppendLine(Localization.ARC_archive);

        information = sb.ToString();
    }

#endregion
}