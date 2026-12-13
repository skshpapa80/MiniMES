using MiniMes.ApiClient;

namespace MiniMes.Wpf.ViewModels;

public class LoginViewModel(MesApiClient api) : PageViewModel
{
    private string _userId = "";
    private bool _busy;

    public override string Title => "로그인";
    public string UserId { get => _userId; set => Set(ref _userId, value); }

    public override Task LoadAsync() => Task.CompletedTask;

    public void ShowExpired() => Show("로그인이 만료되었습니다. 다시 로그인하세요.", isError: true);

    /// <summary>비밀번호는 속성에 보관하지 않고 받은 즉시 사용한다.</summary>
    public async Task LoginAsync(string password)
    {
        if (_busy) return;
        _busy = true;
        Show("");
        await TryAsync(() => api.LoginAsync(UserId, password));
        _busy = false;
    }
}
