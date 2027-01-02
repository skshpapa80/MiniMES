using System.Data.Common;
using System.Text;
using MiniMes.Core.Common;
using MiniMes.Core.Services;
using MiniMes.Core.Users;
using MiniMes.Infrastructure.Persistence;

namespace MiniMes.Api;

/// <summary>서버 PC 에서만 실행하는 관리 명령.</summary>
public static class Cli
{
    private const string Help = """
        MiniMes.Api user add <아이디> <이름> <Manager|Operator>
        MiniMes.Api user password <아이디>
        MiniMes.Api user disable <아이디>
        MiniMes.Api equipment add <설비 코드> <이름> <라인>   MES 에 직접 연결하는 설비 등록
        MiniMes.Api equipment key <설비 코드>             화면에서 등록한 설비의 키 정하기, 키 바꾸기
        MiniMes.Api equipment disable <설비 코드>
        MiniMes.Api migrate                      DB 만들기, 새 버전에 맞게 고치기
        MiniMes.Api grant <Windows 계정>         서비스 계정에 읽기·쓰기 허용 (SQL Server)
        MiniMes.Api import <SQLite 파일>         SQLite 데이터를 빈 SQL Server 로 옮기기
        MiniMes.Api backup <파일>                DB 를 고치지 않고 지금 그대로 백업
        """;

    public static bool IsCommand(string[] args) => args is ["user" or "equipment" or "migrate" or "grant" or "import" or "backup", ..];

    public static async Task<int> RunAsync(IServiceProvider services, string[] args)
    {
        try
        {
            // 백업은 지금 모습 그대로 남긴다. 먼저 고치면 업데이트 전으로 돌아갈 곳이 없다.
            if (args is ["backup", ..]) return await BackupAsync(services, args);
            await Database.MigrateAsync(services);
            return await RunCommandAsync(services, args);
        }
        catch (Exception ex) when (ex is DomainException or DbException)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    private static async Task<int> BackupAsync(IServiceProvider services, string[] args)
    {
        if (args is not [_, var file])
        {
            Console.Error.WriteLine(Help);
            return 2;
        }
        var path = Path.GetFullPath(file);
        if (File.Exists(path)) throw new DomainException($"이미 있는 파일입니다: {path}");
        await using var scope = services.CreateAsyncScope();
        await Database.BackupAsync(scope.ServiceProvider.GetRequiredService<MesDbContext>(), path);
        Console.WriteLine("완료했습니다.");
        return 0;
    }

    private static async Task<int> RunCommandAsync(IServiceProvider services, string[] args)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MesDbContext>();
        var facilities = scope.ServiceProvider.GetRequiredService<FacilityService>();
        var users = scope.ServiceProvider.GetRequiredService<UserService>();
        switch (args)
        {
            case ["user", "add", var id, var name, var roleText]
                when Enum.TryParse<UserRole>(roleText, true, out var role) && Enum.IsDefined(role):
                await users.AddAsync(id, name, role, ReadNewPassword());
                break;
            case ["user", "password", var id]:
                await users.ChangePasswordAsync(id, ReadNewPassword());
                break;
            case ["user", "disable", var id]:
                await users.DisableAsync(id);
                break;
            case ["equipment", "add", var code, var name, var line]:
                await facilities.AddEquipmentAsync(code, name, line, ReadNewPassword("설비 키"));
                break;
            case ["equipment", "key", var code]:
                await facilities.ChangeKeyAsync(code, ReadNewPassword("설비 키"));
                break;
            case ["equipment", "disable", var code]:
                await facilities.SetEquipmentActiveAsync(code, false);
                break;
            case ["migrate"]:
                break;   // 위에서 이미 했다
            case ["grant", var account]:
                await Database.GrantAsync(db, account);
                break;
            case ["import", var source]:
                if (db is not SqlServerMesDbContext) throw new DomainException("설정의 Database 를 SqlServer 로 바꾼 뒤 실행하세요.");
                foreach (var (table, rows) in await SqliteImport.RunAsync(Path.GetFullPath(source), db))
                    Console.WriteLine($"{table,-20} {rows,8:N0}행");
                break;
            default:
                Console.Error.WriteLine(Help);
                return 2;
        }
        Console.WriteLine("완료했습니다.");
        return 0;
    }

    // 비밀번호는 명령줄에 남지 않도록 따로 입력받는다.
    private static string ReadNewPassword(string name = "비밀번호")
    {
        var first = ReadPassword(name + ": ");
        if (first != ReadPassword("한 번 더: ")) throw new DomainException($"두 번 입력한 {name}가 다릅니다.");
        return first;
    }

    private static string ReadPassword(string prompt)
    {
        Console.Write(prompt);
        if (Console.IsInputRedirected) return Console.ReadLine() ?? "";

        var text = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter) break;
            if (key.Key == ConsoleKey.Backspace)
            {
                if (text.Length > 0) text.Length--;
            }
            else if (!char.IsControl(key.KeyChar)) text.Append(key.KeyChar);
        }
        Console.WriteLine();
        return text.ToString();
    }
}
