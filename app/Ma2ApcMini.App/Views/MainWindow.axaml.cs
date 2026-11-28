using Avalonia.Controls;
using Ma2ApcMini.App.ViewModels;

namespace Ma2ApcMini.App.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    public MainWindow(MainViewModel vm) : this()
    {
        DataContext = vm;
        Device.Input += vm.HandleInput;
        PortBox.DropDownOpened += (_, _) => vm.RefreshPorts();
        vm.Log.CollectionChanged += (_, _) =>
        {
            if (vm.Log.Count > 0) LogList.ScrollIntoView(vm.Log.Count - 1);
        };
    }

    /// <summary>Closing the window only hides it; the app keeps running in the tray.</summary>
    public bool AllowClose { get; set; }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (!AllowClose)
        {
            e.Cancel = true;
            Hide();
        }
        base.OnClosing(e);
    }
}
