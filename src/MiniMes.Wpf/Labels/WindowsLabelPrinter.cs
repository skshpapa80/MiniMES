using System.Printing;
using System.Windows;
using System.Windows.Controls;
using MiniMes.Core.Common;
using MiniMes.Wpf.Views;
using Label = MiniMes.Core.Labels.Label;

namespace MiniMes.Wpf.Labels;

/// <summary>윈도우에 설치된 프린터로 인쇄한다. 라벨 프린터도 드라이버를 설치하면 여기에 나온다.</summary>
public class WindowsLabelPrinter : ILabelPrinter
{
    private const double Margin = 38;   // 1cm. 일반 프린터는 종이 끝까지 인쇄하지 못한다

    public Action<Label>? Choose()
    {
        var dialog = new PrintDialog();
        return dialog.ShowDialog() == true ? label => Print(dialog, label) : null;
    }

    private static void Print(PrintDialog dialog, Label label)
    {
        try
        {
            dialog.PrintVisual(Draw(label), label.Code);
        }
        catch (Exception ex) when (ex is PrintSystemException or PrintDialogException)
        {
            throw new DomainException($"발행은 기록했지만 인쇄하지 못했습니다. 프린터를 확인하고 사유를 적어 다시 발행하세요. ({ex.Message})");
        }
    }

    /// <summary>화면에 띄우지 않고 그린다.</summary>
    public static FrameworkElement Draw(Label label, double margin = Margin)
    {
        var page = new Border { Padding = new Thickness(margin), Child = new LabelView(label) };
        page.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        page.Arrange(new Rect(page.DesiredSize));
        page.UpdateLayout();
        return page;
    }
}
