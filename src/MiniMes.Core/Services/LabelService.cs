using MiniMes.Core.Abstractions;
using MiniMes.Core.Audit;
using MiniMes.Core.Common;
using MiniMes.Core.Labels;

namespace MiniMes.Core.Services;

/// <summary>제품 Lot 과 원자재 Lot 의 라벨 발행. (EP20)</summary>
public class LabelService(
    ILabelRepository labels, ILotRepository lots, IMaterialLotRepository materials, IItemRepository items,
    AuditTrail audit, IUnitOfWork unitOfWork, TimeProvider clock)
{
    public const int MaxLabels = 50;   // 한 번에 인쇄하는 장수

    /// <summary>인쇄하기 전에 보여 줄 내용. 기록은 남기지 않는다.</summary>
    public async Task<IReadOnlyList<Label>> GetAsync(IReadOnlyList<string> codes)
    {
        var wanted = codes.Select(x => x.Trim().ToUpperInvariant()).Distinct().ToList();
        if (wanted.Count is < 1 or > MaxLabels) throw new DomainException($"라벨은 한 번에 1~{MaxLabels}장까지 발행할 수 있습니다.");
        var result = new List<Label>();
        foreach (var code in wanted) result.Add(await CreateAsync(code));
        return result;
    }

    /// <summary>발행을 기록하고, 인쇄할 내용을 돌려준다. 한 장이라도 거부되면 아무것도 기록하지 않는다.</summary>
    public async Task<IReadOnlyList<Label>> IssueAsync(IReadOnlyList<string> codes, string? reason)
    {
        var why = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (why?.Length > LabelIssue.MaxReason) throw new DomainException($"사유는 {LabelIssue.MaxReason}자 이하로 입력하세요.");

        var result = new List<Label>();
        foreach (var label in await GetAsync(codes))
        {
            var again = label.Issued > 0;
            if (again && why == null)
                throw new DomainException($"이미 발행한 라벨입니다: {label.Code} ({label.Issued}회). 다시 발행하는 사유를 입력하세요.");

            var number = label.Issued + 1;   // 동시에 발행하면 번호가 겹쳐 한쪽이 거부되고, 처음부터 다시 한다
            await labels.AddAsync(new LabelIssue
            {
                Code = label.Code, IssueNo = number, Reason = again ? why : null,
                IssuedAt = clock.GetLocalNow().DateTime, IssuedBy = audit.UserId,
            });
            await audit.WriteAsync(again ? AuditAction.LabelReissued : AuditAction.LabelIssued, label.Code,
                again ? $"{number}번째, 사유: {why}" : null);
            result.Add(label with { Issued = number });
        }
        await unitOfWork.SaveChangesAsync();
        return result;
    }

    private async Task<Label> CreateAsync(string code)
    {
        if (await materials.FindAsync(code) is { } m)
            return await CreateAsync(code, "원자재", m.ItemCode, m.ReceivedQty,
                new("입고일", m.ReceivedOn.ToString("yyyy-MM-dd")), new("공급사 Lot", m.SupplierLot ?? "-"));
        if (await lots.FindAsync(code) is { } lot)   // 불량이 나와 줄어들기 전의 처음 수량
            return await CreateAsync(code, "제품", lot.ItemCode, lot.Qty + lot.Defects.Sum(x => x.Qty),
                new LabelField("작업지시", lot.OrderNo));
        throw new DomainException($"등록되지 않은 Lot 입니다: {code}");
    }

    private async Task<Label> CreateAsync(string code, string kind, string itemCode, int qty, params LabelField[] fields)
    {
        var item = await items.FindAsync(itemCode) ?? throw new DomainException($"없는 품목입니다: {itemCode}");
        return new Label(code, kind, item.ItemCode, item.ItemName,
            [new("수량", $"{qty:N0} {item.Unit}"), .. fields], await labels.CountAsync(code));
    }
}
