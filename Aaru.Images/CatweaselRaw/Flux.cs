// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Flux.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Gives the flux captures of Catweasel raw capture sets.
//
// --[ License ] --------------------------------------------------------------
//
//     This library is free software; you can redistribute it and/or modify
//     it under the terms of the GNU Lesser General Public License as
//     published by the Free Software Foundation; either version 2.1 of the
//     License, or (at your option) any later version.
//
//     This library is distributed in the hope that it will be useful, but
//     WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU
//     Lesser General Public License for more details.
//
//     You should have received a copy of the GNU Lesser General Public
//     License along with this library; if not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System.Collections.Generic;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Structs;

namespace Aaru.Images;

public sealed partial class CatweaselRaw
{
#region IFluxImage Members

    /// <inheritdoc />
    public ErrorNumber CapturesLength(uint head, ushort track, byte subTrack, out uint length)
    {
        length = 0;

        return _captures?.CapturesLength(head, track, subTrack, out length) ?? ErrorNumber.NotOpened;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxIndexResolution(uint      head, ushort track, byte subTrack, uint captureIndex,
                                               out ulong resolution)
    {
        resolution = 0;

        return _captures?.ReadFluxResolution(head, track, subTrack, captureIndex, out resolution, out _) ??
               ErrorNumber.NotOpened;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxDataResolution(uint      head, ushort track, byte subTrack, uint captureIndex,
                                              out ulong resolution)
    {
        resolution = 0;

        return _captures?.ReadFluxResolution(head, track, subTrack, captureIndex, out _, out resolution) ??
               ErrorNumber.NotOpened;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxResolution(uint      head,            ushort    track, byte subTrack, uint captureIndex,
                                          out ulong indexResolution, out ulong dataResolution)
    {
        indexResolution = dataResolution = 0;

        return _captures?.ReadFluxResolution(head, track, subTrack, captureIndex, out indexResolution,
                                             out dataResolution) ?? ErrorNumber.NotOpened;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxCapture(uint       head,            ushort    track, byte subTrack, uint captureIndex,
                                       out ulong  indexResolution, out ulong dataResolution, out byte[] indexBuffer,
                                       out byte[] dataBuffer)
    {
        indexResolution = dataResolution = 0;
        indexBuffer     = dataBuffer     = null;

        return _captures?.ReadFluxCapture(head, track, subTrack, captureIndex, out indexResolution,
                                          out dataResolution, out indexBuffer, out dataBuffer) ??
               ErrorNumber.NotOpened;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxIndexCapture(uint       head, ushort track, byte subTrack, uint captureIndex,
                                            out byte[] buffer)
    {
        buffer = null;

        return _captures?.ReadFluxIndexCapture(head, track, subTrack, captureIndex, out buffer) ??
               ErrorNumber.NotOpened;
    }

    /// <inheritdoc />
    public ErrorNumber ReadFluxDataCapture(uint head, ushort track, byte subTrack, uint captureIndex, out byte[] buffer)
    {
        buffer = null;

        return _captures?.ReadFluxDataCapture(head, track, subTrack, captureIndex, out buffer) ??
               ErrorNumber.NotOpened;
    }

    /// <inheritdoc />
    public ErrorNumber SubTrackLength(uint head, ushort track, out byte length)
    {
        length = 0;

        return _captures?.SubTrackLength(head, track, out length) ?? ErrorNumber.NotOpened;
    }

    /// <inheritdoc />
    public ErrorNumber GetAllFluxCaptures(out List<FluxCapture> captures)
    {
        captures = [];

        return _captures?.GetAllFluxCaptures(out captures) ?? ErrorNumber.NotOpened;
    }

#endregion
}