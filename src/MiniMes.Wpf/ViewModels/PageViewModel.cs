using MiniMes.ApiClient;
using MiniMes.Core.Common;
using MiniMes.Wpf.Mvvm;

namespace MiniMes.Wpf.ViewModels;

/// <summary>화면 공통: 제목, 불러오기, 처리 결과 메시지.</summary>
public abstract class PageViewModel : ObservableObject
{
    private string _message = "";
    private bool _isError;

    public abstract string Title { get; }
    public string Message { get => _message; private set => Set(ref _message, value); }
    public bool IsError { get => _isError; private set => Set(ref _isError, value); }

    public abstract Task LoadAsync();

    /// <summary>화면을 열 때. 서버에 연결할 수 없으면 화면에 안내한다.</summary>
    public Task OpenAsync() => TryAsync(LoadAsync);

    protected void Show(string message, bool isError = false)
    {
        IsError = isError;
        Message = message;
    }

    /// <summary>규칙 위반과 통신 오류는 화면 메시지로 보여 준다. 그 밖의 오류는 그대로 올려 보낸다.</summary>
    protected async Task TryAsync(Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (Exception ex) when (ex is DomainException or ApiException)
        {
            Show(ex.Message, isError: true);
        }
    }
}
