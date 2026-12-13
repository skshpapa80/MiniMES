using MiniMes.Contracts;
using MiniMes.Core.Users;

namespace MiniMes.ApiClient;

/// <summary>로그인한 사용자. WPF 는 앱에 하나, 웹은 접속한 사람마다 하나.</summary>
public class ApiSession
{
    public string? Token { get; private set; }
    public string UserName { get; private set; } = "";
    public UserRole Role { get; private set; }

    public bool IsLoggedIn => Token != null;
    public bool IsManager => IsLoggedIn && Role == UserRole.Manager;

    /// <summary>로그인하거나 로그아웃했다.</summary>
    public event Action? Changed;

    public void SignIn(LoginResponse login) => SignIn(login.AccessToken, login.UserName, login.Role);

    public void SignIn(string token, string userName, UserRole role)
    {
        (Token, UserName, Role) = (token, userName, role);
        Changed?.Invoke();
    }

    public void SignOut()
    {
        if (!IsLoggedIn) return;
        (Token, UserName, Role) = (null, "", default);
        Changed?.Invoke();
    }
}
