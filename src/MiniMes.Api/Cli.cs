using System.Text;
using Microsoft.EntityFrameworkCore;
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
        MiniMes.Api equipment add <설비 코드> <이름>
        MiniMes.Api equipment key <설비 코드>
        MiniMes.Api equipment disable <설비 코드>
        MiniMes.Api backup <파일>
        """;

    public static bool IsCommand(string[] args) => args is ["user" or "equipment" or "backup", ..];

    public static async Task<int> RunAsync(IServiceProvider services, string[] args)
    {
        await using var scope = services.CreateAsyncScope();
        var equipments = scope.ServiceProvider.GetRequiredService<EquipmentService>();
        var users = scope.ServiceProvider.GetRequiredService<UserService>();
        try
        {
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
                case ["equipment", "add", var code, var name]:
                    await equipments.AddAsync(code, name, ReadNewPassword("설비 키"));
                    break;
                case ["equipment", "key", var code]:
                    await equipments.ChangeKeyAsync(code, ReadNewPassword("설비 키"));
                    break;
                case ["equipment", "disable", var code]:
                    await equipments.DisableAsync(code);
                    break;
                case ["backup", var file]:
                    var path = Path.GetFullPath(file);
                    if (File.Exists(path)) throw new DomainException($"이미 있는 파일입니다: {path}");
                    // 서버가 켜져 있어도 안전하게 복사된다
                    await scope.ServiceProvider.GetRequiredService<MesDbContext>()
                        .Database.ExecuteSqlAsync($"VACUUM INTO {path}");
                    break;
                default:
                    Console.Error.WriteLine(Help);
                    return 2;
            }
            Console.WriteLine("완료했습니다.");
            return 0;
        }
        catch (DomainException ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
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
