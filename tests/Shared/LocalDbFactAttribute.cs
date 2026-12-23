using Xunit;

namespace MiniMes.Tests;

/// <summary>LocalDB 가 있는 PC 에서만 실행한다.</summary>
public sealed class LocalDbFactAttribute : FactAttribute
{
    public static readonly bool Installed = OperatingSystem.IsWindows()
        && Directory.Exists(@"C:\Program Files\Microsoft SQL Server")
        && Directory.GetFiles(@"C:\Program Files\Microsoft SQL Server", "SqlLocalDB.exe", SearchOption.AllDirectories).Length > 0;

    public LocalDbFactAttribute()
    {
        if (!Installed) Skip = "LocalDB 가 없습니다.";
    }
}
