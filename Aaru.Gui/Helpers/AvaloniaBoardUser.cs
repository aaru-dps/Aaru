// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : AvaloniaBoardUser.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI helpers.
//
// --[ Description ] ----------------------------------------------------------
//
//     The GUI as the user of a floppy board: it tells in a log and asks through message boxes.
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

using System;
using System.Threading.Tasks;
using Aaru.Core.Devices.FloppyBoards;
using Aaru.Gui.Localization;
using Aaru.Localization;
using Avalonia.Controls;
using Avalonia.Threading;
using MsBox.Avalonia;
using MsBox.Avalonia.Dto;
using MsBox.Avalonia.Enums;
using MsBox.Avalonia.Models;
using Spectre.Console;

namespace Aaru.Gui.Helpers;

/// <summary>
///     The GUI as the user of a floppy board: what is told goes to a log and what is asked is asked with message
///     boxes. The board is opened and dumped through from a worker thread, which waits for the answers.
/// </summary>
internal sealed class AvaloniaBoardUser : IFloppyBoardUser
{
    readonly Action<string>  _busy;
    readonly Action<string>  _error;
    readonly Window          _owner;
    readonly Action<string>  _status;

    /// <summary>Creates the user</summary>
    /// <param name="owner">Window the message boxes belong to</param>
    /// <param name="status">Called with what is told, markup; on any thread</param>
    /// <param name="error">Called with what went wrong, markup; on any thread</param>
    /// <param name="busy">
    ///     Called with what is being done, plain text, <c>null</c> when it is done; on any thread
    /// </param>
    public AvaloniaBoardUser(Window owner, Action<string> status, Action<string> error, Action<string> busy)
    {
        _owner  = owner;
        _status = status;
        _error  = error;
        _busy   = busy;
    }

    /// <inheritdoc />
    public void Status(string markup) => _status?.Invoke(markup);

    /// <inheritdoc />
    public void Error(string markup)
    {
        _error?.Invoke(markup);
        Show(() => MessageBoxManager.GetMessageBoxStandard(UI.Title_Error,
                                                           Markup.Remove(markup),
                                                           ButtonEnum.Ok,
                                                           Icon.Error));
    }

    /// <inheritdoc />
    public bool Confirm(string question) =>
        Show(() => MessageBoxManager.GetMessageBoxStandard(GUIFloppyDump.Title_Question,
                                                           question,
                                                           ButtonEnum.YesNo,
                                                           Icon.Question)) == ButtonResult.Yes;

    /// <inheritdoc />
    public void Busy(string markup, Action work)
    {
        _busy?.Invoke(Markup.Remove(markup));

        try
        {
            work();
        }
        finally
        {
            _busy?.Invoke(null);
        }
    }

    /// <inheritdoc />
    public int ChooseDrive(byte[] units)
    {
        ButtonDefinition[] buttons = new ButtonDefinition[units.Length + 1];

        for(int i = 0; i < units.Length; i++)
        {
            buttons[i] = new ButtonDefinition
            {
                Name      = string.Format(UI.Floppy_drive_0, units[i]),
                IsDefault = i == 0
            };
        }

        buttons[units.Length] = new ButtonDefinition
        {
            Name     = UI.ButtonLabel_Cancel,
            IsCancel = true
        };

        string chosen = Show(() => MessageBoxManager.GetMessageBoxCustom(new MessageBoxCustomParams
        {
            ContentTitle      = GUIFloppyDump.Title_Question,
            ContentMessage    = UI.Floppy_both_drives_hold_a_disk_Q,
            ButtonDefinitions = buttons,
            Icon              = Icon.Question,
            CanResize         = false,
            CloseOnClickAway  = false
        }));

        for(int i = 0; i < units.Length; i++)
            if(chosen == buttons[i].Name)
                return units[i];

        return -1;
    }

    /// <summary>
    ///     Shows a message box from the worker thread and waits for the answer. The box is made on the UI thread: its
    ///     controls belong to the thread that creates them.
    /// </summary>
    T Show<T>(Func<MsBox.Avalonia.Base.IMsBox<T>> make) =>
        Dispatcher.UIThread.InvokeAsync(() => make().ShowWindowDialogAsync(_owner)).GetAwaiter().GetResult();
}