using System.Windows.Input;
using MiniMes.ApiClient;
using MiniMes.Core.Users;
using MiniMes.Wpf.Mvvm;

namespace MiniMes.Wpf.ViewModels;

public class MainViewModel : ObservableObject
{
    private readonly ApiSession _session;
    private readonly LoginViewModel _login;
    private PageViewModel _currentPage;
    private bool _isLoggedIn, _signingOut;
    private string _userText = "";

    public MainViewModel(MesApiClient api, LoginViewModel login, ItemsViewModel items, RoutesViewModel routes,
        WorkOrdersViewModel workOrders, LotsViewModel lots, PopViewModel pop, DashboardViewModel dashboard)
    {
        _session = api.Session;
        _login = login;
        _currentPage = login;
        Pages = [items, routes, workOrders, lots, pop, dashboard];
        LogoutCommand = new AsyncCommand(LogoutAsync);
        _session.Changed += OnSessionChanged;
    }

    public IReadOnlyList<PageViewModel> Pages { get; }
    public AsyncCommand LogoutCommand { get; }
    public bool IsLoggedIn { get => _isLoggedIn; private set => Set(ref _isLoggedIn, value); }
    public string UserText { get => _userText; private set => Set(ref _userText, value); }

    public PageViewModel CurrentPage
    {
        get => _currentPage;
        set { if (value != null) Set(ref _currentPage, value); }   // 메뉴 선택이 풀릴 때의 null 은 무시
    }

    private void OnSessionChanged()
    {
        IsLoggedIn = _session.IsLoggedIn;
        UserText = IsLoggedIn ? $"{_session.UserName} ({(_session.Role == UserRole.Manager ? "관리자" : "작업자")})" : "";
        CurrentPage = IsLoggedIn ? Pages[0] : _login;
        if (!IsLoggedIn && !_signingOut) _login.ShowExpired();
        CommandManager.InvalidateRequerySuggested();
    }

    private Task LogoutAsync()
    {
        _signingOut = true;
        _session.SignOut();
        _signingOut = false;
        return Task.CompletedTask;
    }
}
