using MiniMes.Core.Abstractions;
using MiniMes.Core.Audit;
using MiniMes.Core.Common;
using MiniMes.Core.Quality;
using MiniMes.Core.Routes;

namespace MiniMes.Core.Services;

/// <summary>파레토 한 줄 — 많은 불량부터, 누적 비율과 함께</summary>
public record DefectParetoRow(string Code, string Name, int Qty, double Share, double CumulativeShare);

/// <summary>공정별 투입 수량과 불량률. 검사 공정은 IsInspection.</summary>
public record StepQualityRow(int OpSeq, string StepCode, bool IsInspection, int InputQty, int DefectQty, double DefectRate);

public record QualityReport(DateTime From, DateTime To, int DefectQty,
    IReadOnlyList<DefectParetoRow> Pareto, IReadOnlyList<StepQualityRow> Steps);

/// <summary>불량 코드 관리와 품질 분석.</summary>
public class QualityService(
    IDefectCodeRepository codes, ILotRepository lots, IItemRepository items, IRouteRepository routes,
    AuditTrail audit, IUnitOfWork unitOfWork)
{
    public const int MaxDays = 31;
    public const string Uncoded = "-";   // 코드 없이 수량만 남은 불량

    public Task<IReadOnlyList<DefectCode>> GetCodesAsync() => codes.ListAsync();

    public async Task<DefectCode> RegisterCodeAsync(string code, string name)
    {
        var key = code?.Trim().ToUpperInvariant() ?? "";
        if (key.Length is < 1 or > 20 || !key.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            throw new DomainException("불량 코드는 영문 · 숫자 · - · _ 로 20자 이하로 입력하세요.");
        var text = name?.Trim() ?? "";
        if (text.Length is < 1 or > 50) throw new DomainException("불량 이름은 1~50자로 입력하세요.");
        if (await codes.FindAsync(key) != null) throw new DomainException($"이미 등록된 불량 코드입니다: {key}");

        var defect = new DefectCode { Code = key, Name = text };
        await codes.AddAsync(defect);
        await audit.WriteAsync(AuditAction.DefectCodeRegistered, key, text);
        await unitOfWork.SaveChangesAsync();
        return defect;
    }

    /// <summary>지우지 않고 사용 중지 — 지난 불량 기록이 이 코드를 가리키고 있다.</summary>
    public async Task<DefectCode> SetActiveAsync(string code, bool active)
    {
        var defect = await codes.FindAsync(code.Trim().ToUpperInvariant())
                     ?? throw new DomainException($"없는 불량 코드입니다: {code}");
        if (defect.IsActive == active) return defect;
        defect.IsActive = active;
        await audit.WriteAsync(AuditAction.DefectCodeChanged, defect.Code, active ? "사용" : "사용 중지");
        await unitOfWork.SaveChangesAsync();
        return defect;
    }

    /// <summary>기간 안에 완료한 공정의 불량 — 코드별 파레토와 공정별 불량률.</summary>
    public async Task<QualityReport> GetReportAsync(DateTime from, DateTime to)
    {
        if (to <= from) throw new DomainException("끝 날짜는 시작 날짜보다 뒤여야 합니다.");
        if ((to - from).TotalDays > MaxDays) throw new DomainException($"최대 {MaxDays}일까지 조회할 수 있습니다.");

        var names = (await codes.ListAsync()).ToDictionary(x => x.Code, x => x.Name);
        names[Uncoded] = "코드 없음 (EP13 이전)";
        var routeOf = new Dictionary<string, IReadOnlyList<RouteStep>>();
        var byCode = new Dictionary<string, int>();
        var bySteps = new Dictionary<(int OpSeq, string Code), (bool Insp, int In, int Defect)>();

        foreach (var lot in await lots.ListByPeriodAsync(from, to))
        {
            if (!routeOf.TryGetValue(lot.ItemCode, out var steps))
            {
                var route = (await items.FindAsync(lot.ItemCode))?.RouteCode;
                routeOf[lot.ItemCode] = steps = route == null ? [] : await routes.GetStepsAsync(route);
            }
            foreach (var h in lot.Histories.Where(h => h.TrackOutDt >= from && h.TrackOutDt < to))
            {
                var insp = steps.FirstOrDefault(s => s.OpSeq == h.OpSeq)?.IsInspection ?? false;
                var key = (h.OpSeq, h.StepCode);
                var (_, input, defect) = bySteps.GetValueOrDefault(key);
                bySteps[key] = (insp, input + h.GoodQty + h.DefectQty, defect + h.DefectQty);
                var coded = 0;
                foreach (var d in lot.Defects.Where(d => d.OpSeq == h.OpSeq))
                {
                    byCode[d.DefectCode] = byCode.GetValueOrDefault(d.DefectCode) + d.Qty;
                    coded += d.Qty;
                }
                if (h.DefectQty > coded)   // EP13 이전 기록: 수량만 있고 코드가 없다
                    byCode[Uncoded] = byCode.GetValueOrDefault(Uncoded) + h.DefectQty - coded;
            }
        }

        var total = byCode.Values.Sum();
        var cumulative = 0;
        var pareto = byCode.OrderByDescending(x => x.Value).ThenBy(x => x.Key).Select(x =>
        {
            cumulative += x.Value;
            return new DefectParetoRow(x.Key, names.GetValueOrDefault(x.Key, x.Key), x.Value,
                (double)x.Value / total, (double)cumulative / total);
        }).ToList();
        var stepRows = bySteps.OrderBy(x => x.Key.OpSeq).Select(x => new StepQualityRow(
            x.Key.OpSeq, x.Key.Code, x.Value.Insp, x.Value.In, x.Value.Defect,
            x.Value.In == 0 ? 0 : (double)x.Value.Defect / x.Value.In)).ToList();
        return new QualityReport(from, to, total, pareto, stepRows);
    }
}
