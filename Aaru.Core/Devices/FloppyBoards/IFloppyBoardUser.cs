// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : IFloppyBoardUser.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Devices.
//
// --[ Description ] ----------------------------------------------------------
//
//     Whoever is told what happens while a floppy board is opened, and asked what only they can answer.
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

namespace Aaru.Core.Devices.FloppyBoards;

/// <summary>
///     The user of a floppy board, be it the command line or a window: what happens while the board is opened and
///     dumped through is told to them, and what only they can answer is asked of them. Texts carry Spectre markup.
/// </summary>
public interface IFloppyBoardUser
{
    /// <summary>Tells something</summary>
    /// <param name="markup">What to tell</param>
    void Status(string markup);

    /// <summary>Tells what went wrong</summary>
    /// <param name="markup">What went wrong</param>
    void Error(string markup);

    /// <summary>Asks a question that is answered yes or no, no being the default</summary>
    /// <param name="question">The question, plain text</param>
    /// <returns><c>true</c> if the answer is yes</returns>
    bool Confirm(string question);

    /// <summary>Runs something that takes a while, showing the user that it does</summary>
    /// <param name="markup">What is being done</param>
    /// <param name="work">The work</param>
    void Busy(string markup, Action work);

    /// <summary>Asks which of the drives holding a disk is to be dumped</summary>
    /// <param name="units">Drives that hold a disk</param>
    /// <returns>The drive; -1 if there is none to dump, as when nobody can be asked (the user has been told)</returns>
    int ChooseDrive(byte[] units);
}