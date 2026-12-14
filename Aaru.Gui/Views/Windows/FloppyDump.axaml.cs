// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : FloppyDump.axaml.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI windows.
//
// --[ Description ] ----------------------------------------------------------
//
//     Floppy dumping window.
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

using System.ComponentModel;
using Aaru.Gui.ViewModels.Windows;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Aaru.Gui.Views.Windows;

public partial class FloppyDump : Window
{
    public FloppyDump()
    {
        InitializeComponent();

        DataContextChanged += (_, _) =>
        {
            if(DataContext is INotifyPropertyChanged model) model.PropertyChanged += OnModelPropertyChanged;
        };
    }

    /// <summary>Keeps the log scrolled to its end as lines are added, unless the user scrolled up to read it</summary>
    void OnModelPropertyChanged(object sender, PropertyChangedEventArgs e)
    {
        if(e.PropertyName != nameof(FloppyDumpViewModel.Log)) return;

        // Decided before the new lines make the content taller
        bool atEnd = LogScroll.Offset.Y + LogScroll.Viewport.Height >= LogScroll.Extent.Height - 1;

        if(atEnd) Dispatcher.UIThread.Post(() => LogScroll.ScrollToEnd(), DispatcherPriority.Background);
    }

    /// <inheritdoc />
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        (DataContext as FloppyDumpViewModel)?.Stop();
        base.OnClosing(e);
    }
}