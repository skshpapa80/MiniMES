using System.Windows;
using MiniMes.Wpf.ViewModels;

namespace MiniMes.Wpf;

public partial class MainWindow : Window
{
    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
