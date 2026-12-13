// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DriveTypes.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Commands.
//
// --[ Description ] ----------------------------------------------------------
//
//     Reads the size of a floppy drive as the user gives it.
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
// Copyright © 2021-2026 Rebecca Wallander

using System;
using System.Globalization;
using Aaru.CommonTypes.Enums;

namespace Aaru.Commands;

/// <summary>The size of a floppy drive, as the user gives it: 2, 2.5, 3, 3.25, 3.5, 4, 5.25 or 8 (inches)</summary>
static class DriveTypes
{
    /// <summary>Reads a drive size</summary>
    /// <param name="text">What the user gave: inches, with or without the inch mark, or the type's name</param>
    /// <param name="type">The drive type, <see cref="FloppyDriveType.Unknown" /> if none was given</param>
    /// <returns><c>false</c> if the text names no drive size</returns>
    public static bool TryParse(string text, out FloppyDriveType type)
    {
        type = FloppyDriveType.Unknown;

        if(string.IsNullOrWhiteSpace(text)) return true;

        string inches = text.Trim().TrimEnd('"', '″').Replace("in", "", StringComparison.OrdinalIgnoreCase).Trim();

        if(double.TryParse(inches, NumberStyles.Float, CultureInfo.InvariantCulture, out double size))
        {
            type = size switch
                   {
                       2    => FloppyDriveType.TwoInch,
                       2.5  => FloppyDriveType.TwoAndHalfInch,
                       3    => FloppyDriveType.ThreeInch,
                       3.25 => FloppyDriveType.ThreeAndQuarterInch,
                       3.5  => FloppyDriveType.ThreeAndHalfInch,
                       4    => FloppyDriveType.FourInch,
                       5.25 => FloppyDriveType.FiveAndQuarterInch,
                       8    => FloppyDriveType.EightInch,
                       _    => FloppyDriveType.Unknown
                   };

            return type != FloppyDriveType.Unknown;
        }

        return Enum.TryParse(text.Trim(), true, out type) && type != FloppyDriveType.Unknown;
    }
}