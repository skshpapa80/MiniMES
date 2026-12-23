using System.Text;
using MiniMes.Simulator;

// 설비 시뮬레이터: 진짜 설비 대신 MQTT 로 신호를 보낸다.
// MiniMes.Simulator [서버 주소] [설비,설비,...] [공정 시간(초)]
var server = new Uri(args.ElementAtOrDefault(0) ?? "http://localhost:5080");
var codes = (args.ElementAtOrDefault(1) ?? "SMT-01,ASSY-01,INSP-01").ToUpperInvariant().Split(',');
var seconds = int.TryParse(args.ElementAtOrDefault(2), out var s) && s > 0 ? s : 10;

var clients = codes.Select(code => new EquipmentClient(server, code, ReadKey($"{code} 키: "), Log)).ToList();
var line = new ProductionLine(clients, TimeSpan.FromSeconds(seconds), defectRate: 0.02, Random.Shared, Log);
using var stop = new CancellationTokenSource();
var running = line.RunAsync(stop.Token);

Console.WriteLine("""
    <Lot 번호> <수량>       라인에 Lot 투입 (바코드 스캔 대신)
    fault <설비> <내용>     고장
    clear <설비>            고장 해제
    quit                    종료
    """);
while (Console.ReadLine() is { } input && input.Trim() != "quit")
    switch (input.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries))
    {
        case ["fault", var code, var detail]: _ = line.FaultAsync(code, detail); break;
        case ["clear", var code]: _ = line.ClearAsync(code); break;
        case [var lot, var qty] when int.TryParse(qty, out var n) && n > 0: line.Put(lot, n); break;
        case []: break;
        default: Console.WriteLine("알 수 없는 명령입니다."); break;
    }

await stop.CancelAsync();
await running;
clients.ForEach(x => x.Dispose());

static void Log(string text) => Console.WriteLine($"{DateTime.Now:HH:mm:ss} {text}");

// 키는 명령줄에 남지 않도록 따로 입력받는다.
static string ReadKey(string prompt)
{
    Console.Write(prompt);
    if (Console.IsInputRedirected) return Console.ReadLine() ?? "";
    var text = new StringBuilder();
    while (Console.ReadKey(intercept: true) is { Key: not ConsoleKey.Enter } key)
        if (key.Key == ConsoleKey.Backspace) text.Length = Math.Max(0, text.Length - 1);
        else if (!char.IsControl(key.KeyChar)) text.Append(key.KeyChar);
    Console.WriteLine();
    return text.ToString();
}
