using MiniMes.Core.Services;

namespace MiniMes.Api;

/// <summary>
/// ReportFolder 를 정했으면 날마다 전날 보고서를 엑셀 파일로 저장한다. (EP18)
/// "아침 6시에 실행" 이 아니라 "있어야 하는데 없는 파일을 만든다". 서버가 꺼져 있던 날도 켜지면 채워진다.
/// </summary>
public class ReportWriter(ScopedRunner run, IConfiguration config, TimeProvider clock, ILogger<ReportWriter> logger) : BackgroundService
{
    public const int KeepUpDays = 7;   // 이만큼 지난 날까지 채운다
    private static readonly TimeSpan CheckEvery = TimeSpan.FromMinutes(10);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (config["ReportFolder"] is not { Length: > 0 } folder) return;
        while (true)
        {
            await WriteMissingAsync(folder, ct);
            await Task.Delay(CheckEvery, clock, ct);
        }
    }

    public async Task<int> WriteMissingAsync(string folder, CancellationToken ct = default)
    {
        // 설비가 늦게 보내는 신호를 기다리려고 자정이 아니라 다음 날 아침에 만든다
        var now = clock.GetLocalNow().DateTime - config.GetValue("ReportTime", new TimeOnly(6, 0)).ToTimeSpan();
        var last = DateOnly.FromDateTime(now).AddDays(-1);

        var written = 0;
        for (var date = last.AddDays(1 - KeepUpDays); date <= last; date = date.AddDays(1))
        {
            var path = Path.Combine(folder, ReportWorkbook.FileName(date));
            if (File.Exists(path)) continue;   // 이미 만든 파일은 덮어쓰지 않는다
            try
            {
                await WriteAsync(path, date, ct);
                written++;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                // 여기서 나간 예외는 서버 전체를 멈춘다. 보고서 때문에 생산이 멈추면 안 된다.
                logger.LogError(ex, "{Date} 보고서를 저장하지 못했습니다. {Minutes}분 뒤에 다시 시도합니다.", date, CheckEvery.TotalMinutes);
            }
        }
        return written;
    }

    private async Task WriteAsync(string path, DateOnly date, CancellationToken ct)
    {
        var file = ReportWorkbook.Create(await run.RunAsync<ReportService, DailyReport>(s => s.GetAsync(date)));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        // 쓰다가 꺼져도 반쪽짜리 파일이 완성된 이름으로 남지 않는다
        await File.WriteAllBytesAsync(path + ".tmp", file, ct);
        File.Move(path + ".tmp", path);
        logger.LogInformation("보고서를 저장했습니다: {Path}", path);
    }
}
