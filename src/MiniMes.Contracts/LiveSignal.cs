namespace MiniMes.Contracts;

/// <summary>서버와 화면이 함께 쓰는 실시간 알림의 주소와 이름 (EP15)</summary>
public static class LiveSignal
{
    public const string Url = "/hubs/live";
    public const string Changed = "Changed";   // 내용은 없다. 화면이 API 로 다시 읽는다.
}
