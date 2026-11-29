using System.Windows;
using FactoryPulse.Desktop.ViewModels;

namespace FactoryPulse.Desktop;

public partial class MainWindow : Window
{
    public MainWindow(ShellViewModel model)
    {
        DataContext = model;
        InitializeComponent();
    }
}
