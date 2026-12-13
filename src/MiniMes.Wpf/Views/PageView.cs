using System.Globalization;
using System.Windows.Controls;
using System.Windows.Data;
using MiniMes.Core.Items;
using MiniMes.Core.Lots;
using MiniMes.Core.WorkOrders;
using MiniMes.Wpf.ViewModels;

namespace MiniMes.Wpf.Views;

/// <summary>화면이 열릴 때마다 최신 데이터를 불러온다.</summary>
public abstract class PageView : UserControl
{
    protected PageView()
    {
        Loaded += async (_, _) =>
        {
            if (DataContext is PageViewModel page) await page.OpenAsync();
        };
    }
}

/// <summary>작업지시 상태를 한글로 표시.</summary>
public class WorkOrderStateConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        WorkOrderState.Created => "생성",
        WorkOrderState.Released => "확정",
        WorkOrderState.InProgress => "진행",
        WorkOrderState.Completed => "완료",
        WorkOrderState.Closed => "마감",
        _ => "",
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Lot 상태를 한글로 표시.</summary>
public class LotStatusConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        LotStatus.Waiting => "대기",
        LotStatus.Running => "진행",
        LotStatus.Finished => "종료",
        _ => "",
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>품목 유형을 한글로 표시.</summary>
public class ItemTypeConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        ItemType.Raw => "원자재",
        ItemType.SemiFinished => "반제품",
        ItemType.Finished => "완제품",
        _ => "",
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
