using Aaru.Gui.Models;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Aaru.Gui.Views.Windows;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        AddHandler(TreeViewItem.ExpandedEvent, OnTreeViewItemExpanded);
    }

    /// <summary>When a directory is expanded, finds out which of its subdirectories can be expanded too</summary>
    static void OnTreeViewItemExpanded(object sender, RoutedEventArgs e)
    {
        if((e.Source as TreeViewItem)?.DataContext is SubdirectoryModel directory)
            _ = directory.LoadChildrenSubdirectoriesAsync();
    }
}