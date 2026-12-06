using Aaru.Gui.Models;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Aaru.Gui.Views.Windows;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        AddHandler(TreeViewItem.ExpandedEvent, OnTreeViewItemExpanded);

        // Tunnels so it runs before the control that owns the context menu opens it
        AddHandler(ContextRequestedEvent, OnContextRequested, RoutingStrategies.Tunnel);
    }

    /// <summary>Shows the filesystem menu only when the filesystem can be mounted with several namespaces</summary>
    static void OnContextRequested(object sender, ContextRequestedEventArgs e)
    {
        Control owner = (e.Source as Visual)?.FindAncestorOfType<Control>(true);

        while(owner is not null && owner.ContextMenu is null) owner = owner.FindAncestorOfType<Control>();

        if(owner?.DataContext is FileSystemModel { HasNamespaces: false }) e.Handled = true;
    }

    /// <summary>When a directory is expanded, finds out which of its subdirectories can be expanded too</summary>
    static void OnTreeViewItemExpanded(object sender, RoutedEventArgs e)
    {
        if((e.Source as TreeViewItem)?.DataContext is SubdirectoryModel directory)
            _ = directory.LoadChildrenSubdirectoriesAsync();
    }
}