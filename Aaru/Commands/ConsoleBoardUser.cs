// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : ConsoleBoardUser.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Commands.
//
// --[ Description ] ----------------------------------------------------------
//
//     The command line as the user of a floppy board.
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
using Aaru.Core.Devices.FloppyBoards;
using Aaru.Localization;
using Aaru.Logging;
using Spectre.Console;

namespace Aaru.Commands;

/// <summary>The command line as the user of a floppy board: it tells on the console and asks through prompts</summary>
sealed class ConsoleBoardUser : IFloppyBoardUser
{
    /// <summary>The one user the commands have</summary>
    public static readonly ConsoleBoardUser Instance = new();

    /// <inheritdoc />
    public void Status(string markup) => AaruLogging.WriteLine(markup);

    /// <inheritdoc />
    public void Error(string markup) => AaruLogging.Error(markup);

    /// <inheritdoc />
    public bool Confirm(string question) => AnsiConsole.Confirm(question, false);

    /// <inheritdoc />
    public void Busy(string markup, Action work)
    {
        Core.Spectre.ProgressSingleSpinner(ctx =>
        {
            ctx.AddTask(markup).IsIndeterminate();
            work();
        });
    }

    /// <inheritdoc />
    public int ChooseDrive(byte[] units)
    {
        if(Console.IsInputRedirected)
        {
            AaruLogging.Error(UI.Floppy_both_drives_hold_a_disk_WithMarkup);

            return -1;
        }

        return AnsiConsole.Prompt(new SelectionPrompt<byte>().Title(UI.Floppy_both_drives_hold_a_disk_Q)
                                                             .AddChoices(units)
                                                             .UseConverter(static u => string.Format(UI.Floppy_drive_0,
                                                                               u)));
    }
}