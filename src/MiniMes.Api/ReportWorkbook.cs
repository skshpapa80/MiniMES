using ClosedXML.Excel;
using MiniMes.Core.Services;

namespace MiniMes.Api;

/// <summary>일일 생산 보고서를 엑셀 파일로 만든다. 서버에 Excel 이 없어도 된다. (EP18)</summary>
public static class ReportWorkbook
{
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private const string Count = "#,##0", Rate = "0.0%", Time = "mm-dd hh:mm";

    public static string FileName(DateOnly date) => $"일일생산보고서_{date:yyyy-MM-dd}.xlsx";

    public static byte[] Create(DailyReport r)
    {
        using var book = new XLWorkbook();
        Summary(book, r);
        Table(book, "작업지시", r.Orders,
            ("작업지시", 18, null, x => x.OrderNo), ("품목", 12, null, x => x.ItemCode), ("품목 이름", 18, null, x => x.ItemName),
            ("목표", 10, Count, x => x.GoalQty), ("양품", 10, Count, x => x.Good), ("불량", 10, Count, x => x.Defect),
            ("누계 양품", 11, Count, x => x.TotalGood), ("누계 불량", 11, Count, x => x.TotalDefect), ("달성률", 10, Rate, x => x.Progress));
        Table(book, "라인", r.Day.Lines,
            ("라인", 16, null, x => x.Code), ("이름", 18, null, x => x.Name), ("계획(분)", 11, Count, x => x.PlannedMinutes),
            ("가동(분)", 11, Count, x => x.RunMinutes), ("가동률", 10, Rate, x => Cell(x.Result.Availability)),
            ("성능", 10, Rate, x => Cell(x.Result.Performance)), ("품질", 10, Rate, x => Cell(x.Result.Quality)),
            ("OEE", 10, Rate, x => Cell(x.Result.Oee)), ("완성", 10, Count, x => x.FinishedGood), ("불량", 10, Count, x => x.Defect));
        Table(book, "설비", r.Day.Equipments,
            ("설비", 16, null, x => x.Code), ("계획(분)", 11, Count, x => x.PlannedMinutes), ("가동(분)", 11, Count, x => x.RunMinutes),
            ("가동률", 10, Rate, x => Cell(x.Result.Availability)), ("성능", 10, Rate, x => Cell(x.Result.Performance)),
            ("품질", 10, Rate, x => Cell(x.Result.Quality)), ("OEE", 10, Rate, x => Cell(x.Result.Oee)),
            ("양품", 10, Count, x => x.Good), ("불량", 10, Count, x => x.Defect));
        Table(book, "설비 고장", r.Faults,
            ("설비", 16, null, x => x.Equipment), ("내용", 34, null, x => Cell(x.Detail)), ("시작", 14, Time, x => x.From),
            ("해제", 14, Time, x => Cell(x.To)), ("이날 정지(분)", 14, Count, x => x.Minutes));
        Table(book, "불량", r.Defects,
            ("코드", 14, null, x => x.Code), ("이름", 24, null, x => x.Name), ("수량", 10, Count, x => x.Qty),
            ("비율", 10, Rate, x => x.Share), ("누적", 10, Rate, x => x.CumulativeShare));
        Table(book, "원자재", r.Materials,
            ("품목", 16, null, x => x.ItemCode), ("이름", 24, null, x => x.ItemName), ("투입 수량", 12, Count, x => x.Qty),
            ("사용한 Lot", 12, Count, x => x.LotCount));
        Table(book, "공정 이력", r.Runs,
            ("Lot", 18, null, x => x.LotId), ("작업지시", 18, null, x => x.OrderNo), ("품목 이름", 16, null, x => x.ItemName),
            ("순서", 7, null, x => x.OpSeq), ("공정", 9, null, x => x.StepCode), ("설비", 12, null, x => Cell(x.Equipment)),
            ("투입", 13, Time, x => x.In), ("완료", 13, Time, x => Cell(x.Out)), ("양품", 9, Count, x => x.Good), ("불량", 9, Count, x => x.Defect),
            ("투입자", 14, null, x => Cell(x.InUser)), ("완료자", 14, null, x => Cell(x.OutUser)));
        if (r.Manuals.Count > 0)
            Table(book, "직접 등록", r.Manuals,
                ("작업지시", 18, null, x => x.OrderNo), ("내용", 34, null, x => Cell(x.Detail)), ("등록자", 14, null, x => x.UserId),
                ("시각", 14, Time, x => x.At));

        using var file = new MemoryStream();
        book.SaveAs(file);
        return file.ToArray();
    }

