using MiniMes.Core.Equipments;
using MiniMes.Core.Services;

namespace MiniMes.Core.Tests;

public class ReportTests
{
    private static readonly DateTime Day = new(2026, 11, 30);

    private static EquipmentEvent E(string code, EquipmentEventType type, double hour, string? detail = null) => new()
    {
        EquipmentCode = code, MessageId = Guid.NewGuid(), Type = type, At = Day.AddHours(hour), ReceivedAt = Day.AddHours(hour), Detail = detail,
    };

    private static IReadOnlyList<FaultPeriod> Faults(double untilHour, params EquipmentEvent[] events) =>
        ReportService.FaultsOf(events, Day, Day.AddHours(untilHour));

    [Fact]
    public void 고장과_해제를_설비마다_짝지어_시간을_센다()
    {
        var rows = Faults(24, E("B", EquipmentEventType.Clear, 11), E("A", EquipmentEventType.Fault, 9, "노즐"),
            E("B", EquipmentEventType.Fault, 10, "벨트"), E("A", EquipmentEventType.Fault, 9.5, "또 보냄"), E("A", EquipmentEventType.Clear, 9.75),
            E("A", EquipmentEventType.Clear, 9.8));
        Assert.Equal([("A", "노즐", 45), ("B", "벨트", 60)], rows.Select(x => (x.Equipment, x.Detail, x.Minutes)));
    }

    [Fact]
    public void 자정을_넘긴_고장은_그날_몫만_센다()
    {
        var rows = Faults(10, E("A", EquipmentEventType.Fault, -30), E("A", EquipmentEventType.Clear, 2),
            E("B", EquipmentEventType.Fault, 9), E("C", EquipmentEventType.Fault, -5), E("C", EquipmentEventType.Clear, -4));
        Assert.Equal([("A", 120), ("B", 60)], rows.Select(x => (x.Equipment, x.Minutes)));   // C 는 전날 끝났다
        Assert.Null(rows[1].To);                                                             // 아직 고장 중
    }
}
