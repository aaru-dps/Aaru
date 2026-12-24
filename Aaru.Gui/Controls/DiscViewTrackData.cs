// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DiscViewTrackData.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI custom controls.
//
// --[ Description ] ----------------------------------------------------------
//
//     Tells which visualisers can open a track of an image.
//
// --[ License ] --------------------------------------------------------------
//
//     This program is free software: you can redistribute it and/or modify
//     it under the terms of the GNU General public License as
//     published by the Free Software Foundation, either version 3 of the
//     License, or (at your option) any later version.
//
//     This program is distributed in the hope that it will be useful,
//     but WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//     GNU General public License for more details.
//
//     You should have received a copy of the GNU General public License
//     along with this program.  If not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System.Collections.Generic;
using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;

namespace Aaru.Gui.Controls;

/// <summary>Which tracks of an image each visualiser has something to show for</summary>
public sealed class DiscViewTrackData
{
    readonly HashSet<(uint head, ushort track, byte subTrack)> _bitstreams;
    readonly HashSet<(uint head, ushort track, byte subTrack)> _flux;
    readonly HashSet<(uint head, ushort track, byte subTrack)> _sectors;

    /// <summary>Creates the sets from what an image holds</summary>
    /// <param name="image">The image</param>
    public DiscViewTrackData(IBaseImage image)
    {
        _flux       = [];
        _bitstreams = [];
        _sectors    = [];

        if(image is IFluxImage fluxImage                                                      &&
           fluxImage.GetAllFluxCaptures(out List<FluxCapture> captures) == ErrorNumber.NoError &&
           captures is not null)
        {
            foreach(FluxCapture capture in captures) _flux.Add((capture.Head, capture.Track, capture.SubTrack));
        }

        if(image is IBitstreamImage bitstreamImage                                                      &&
           bitstreamImage.GetAllBitstreams(out List<BitstreamInfo> bitstreams) == ErrorNumber.NoError &&
           bitstreams is not null)
        {
            foreach(BitstreamInfo bitstream in bitstreams)
                _bitstreams.Add((bitstream.Head, bitstream.Track, bitstream.SubTrack));
        }

        if(image is not IFloppyImage { FloppyTracks: not null } floppy) return;

        foreach(FloppyTrackInfo track in floppy.FloppyTracks) _sectors.Add((track.Head, track.Track, track.SubTrack));
    }

    /// <summary>Creates the sets from the tracks given</summary>
    /// <param name="flux">Tracks with flux</param>
    /// <param name="bitstreams">Tracks with a bitstream</param>
    /// <param name="sectors">Tracks with a sector layout</param>
    public DiscViewTrackData(IEnumerable<(uint head, ushort track, byte subTrack)> flux,
                             IEnumerable<(uint head, ushort track, byte subTrack)> bitstreams,
                             IEnumerable<(uint head, ushort track, byte subTrack)> sectors)
    {
        _flux       = [..flux];
        _bitstreams = [..bitstreams];
        _sectors    = [..sectors];
    }

    /// <summary>Whether a visualiser has something to show for a track</summary>
    /// <param name="target">The visualiser</param>
    /// <param name="head">Physical head</param>
    /// <param name="track">Physical track</param>
    /// <param name="subTrack">Quarter or half step, 0 for a whole one</param>
    /// <returns><c>true</c> if the image holds that data for the track</returns>
    public bool Has(DiscViewTarget target, uint head, ushort track, byte subTrack = 0) => target switch
    {
        DiscViewTarget.Flux      => _flux.Contains((head, track, subTrack)),
        DiscViewTarget.Bitstream => _bitstreams.Contains((head, track, subTrack)),
        _                        => _sectors.Contains((head, track, subTrack))
    };

    /// <summary>The first track, by track number then head, a visualiser has something to show for</summary>
    /// <param name="target">The visualiser</param>
    /// <returns>The track, or <c>null</c> if the image holds nothing for the visualiser</returns>
    public (uint head, ushort track, byte subTrack)? First(DiscViewTarget target)
    {
        HashSet<(uint head, ushort track, byte subTrack)> set = target switch
        {
            DiscViewTarget.Flux      => _flux,
            DiscViewTarget.Bitstream => _bitstreams,
            _                        => _sectors
        };

        if(set.Count == 0) return null;

        return set.OrderBy(static t => t.track).ThenBy(static t => t.head).ThenBy(static t => t.subTrack).First();
    }

    /// <summary>Whether any track has flux</summary>
    public bool AnyFlux => _flux.Count > 0;
}