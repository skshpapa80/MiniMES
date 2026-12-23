using Serilog;
using Serilog.Extensions.Logging;

namespace MiniMes.Shared;

public static class ServiceHost
{
    /// <summary>Windows 서비스로 실행할 수 있게 하고, LogFolder 를 정했으면 파일에도 로그를 남긴다. (EP17)</summary>
    public static void AddServiceHost(this WebApplicationBuilder builder, string name)
    {
        builder.Services.AddWindowsService(o => o.ServiceName = name);   // 직접 실행하면 아무 일도 하지 않는다

        if (builder.Configuration["LogFolder"] is not { Length: > 0 } folder) return;
        // AddSerilog() 는 Logging 설정을 무시하고 모두 남긴다. 직접 등록해야 설정한 수준을 따른다.
        builder.Services.AddSingleton<ILoggerProvider>(_ => new SerilogLoggerProvider(new LoggerConfiguration()
            .MinimumLevel.Verbose()   // 무엇을 남길지는 appsettings.json 의 Logging 이 정한다
            .WriteTo.File(Path.Combine(folder, name + "-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 31,                                // 오래된 파일은 지운다
                fileSizeLimitBytes: 50_000_000, rollOnFileSizeLimit: true, // 하루에 폭주해도 디스크를 채우지 않는다
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {SourceContext}: {Message}{NewLine}{Exception}")
            .CreateLogger(), dispose: true));
    }
}
