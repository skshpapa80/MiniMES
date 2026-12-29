using System.Windows.Input;
using MiniMes.ApiClient;
using MiniMes.Core.Users;
using MiniMes.Wpf.Mvvm;

namespace MiniMes.Wpf.ViewModels;

public class MainViewModel : ObservableObject
{
    private readonly ApiSession _session;
    private readonly LoginViewModel _login;
    private readonly Func<IReadOnlyList<PageViewModel>> _createPages;
    private IReadOnlyList<PageViewModel> _pages = [];
    private PageViewModel _currentPage;
    private bool _isLoggedIn, _signingOut;
    private string _userText = "";

    public MainViewModel(MesApiClient api, LoginViewModel login, Func<IReadOnlyList<PageViewModel>> createPages)
    {
        _session = api.Session;
        _login = login;
        _createPages = createPages;
        _currentPage = login;
        LogoutCommand = new AsyncCommand(LogoutAsync);
        _session.Changed += OnSessionChanged;
        if (_session.IsLoggedIn) OnSessionChanged();
    }

    /// <summary>로그인할 때마다 새로 만든다. 앞사람이 치던 값과 메시지가 다음 사람에게 보이지 않는다.</summary>
    public IReadOnlyList<PageViewModel> Pages { get => _pages; private set => Set(ref _pages, value); }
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
        CurrentPage = _login;
        Pages = IsLoggedIn ? _createPages() : [];
        if (IsLoggedIn) CurrentPage = Pages[0];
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
