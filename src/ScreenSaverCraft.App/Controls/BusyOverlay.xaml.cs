using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;

namespace ScreenSaverCraft.App.Controls;

/// <summary>
/// 오래 걸리는 작업 중에 모달 창 위에 회전하는 스피너와 현재 상태를 표시하는 오버레이.
/// 반투명 배경은 창을 덮지만 클릭은 통과시켜 닫기 버튼으로 작업을 취소할 수 있게 한다.
/// </summary>
public partial class BusyOverlay : UserControl
{
    public static readonly DependencyProperty MessageProperty = DependencyProperty.Register(
        nameof(Message), typeof(string), typeof(BusyOverlay),
        new PropertyMetadata("작업 중입니다...", OnMessageChanged));

    public BusyOverlay()
    {
        InitializeComponent();
    }

    /// <summary>오버레이에 표시할 작업 상태 문구.</summary>
    public string Message
    {
        get => (string)GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
    }

    /// <summary>작업 중이면 스피너를 회전시키며 메시지를 표시하고, 끝나면 숨긴다.</summary>
    public void SetBusy(bool busy, string? message = null)
    {
        if (!string.IsNullOrWhiteSpace(message)) Message = message;
        Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        if (FindResource("BusySpinnerStoryboard") is Storyboard storyboard)
        {
            if (busy) storyboard.Begin(this, true);
            else storyboard.Stop(this);
        }
    }

    private static void OnMessageChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is BusyOverlay overlay)
            overlay.MessageText.Text = e.NewValue as string ?? string.Empty;
    }
}
