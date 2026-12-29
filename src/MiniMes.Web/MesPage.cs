using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using MiniMes.ApiClient;

namespace MiniMes.Web;

/// <summary>화면 공통: 불러오기, 처리 결과 메시지, 중복 실행 방지.</summary>
public abstract class MesPage : ComponentBase
{
    [Inject] protected MesApiClient Api { get; set; } = null!;

    [Inject] private NavigationManager Navigation { get; set; } = null!;

    [CascadingParameter] private Task<AuthenticationState>? Authentication { get; set; }

    protected bool CanManage => Api.Session.IsManager;
    protected string Message { get; private set; } = "";
    protected bool IsError { get; private set; }
    protected bool Busy { get; private set; }

    protected abstract Task LoadAsync();

    protected override async Task OnInitializedAsync()
    {
        if (Authentication != null) Api.Session.Restore((await Authentication).User);
        await TryAsync(LoadAsync);
    }

    protected void Show(string message, bool isError = false) => (Message, IsError) = (message, isError);

    /// <summary>서버가 거절하거나 연결할 수 없으면 화면에 안내한다. 성공하면 true.</summary>
    protected async Task<bool> TryAsync(Func<Task> work)
    {
        try
        {
            await work();
            return true;
        }
        catch (ApiException ex)
        {
            Show(ex.Message, isError: true);
            if (!Api.Session.IsLoggedIn)   // 만료되었거나 차단됨
                Navigation.NavigateTo("/login?expired=true", forceLoad: true);
            return false;
        }
    }

    /// <summary>저장이 끝난 뒤에 부른다. 목록을 다시 읽지 못해도 저장은 되었다고 알린다 (실패로 보이면 다시 누른다).</summary>
    protected async Task ShowSavedAsync(string message, Func<Task> reload)
    {
        var reloaded = await TryAsync(reload);
        Show(reloaded ? message : $"{message} (목록은 다시 읽지 못했습니다)");
    }

    /// <summary>버튼용: 처리하는 동안 다시 누를 수 없다.</summary>
    protected async Task RunAsync(Func<Task> work)
    {
        if (Busy) return;
        Busy = true;
        try
        {
            await TryAsync(work);
        }
        finally
        {
            Busy = false;
        }
    }
}
