using System.Text.RegularExpressions;

namespace MiniMes.Core.Lots;

public enum LotKind { Unknown, Product, Material }

/// <summary>스캔한 글자가 제품 Lot 인지 원자재 Lot 인지 번호의 모양으로 구분한다. (EP21)</summary>
public static partial class LotCode
{
    public static string Normalize(string? code) => (code ?? "").Trim().ToUpperInvariant();

    public static LotKind KindOf(string? code) => Normalize(code) switch
    {
        var x when Product().IsMatch(x) => LotKind.Product,
        var x when Material().IsMatch(x) => LotKind.Material,
        _ => LotKind.Unknown,
    };

    [GeneratedRegex(@"^L[0-9]{6}-[^-\s]{1,3}-[0-9]{4}\z")]   // L270102-A-0001
    private static partial Regex Product();

    [GeneratedRegex(@"^M[0-9]{6}-[0-9]{4}\z")]               // M270102-0001
    private static partial Regex Material();
}
