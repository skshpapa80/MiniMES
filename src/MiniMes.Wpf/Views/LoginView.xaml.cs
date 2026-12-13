using System.Windows;
using System.Windows.Controls;
using MiniMes.Wpf.ViewModels;

namespace MiniMes.Wpf.Views;

public partial class LoginView : UserControl
{
    public LoginView()
    {
        InitializeComponent();
        Loaded += (_, _) => UserIdBox.Focus();
    }

    private async void Login_Click(object sender, RoutedEventArgs e)
    {
        var password = PasswordInput.Password;
        PasswordInput.Clear();
        if (DataContext is LoginViewModel vm) await vm.LoginAsync(password);
    }
}
