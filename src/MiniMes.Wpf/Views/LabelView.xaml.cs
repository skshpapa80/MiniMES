using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MiniMes.ApiClient;
using Label = MiniMes.Core.Labels.Label;

namespace MiniMes.Wpf.Views;

/// <summary>라벨 한 장 (80×50mm). 웹의 LabelCard 와 같은 내용을 그린다. (EP20)</summary>
public partial class LabelView : UserControl
{
    public LabelView(Label label)
    {
        InitializeComponent();
        var (data, size) = QrPath.Create(label.Code);
        Qr.Data = Geometry.Parse(data);
        QrArea.Width = QrArea.Height = size;
        Again.Visibility = label.IsReissue ? Visibility.Visible : Visibility.Collapsed;
        DataContext = label;
    }
}
