// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : BitstreamDecodeTest.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru unit testing.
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
using System.Collections.Generic;
using System.Linq;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Core;
using Aaru.Flux.Decoders;
using Aaru.Flux.Recovery;
using FluentAssertions;

namespace Aaru.Tests.Images;

/// <summary>
///     Decodes bitstream images through the bitstream decoders, and keeps the bitstreams themselves too: cell count,
///     index offsets, weak mask and a digest of the cells, so a reader that moves a cell fails even where no sector
///     changes
/// </summary>
public abstract class BitstreamDecodeTest : DecodeTest
{
    /// <inheritdoc />
    protected override DecodeResult Decode(string path)
    {
        IFilter    filter = PluginRegister.Singleton.GetFilter(Resolve(path));
        IBaseImage image  = ImageFormat.Detect(filter);

        image.Should().BeAssignableTo<IBitstreamImage>($"{path} must be a bitstream image");
        image.Open(filter).Should().Be(ErrorNumber.NoError, $"{path} must open");

        IBitstreamImage bitstreams = (IBitstreamImage)image;
        bitstreams.GetAllBitstreams(out List<BitstreamInfo> list).Should().Be(ErrorNumber.NoError);

        List<string> lines = [];
        List<byte[]> good  = [];

        foreach(BitstreamInfo listed in list.OrderBy(static b => b.Track)
                                            .ThenBy(static b => b.Head)
                                            .ThenBy(static b => b.SubTrack))
        {
            bitstreams.ReadBitstream(listed.Head, listed.Track, listed.SubTrack, out BitstreamInfo info,
                                     out byte[] bits, out uint[] index)
                      .Should()
                      .Be(ErrorNumber.NoError);

            bitstreams.ReadBitstreamWeakMask(info.Head, info.Track, info.SubTrack, out byte[] weak);

            byte[] cells = bits.AsSpan(0, (int)((info.BitLength + 7) / 8)).ToArray();

            if(info.BitLength % 8 != 0) cells[^1] &= (byte)(0xFF << (int)(8 - info.BitLength % 8));

            // The sectors of the first decoder that finds any
            FloppyTrack floppy = null;

            // As image decode does: the decoders of the encoding the image states first
            foreach(IBitstreamDecoder decoder in FloppyDecoders.For(info.Encoding))
            {
                if(decoder.Decode(info, bits, index, weak, out FloppyTrackInfo track, out FloppySectorInfo[] sectors,
                                  out byte[] data) !=
                   ErrorNumber.NoError)
                    continue;

                floppy = new FloppyTrack(track, sectors, data, new Dictionary<uint, byte[]>(),
                                         new Dictionary<uint, IReadOnlyDictionary<SectorTagType, byte[]>>());

                break;
            }

            floppy ??= new FloppyTrack(default(FloppyTrackInfo), [], [], new Dictionary<uint, byte[]>(),
                                       new Dictionary<uint, IReadOnlyDictionary<SectorTagType, byte[]>>());

            string bitstream = $" cells={info.BitLength} index={string.Join(",", index ?? [])} " +
                               $"bits={Hash(cells)} weak={(weak is null ? "none" : Hash(weak))}";

            lines.Add(Line($"{info.Head}.{info.Track}.{info.SubTrack}", floppy, true, good) + bitstream);
        }

        (image as IDisposable)?.Dispose();

        return new DecodeResult(lines, good);
    }
}