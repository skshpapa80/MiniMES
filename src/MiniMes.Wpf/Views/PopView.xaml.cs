using System.Windows;
using System.Windows.Controls.Primitives;

namespace MiniMes.Wpf.Views;

public partial class PopView : PageView
{
    public PopView()
    {
        InitializeComponent();

        // 화면이 열릴 때와 버튼을 누른 뒤, 다음 스캔을 받도록 바코드 칸에 포커스를 둔다.
        Loaded += (_, _) => BarcodeBox.Focus();
        AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((_, _) => BarcodeBox.Focus()));
    }
}
