// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : BitstreamPalette.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI custom controls.
//
// --[ Description ] ----------------------------------------------------------
//
//     Colours of the bitstream visualiser.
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

using Aaru.Core.Graphics;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Aaru.Gui.Controls;

/// <summary>The colours the bitstream visualiser draws fields, weak cells and agreement with</summary>
public static class BitstreamPalette
{
    /// <summary>Sync bytes</summary>
    public static readonly Color SyncColor = Color.Parse("#E08A1E");
    /// <summary>Address marks</summary>
    public static readonly Color AddressMarkColor = Color.Parse("#D6336C");
    /// <summary>Address fields</summary>
    public static readonly Color AddressFieldColor = Color.Parse("#3B82F6");
    /// <summary>Address checks</summary>
    public static readonly Color AddressCheckColor = Color.Parse("#14B8A6");
    /// <summary>Data marks</summary>
    public static readonly Color DataMarkColor = Color.Parse("#8B5CF6");
    /// <summary>Data</summary>
    public static readonly Color DataColor = Color.Parse("#22A559");
    /// <summary>Data checks</summary>
    public static readonly Color DataCheckColor = Color.Parse("#0EA5E9");
    /// <summary>Gaps</summary>
    public static readonly Color GapColor = Color.Parse("#8A8A8A");
    /// <summary>A check that failed</summary>
    public static readonly Color FailedColor = Color.Parse("#E03131");
    /// <summary>Weak cells</summary>
    public static readonly Color WeakColor = Color.Parse("#FF3B30");
    /// <summary>Revolutions that agree</summary>
    public static readonly Color AgreeColor = Color.Parse("#2F9E44");

    /// <summary>Sync bytes</summary>
    public static readonly ImmutableSolidColorBrush Sync = new ImmutableSolidColorBrush(SyncColor);
    /// <summary>Address marks</summary>
    public static readonly ImmutableSolidColorBrush AddressMark = new ImmutableSolidColorBrush(AddressMarkColor);
    /// <summary>Address fields</summary>
    public static readonly ImmutableSolidColorBrush AddressField = new ImmutableSolidColorBrush(AddressFieldColor);
    /// <summary>Address checks</summary>
    public static readonly ImmutableSolidColorBrush AddressCheck = new ImmutableSolidColorBrush(AddressCheckColor);
    /// <summary>Data marks</summary>
    public static readonly ImmutableSolidColorBrush DataMark = new ImmutableSolidColorBrush(DataMarkColor);
    /// <summary>Data</summary>
    public static readonly ImmutableSolidColorBrush Data = new ImmutableSolidColorBrush(DataColor);
    /// <summary>Data checks</summary>
    public static readonly ImmutableSolidColorBrush DataCheck = new ImmutableSolidColorBrush(DataCheckColor);
    /// <summary>Gaps</summary>
    public static readonly ImmutableSolidColorBrush Gap = new ImmutableSolidColorBrush(GapColor);
    /// <summary>A check that failed</summary>
    public static readonly ImmutableSolidColorBrush Failed = new ImmutableSolidColorBrush(FailedColor);
    /// <summary>Weak cells</summary>
    public static readonly ImmutableSolidColorBrush Weak = new ImmutableSolidColorBrush(WeakColor);

    /// <summary>The colour of a kind of region</summary>
    public static Color Of(BitstreamRegionKind kind)
    {
        return kind switch
               {
                   BitstreamRegionKind.Sync         => SyncColor,
                   BitstreamRegionKind.AddressMark  => AddressMarkColor,
                   BitstreamRegionKind.AddressField => AddressFieldColor,
                   BitstreamRegionKind.AddressCrc   => AddressCheckColor,
                   BitstreamRegionKind.DataMark     => DataMarkColor,
                   BitstreamRegionKind.Data         => DataColor,
                   BitstreamRegionKind.DataCrc      => DataCheckColor,
                   _                                => GapColor
               };
    }

    /// <summary>The colour of agreement, from red for no revolution to green for all</summary>
    /// <param name="percent">Share of revolutions that agree, 0 to 100</param>
    public static Color OfAgreement(int percent)
    {
        double t = System.Math.Clamp(percent, 0, 100) / 100.0;

        return Color.FromRgb((byte)(FailedColor.R + (AgreeColor.R - FailedColor.R) * t),
                             (byte)(FailedColor.G + (AgreeColor.G - FailedColor.G) * t),
                             (byte)(FailedColor.B + (AgreeColor.B - FailedColor.B) * t));
    }
}
