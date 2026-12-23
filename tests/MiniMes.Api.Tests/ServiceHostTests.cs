using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MiniMes.Shared;

namespace MiniMes.Api.Tests;

public sealed class ServiceHostTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"minimes-test-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public async Task 로그_파일은_설정한_수준을_따른다()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["LogFolder"] = _folder, ["Logging:LogLevel:Default"] = "Information", ["Logging:LogLevel:Noisy"] = "Warning",
        });
        builder.AddServiceHost("Test");
        await using (var app = builder.Build())
        {
            var logs = app.Services.GetRequiredService<ILoggerFactory>();
            logs.CreateLogger("Mine").LogInformation("남는 정보");
            logs.CreateLogger("Mine").LogDebug("자세한 내용");
            logs.CreateLogger("Noisy").LogInformation("시끄러운 정보");
            logs.CreateLogger("Noisy").LogWarning("남는 경고");
        }

        var text = await File.ReadAllTextAsync(Assert.Single(Directory.GetFiles(_folder, "Test-*.log")));
        Assert.Contains("남는 정보", text);
        Assert.Contains("남는 경고", text);
        Assert.DoesNotContain("자세한 내용", text);
        Assert.DoesNotContain("시끄러운 정보", text);
    }
}
