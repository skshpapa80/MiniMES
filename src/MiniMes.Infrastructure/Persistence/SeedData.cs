using Microsoft.EntityFrameworkCore;
using MiniMes.Core.Items;
using MiniMes.Core.Routes;

namespace MiniMes.Infrastructure.Persistence;

/// <summary>마이그레이션에 포함되는 기준정보.</summary>
internal static class SeedData
{
    public static void Apply(ModelBuilder b)
    {
        b.Entity<Item>().HasData(
            new Item { ItemCode = "RM-PCB", ItemName = "PCB 기판", ItemType = ItemType.Raw },
            new Item { ItemCode = "SF-BRD", ItemName = "실장 보드", ItemType = ItemType.SemiFinished },
            new Item
            {
                ItemCode = "FG-100", ItemName = "센서 모듈",
                ItemType = ItemType.Finished, RouteCode = "R-FG100",
            });

        b.Entity<RouteStep>().HasData(
            new RouteStep { RouteCode = "R-FG100", OpSeq = 10, OpCode = "SMT", OpName = "SMT 실장", StdSeconds = 20 },
            new RouteStep { RouteCode = "R-FG100", OpSeq = 20, OpCode = "ASSY", OpName = "조립", StdSeconds = 30 },
            new RouteStep
            {
                RouteCode = "R-FG100", OpSeq = 30, OpCode = "INSP",
                OpName = "최종 검사", IsInspection = true, StdSeconds = 15,
            });
    }
}
