using ScreenSaverCraft.App.Controls;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ScreenSaverCraft.App.Windows;

public partial class ColorPickerWindow : Window
{
    private bool _updating;
    private bool _hexValid = true;
    private Ellipse? _centerSwatch;

    public Color Color { get; private set; }

    public ColorPickerWindow(Color initial)
    {
        InitializeComponent();
        Color = initial;
        CreatePresetRing();

        RedSlider.ValueChanged += OnSliderChanged;
        GreenSlider.ValueChanged += OnSliderChanged;
        BlueSlider.ValueChanged += OnSliderChanged;
        ValueSlider.ValueChanged += (_, _) =>
        {
            if (_updating) return;
            Wheel.Value = ValueSlider.Value / 100.0;
            ApplyWheelColor();
        };
        Wheel.ColorChanged += (_, _) => { if (!_updating) ApplyWheelColor(); };
        Wheel.ValueChanged += (_, _) => { if (!_updating) ApplyWheelColor(); };
        HexBox.TextChanged += (_, _) =>
        {
            if (_updating) return;
            _hexValid = TryParse(HexBox.Text, out var parsed);
            if (!_hexValid) return; // 잘못된 입력은 이전 색상을 유지하고 확인에서 막는다.
            ApplyColor(parsed);
        };

        // 슬라이더·HEX·팔레트·미리보기를 한 경로로 맞춘다.
        ApplyColor(initial);
    }

    private void CreatePresetRing()
    {
        var presets = new[]
        {
            "#F44336", "#FF9800", "#FFEB3B", "#4CAF50",
            "#00BCD4", "#2196F3", "#9C27B0", "#E91E63"
        };
        for (var index = 0; index < presets.Length; index++)
        {
            var hex = presets[index];
            TryParse(hex, out var parsed);
            var button = new Button
            {
                Width = 22,
                Height = 22,
                Background = new SolidColorBrush(parsed),
                BorderBrush = Brushes.WhiteSmoke,
                BorderThickness = new Thickness(1),
                ToolTip = hex,
                Style = (Style)Resources["RoundSwatch"]
            };
            AutomationProperties.SetAutomationId(button, "Preset" + hex.TrimStart('#'));
            AutomationProperties.SetName(button, "빠른 색상 " + hex);
            var radians = index * 45 * System.Math.PI / 180;
            Canvas.SetLeft(button, 56 + 42 * System.Math.Cos(radians) - 11);
            Canvas.SetTop(button, 56 + 42 * System.Math.Sin(radians) - 11);
            button.Click += (_, _) => ApplyColor(parsed);
            PresetCanvas.Children.Add(button);
        }

        _centerSwatch = new Ellipse
        {
            Width = 26,
            Height = 26,
            Fill = new SolidColorBrush(Color),
            Stroke = Brushes.WhiteSmoke,
            StrokeThickness = 1.5,
            IsHitTestVisible = false
        };
        Canvas.SetLeft(_centerSwatch, 56 - 13);
        Canvas.SetTop(_centerSwatch, 56 - 13);
        PresetCanvas.Children.Add(_centerSwatch);
    }

    private void OnSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updating) return;
        // HEX로 지정한 알파를 유지한다. FromRgb는 A를 255로 고정해 값을 잃는다.
        ApplyColor(Color.FromArgb(Color.A, (byte)RedSlider.Value, (byte)GreenSlider.Value, (byte)BlueSlider.Value));
    }

    /// <summary>팔레트·명도 조작 결과를 RGB 슬라이더와 HEX에 반영한다.</summary>
    private void ApplyWheelColor()
    {
        _updating = true;
        Color = Wheel.CurrentColor;
        RedSlider.Value = Color.R;
        GreenSlider.Value = Color.G;
        BlueSlider.Value = Color.B;
        HexBox.Text = ToHex(Color);
        _hexValid = true;
        ValueSlider.Value = Wheel.Value * 100;
        RefreshPreview();
        _updating = false;
    }

    /// <summary>외부 색을 모든 컨트롤에 반영한다. 팔레트의 색조·채도·명도도 함께 옮긴다.</summary>
    private void ApplyColor(Color color)
    {
        _updating = true;
        Color = color;
        RedSlider.Value = color.R;
        GreenSlider.Value = color.G;
        BlueSlider.Value = color.B;
        HexBox.Text = ToHex(color);
        _hexValid = true;
        Wheel.SetColor(color);
        ValueSlider.Value = Wheel.Value * 100;
        RefreshPreview();
        _updating = false;
    }

    private void RefreshPreview()
    {
        Preview.Background = new SolidColorBrush(Color);
        if (_centerSwatch is not null) _centerSwatch.Fill = new SolidColorBrush(Color);
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (!_hexValid || !TryParse(HexBox.Text, out var parsed))
        {
            MessageBox.Show("색상 값은 #RRGGBB 또는 #AARRGGBB 형식으로 입력해 주세요.", "색상 선택",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            HexBox.Focus();
            return;
        }
        Color = parsed;
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    public static string ToHex(Color color) => $"#{color.A:X2}{color.R:X2}{color.G:X2}{color.B:X2}";

    public static bool TryParse(string text, out Color color)
    {
        color = Colors.Black;
        try
        {
            var value = text.Trim().TrimStart('#');
            if (value.Length == 6) value = "FF" + value;
            if (value.Length != 8) return false;
            color = Color.FromArgb(Convert.ToByte(value[..2], 16), Convert.ToByte(value.Substring(2, 2), 16),
                Convert.ToByte(value.Substring(4, 2), 16), Convert.ToByte(value.Substring(6, 2), 16));
            return true;
        }
        catch
        {
            return false;
        }
    }
}
