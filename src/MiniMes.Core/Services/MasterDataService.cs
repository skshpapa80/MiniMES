using MiniMes.Core.Abstractions;
using MiniMes.Core.Audit;
using MiniMes.Core.Common;
using MiniMes.Core.Equipments;
using MiniMes.Core.Items;
using MiniMes.Core.Routes;

namespace MiniMes.Core.Services;

/// <summary>기준정보 조회·등록. WPF, Web API, Blazor 가 함께 사용한다.</summary>
public class MasterDataService(IItemRepository items, IRouteRepository routes, IEquipmentRepository equipments,
    AuditTrail audit, IUnitOfWork unitOfWork)
{
    public Task<IReadOnlyList<Item>> GetItemsAsync() => items.ListAsync();
    public Task<IReadOnlyList<string>> GetRouteCodesAsync() => routes.ListCodesAsync();
    public Task<IReadOnlyList<RouteStep>> GetStepsAsync(string routeCode) => routes.GetStepsAsync(routeCode);

    public async Task<Item> RegisterItemAsync(
        string code, string name, ItemType type, string? spec, string unit, string? routeCode)
    {
        var item = new Item
        {
            ItemCode = Code(code, "품목 코드", 30),
            ItemName = Required(name, "품목명", 100),
            ItemType = type,
            Spec = Optional(spec, "규격", 200),
            Unit = Required(unit, "단위", 10),
            RouteCode = Optional(routeCode, "루트 코드", 30),
        };

        if (await items.FindAsync(item.ItemCode) != null)
            throw new DomainException($"이미 등록된 품목 코드입니다: {item.ItemCode}");
        if (item.RouteCode != null && (await routes.GetStepsAsync(item.RouteCode)).Count == 0)
            throw new DomainException($"없는 공정 루트입니다: {item.RouteCode}");

        await items.AddAsync(item);
        await audit.WriteAsync(AuditAction.ItemRegistered, item.ItemCode, $"{item.ItemName}, 루트 {item.RouteCode ?? "-"}");
        await unitOfWork.SaveChangesAsync();
        return item;
    }

    public async Task<RouteStep> RegisterStepAsync(
        string routeCode, int opSeq, string opCode, string opName, string? equipment, bool isInspection,
        double stdSeconds = 0)
    {
        if (!double.IsFinite(stdSeconds) || stdSeconds < 0)
            throw new DomainException("표준 시간은 0 이상이어야 합니다.");
        if (opSeq <= 0) throw new DomainException("공정 순서는 1 이상이어야 합니다.");

        var step = new RouteStep
        {
            RouteCode = Code(routeCode, "루트 코드", 30),
            OpSeq = opSeq,
            OpCode = Code(opCode, "공정 코드", 20),
            OpName = Required(opName, "공정명", 100),
            EquipmentCode = (await equipments.FindUsableAsync(equipment))?.Code,
            IsInspection = isInspection,
            StdSeconds = stdSeconds,
        };

        if ((await routes.GetStepsAsync(step.RouteCode)).Any(x => x.OpSeq == opSeq))
            throw new DomainException($"{step.RouteCode} 에 이미 {opSeq}번 공정이 있습니다.");

        await routes.AddAsync(step);
        await audit.WriteAsync(AuditAction.StepRegistered, step.RouteCode, $"{step.OpSeq} {step.OpCode} {step.OpName}");
        await unitOfWork.SaveChangesAsync();
        return step;
    }

    private static string Code(string? value, string label, int max) => Required(value, label, max).ToUpperInvariant();

    private static string Required(string? value, string label, int max) =>
        Optional(value, label, max) ?? throw new DomainException($"{label}을(를) 입력하세요.");

    private static string? Optional(string? value, string label, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var text = value.Trim();
        return text.Length <= max ? text : throw new DomainException($"{label}은(는) {max}자 이하로 입력하세요.");
    }
}
