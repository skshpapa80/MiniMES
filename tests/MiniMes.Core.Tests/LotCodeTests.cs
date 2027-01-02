using MiniMes.Core.Lots;

namespace MiniMes.Core.Tests;

public class LotCodeTests
{
    [Theory]
    [InlineData("L270102-A-0001", LotKind.Product)]
    [InlineData(" l270102-abc-0001 ", LotKind.Product)]
    [InlineData("M270102-0001", LotKind.Material)]
    [InlineData("m270102-0001\r\n", LotKind.Material)]
    [InlineData("M270102-0001-A", LotKind.Unknown)]
    [InlineData("XM270102-0001", LotKind.Unknown)]
    [InlineData("M270102-0001 M270102-0002", LotKind.Unknown)]
    [InlineData("WO-270102-0001", LotKind.Unknown)]
    [InlineData("https://example.com/M270102-0001", LotKind.Unknown)]
    [InlineData("", LotKind.Unknown)]
    [InlineData(null, LotKind.Unknown)]
    public void 번호의_모양으로_제품과_원자재를_구분한다(string? code, LotKind expected) =>
        Assert.Equal(expected, LotCode.KindOf(code));

    [Theory]
    [InlineData("A")]
    [InlineData("abc")]
    public void 새로_만든_Lot_번호는_제품으로_본다(string line) =>
        Assert.Equal(LotKind.Product, LotCode.KindOf(LotIdGenerator.Create(new DateTime(2027, 1, 2), line, 9999)));
}
