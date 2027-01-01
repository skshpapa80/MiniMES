using MiniMes.ApiClient;
using MiniMes.Core.Common;
using MiniMes.Core.Labels;

namespace MiniMes.Wpf.Labels;

public interface ILabelPrinter
{
    /// <summary>프린터를 고른다. 취소하면 null, 고르면 인쇄하는 함수.</summary>
    Action<Label>? Choose();
}

/// <summary>프린터 고르기 → 발행 기록 → 인쇄. Lot 화면과 원자재 화면이 함께 쓴다. (EP20)</summary>
public class LabelIssuer(MesApiClient api, ILabelPrinter printer)
{
    /// <summary>화면에 보여 줄 결과. 프린터 창에서 취소하면 기록하지 않고 null.</summary>
    public async Task<string?> IssueAsync(string code, string? reason)
    {
        var label = (await api.GetLabelsAsync(code)).Single();
        if (label.Issued > 0 && string.IsNullOrWhiteSpace(reason))
            throw new DomainException($"이미 발행한 라벨입니다: {label.Code} ({label.Issued}회). 다시 발행하는 사유를 입력하세요.");
        if (printer.Choose() is not { } print) return null;

        label = (await api.IssueLabelsAsync([code], reason)).Single();   // 기록 없는 라벨이 나가지 않게, 기록이 먼저다
        print(label);
        return $"라벨을 인쇄했습니다: {label.Code}" + (label.IsReissue ? $" (재발행 {label.Issued})" : "");
    }
}