    private static void Summary(XLWorkbook book, DailyReport r)
    {
        var sheet = book.AddWorksheet("요약");
        sheet.Column(1).Width = 22;
        sheet.Columns(2, 3).Width = 18;
        sheet.Cell(1, 1).Value = "일일 생산 보고서";
        sheet.Cell(1, 1).Style.Font.SetBold().Font.SetFontSize(18);
        sheet.Cell(2, 1).Value = $"{r.Date:yyyy-MM-dd} · {r.Day.Plan.Summary}";
        sheet.Cell(3, 1).Value = $"작성 {r.CreatedAt:yyyy-MM-dd HH:mm} · {(r.IsClosed ? "마감" : "집계 중 - 숫자가 더 바뀔 수 있습니다")}";

        var before = r.Previous;
        (string Name, XLCellValue Value, XLCellValue Before, string Format)[] rows =
        [
            ("완성 수량", r.Day.FinishedGood, Cell(before?.Good), Count),
            ("불량 수량", r.Day.Defect, Cell(before?.Defect), Count),
            ("불량률", Cell(r.DefectRate), Blank.Value, Rate),
            ("OEE", Cell(r.Day.Day.Oee), Cell(before?.Oee), Rate),
            ("가동률", Cell(r.Day.Day.Availability), Blank.Value, Rate),
            ("성능", Cell(r.Day.Day.Performance), Blank.Value, Rate),
            ("품질", Cell(r.Day.Day.Quality), Blank.Value, Rate),
            ("공정 진행 중 Lot", r.RunningLots, Blank.Value, Count),
        ];
        Header(sheet.Cell(5, 1), "항목");
        Header(sheet.Cell(5, 2), "값");
        Header(sheet.Cell(5, 3), before == null ? "앞 근무일" : $"앞 근무일 {before.Date:MM-dd}");
        for (var i = 0; i < rows.Length; i++)
        {
            sheet.Cell(6 + i, 1).Value = rows[i].Name;
            sheet.Cell(6 + i, 2).Value = rows[i].Value;
            sheet.Cell(6 + i, 3).Value = rows[i].Before;
            sheet.Range(6 + i, 2, 6 + i, 3).Style.NumberFormat.Format = rows[i].Format;
        }
        Border(sheet.Range(5, 1, 5 + rows.Length, 3));
        if (r.Manuals.Count > 0)
            sheet.Cell(7 + rows.Length, 1).Value = $"Lot 없이 직접 등록한 실적 {r.Manuals.Count}건은 합계에 없습니다. '직접 등록' 시트를 보세요.";
        Page(sheet);
    }

    /// <summary>글자로 만든 표가 아니라 숫자는 숫자로, 날짜는 날짜로 넣는다. 그래야 받은 사람이 합계와 필터를 쓸 수 있다.</summary>
    private static void Table<T>(XLWorkbook book, string name, IReadOnlyList<T> rows,
        params (string Head, double Width, string? Format, Func<T, XLCellValue> Value)[] columns)
    {
        var sheet = book.AddWorksheet(name);
        for (var c = 0; c < columns.Length; c++)
        {
            var (head, width, format, value) = columns[c];
            sheet.Column(c + 1).Width = width;   // 자동 맞춤은 서버에 글꼴이 있어야 해서 직접 정한다
            Header(sheet.Cell(1, c + 1), head);
            for (var i = 0; i < rows.Count; i++)
            {
                var cell = sheet.Cell(i + 2, c + 1);
                cell.Value = value(rows[i]);     // 글자는 '=' 로 시작해도 수식이 되지 않는다
                if (format != null) cell.Style.NumberFormat.Format = format;
            }
        }
        if (rows.Count == 0) sheet.Cell(2, 1).Value = "없음";
        var range = sheet.Range(1, 1, Math.Max(2, rows.Count + 1), columns.Length);
        Border(range);
        if (rows.Count > 0) range.SetAutoFilter();
        sheet.SheetView.FreezeRows(1);
        sheet.PageSetup.SetRowsToRepeatAtTop(1, 1);
        Page(sheet);
    }

    private static void Header(IXLCell cell, string text)
    {
        cell.Value = text;
        cell.Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.FromHtml("#E2E8F0"));
    }

    private static void Border(IXLRange range) =>
        range.Style.Border.SetInsideBorder(XLBorderStyleValues.Thin).Border.SetOutsideBorder(XLBorderStyleValues.Thin);

    private static void Page(IXLWorksheet sheet)
    {
        sheet.PageSetup.PaperSize = XLPaperSize.A4Paper;
        sheet.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        sheet.PageSetup.FitToPages(1, 0);   // 폭은 한 장에, 길이는 필요한 만큼
    }

    // 값이 없으면 0 이 아니라 빈 칸
    private static XLCellValue Cell(string? value) => value == null ? Blank.Value : value;
    private static XLCellValue Cell(int? value) => value is { } v ? v : Blank.Value;
    private static XLCellValue Cell(double? value) => value is { } v ? v : Blank.Value;
    private static XLCellValue Cell(DateTime? value) => value is { } v ? v : Blank.Value;
}
