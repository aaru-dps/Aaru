// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : ErrorViewModel.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI view models.
//
// --[ Description ] ----------------------------------------------------------
//
//     View model and code for the error dialog.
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

using System.Threading.Tasks;
using System.Windows.Input;
using Aaru.Gui.Views.Dialogs;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.Input;

namespace Aaru.Gui.ViewModels.Dialogs;

public sealed class ErrorViewModel : ViewModelBase
{
    readonly ErrorDialog _view;

    public ErrorViewModel() { }

    /// <param name="view">Dialog</param>
    /// <param name="message">Message to show, may contain Spectre markup</param>
    public ErrorViewModel(ErrorDialog view, string message)
    {
        _view        = view;
        Message      = message;
        CloseCommand = new RelayCommand(() => _view.Close());
    }

    public string   Message      { get; }
    public ICommand CloseCommand { get; }

    /// <summary>Shows an error message, that may contain Spectre markup, as a dialog of the given window</summary>
    /// <param name="owner">Owner window</param>
    /// <param name="message">Message to show</param>
    public static Task ShowAsync(Window owner, string message)
    {
        ErrorDialog dialog = new();
        dialog.DataContext = new ErrorViewModel(dialog, message);

        return dialog.ShowDialog(owner);
    }
}