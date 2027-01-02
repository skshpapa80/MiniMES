using Microsoft.EntityFrameworkCore;
using MiniMes.Core.Calendar;
using MiniMes.Core.Equipments;
using MiniMes.Core.Items;
using MiniMes.Core.Quality;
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

        // 처음 쓰는 라인 (EP22) — 설비는 공장마다 다르므로 화면에서 등록한다
        b.Entity<Line>().HasData(new Line { Code = "A", Name = "A 라인" });

        // 자주 쓰는 불량 코드 (EP13) — 관리자가 더 추가하거나 사용 중지할 수 있다
        b.Entity<DefectCode>().HasData(
            new DefectCode { Code = "SOLDER", Name = "납땜 불량" },
            new DefectCode { Code = "MISSING", Name = "부품 누락" },
            new DefectCode { Code = "SCRATCH", Name = "외관 긁힘" },
            new DefectCode { Code = "FUNC", Name = "기능 불량" },
            new DefectCode { Code = "ETC", Name = "기타" });

        // 기본 근무 달력 (EP14): 월~금 09~18시, 점심 1시간
        b.Entity<WorkPattern>().HasData(Enum.GetValues<DayOfWeek>().Select(day => new WorkPattern
        {
            Day = day, IsWorking = day is not (DayOfWeek.Saturday or DayOfWeek.Sunday),
            Start = new TimeOnly(9, 0), End = new TimeOnly(18, 0),
        }));
        b.Entity<WorkBreak>().HasData(
            new WorkBreak { Id = 1, Name = "점심", Start = new TimeOnly(12, 0), End = new TimeOnly(13, 0) });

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
