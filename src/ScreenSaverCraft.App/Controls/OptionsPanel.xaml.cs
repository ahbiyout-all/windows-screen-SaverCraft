using ScreenSaverCraft.App.Ai;
using ScreenSaverCraft.App.Options;
using ScreenSaverCraft.App.Resources;
using ScreenSaverCraft.App.Themes;
using ScreenSaverCraft.Core;
using Microsoft.Win32;
using SkiaSharp;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ScreenSaverCraft.App.Controls;

/// <summary>옵션 스키마로부터 편집 컨트롤을 생성하는 패널.</summary>
public partial class OptionsPanel : UserControl
{
    public event Action? OptionsChanged;

    /// <summary>미디어 목록이 바뀌면 프리뷰가 영상 소스를 다시 설정해야 한다.</summary>
    public event Action? MediaChanged;

    private SaverOptions _options = new();
    private bool _loading;
    private bool _randomized;
    private string _appliedPresetId = TemplatePresetCatalog.Base;
    private string _appliedTemplate = string.Empty;

    public OptionsPanel()
    {
        // XAML 이벤트 등록 시 콤보가 아직 비어 있으므로 초기화 중에는 프리셋 변경을 무시한다.
        _loading = true;
        InitializeComponent();
        foreach (ComboBoxItem item in AppThemeCombo.Items)
        {
            if (string.Equals(item.Tag as string, AppThemeCatalog.CurrentId, StringComparison.OrdinalIgnoreCase))
                AppThemeCombo.SelectedItem = item;
        }
        _loading = false;
    }

    /// <summary>
    /// 프로젝트를 패널에 바인딩한다. <paramref name="presetId"/>를 주면 AI가 고른 프리셋을 그대로 표시하고,
    /// 템플릿이 바뀌면 이전 템플릿의 선택값이 남지 않도록 현재 값에서 다시 찾는다.
    /// </summary>
    public void SetOptions(SaverOptions options, string? presetId = null)
    {
        // 슬라이더는 Step 단위만 표현할 수 있으므로 스냅된 값과 원본값이 어긋나지 않게 먼저 맞춘다.
        AiProjectValidator.NormalizeOptions(options, options.Template);
        _randomized = false;
        if (!string.IsNullOrEmpty(presetId))
        {
            _appliedPresetId = presetId;
        }
        else if (!string.Equals(_appliedTemplate, options.Template, StringComparison.Ordinal))
        {
            _appliedPresetId = TemplatePresetCatalog.MatchId(options, options.Template);
        }
        _appliedTemplate = options.Template;
        _options = options;
        Rebuild();
    }

    private void Rebuild()
    {
        _loading = true;
        var presets = TemplatePresetCatalog.For(_options.Template);
        PresetCombo.ItemsSource = presets;
        if (_randomized)
        {
            // 무작위 조합은 어느 프리셋에도 속하지 않는다. 아무거나 선택하면 그 프리셋으로 되돌릴 수 있게 비워 둔다.
            PresetCombo.SelectedIndex = -1;
            var excludedCount = OptionRandomizer.RandomizableFields(_options.Template)
                .Count(field => OptionRandomizer.ParseExcludedKeys(_options.RandomExcludedKeys).Contains(field.Key));
            PresetHint.Text = excludedCount > 0
                ? $"🎲 주사위로 만든 무작위 조합입니다. 제외한 옵션 {excludedCount}개는 유지했습니다. 다시 굴리거나 프리셋을 선택하세요."
                : "🎲 주사위로 만든 무작위 조합입니다. 다시 굴리거나 프리셋을 선택하세요.";
        }
        else
        {
            var applied = presets.FirstOrDefault(p => p.Id == _appliedPresetId)
                ?? TemplatePresetCatalog.Default(_options.Template);
            PresetCombo.SelectedItem = applied;
            PresetHint.Text = applied.Hint;
        }
        RefreshColorThemeCombo();
        BuildRandomExcludePanel();
        FieldsPanel.Children.Clear();

        foreach (var field in OptionSchema.For(_options.Template))
        {
            FieldsPanel.Children.Add(CreateLabel(field));
            switch (field.Type)
            {
                case FieldType.Integer:
                case FieldType.Number:
                    FieldsPanel.Children.Add(CreateSlider(field));
                    break;
                case FieldType.Color:
                    FieldsPanel.Children.Add(CreateColorField(field));
                    break;
                case FieldType.Text:
                    FieldsPanel.Children.Add(CreateTextBox(field));
                    break;
                case FieldType.Font:
                    FieldsPanel.Children.Add(CreateFontField(field));
                    break;
                case FieldType.Boolean:
                    FieldsPanel.Children.Add(CreateCheckBox(field));
                    break;
                case FieldType.Select:
                    FieldsPanel.Children.Add(CreateComboBox(field));
                    break;
                case FieldType.ImageAsset:
                    FieldsPanel.Children.Add(CreateImageAssetField(field));
                    break;
                case FieldType.AudioAsset:
                    FieldsPanel.Children.Add(CreateAudioAssetField(field));
                    break;
                case FieldType.MediaList:
                    FieldsPanel.Children.Add(CreateMediaList(field));
                    break;
            }
        }
        _loading = false;
    }

    private void Preset_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || PresetCombo.SelectedItem is not TemplatePreset preset) return;
        _appliedPresetId = preset.Id;
        _randomized = false;
        // 미디어 목록·잠금 설정·문구는 프리셋이 바꾸지 않는다.
        TemplatePresetCatalog.Apply(_options, preset, _options.Template);
        Rebuild();
        Notify();
    }

    private void AppTheme_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || AppThemeCombo.SelectedItem is not ComboBoxItem { Tag: string id }) return;
        var theme = AppThemeCatalog.Find(id);
        AppThemeCatalog.Apply(theme.Id);
        AppThemeStore.SaveId(theme.Id);
        // 코드로 만든 컨트롤은 다시 그려야 새 테마 브러시를 받는다.
        Rebuild();
    }

    /// <summary>현재 템플릿의 시각 옵션을 무작위로 바꾼다. 문구·미디어·잠금·성능 설정과 제외한 옵션은 유지한다.</summary>
    public int RandomizeOptions()
    {
        var changed = OptionRandomizer.Randomize(_options);
        _randomized = changed > 0;
        Rebuild();
        Notify();
        return changed;
    }

    /// <summary>현재 템플릿의 시각 옵션을 기본값으로 되돌린다. 문구·글꼴·미디어·잠금·최대 FPS는 유지한다.</summary>
    public int ResetDefaultOptions()
    {
        var changed = OptionRandomizer.ResetToDefaults(_options);
        _randomized = false;
        _appliedPresetId = TemplatePresetCatalog.MatchId(_options, _options.Template);
        Rebuild();
        Notify();
        return changed;
    }

    /// <summary>현재 템플릿에서 랜덤으로 바뀔 수 있는 옵션마다 제외 체크박스를 만든다.</summary>
    private void BuildRandomExcludePanel()
    {
        RandomExcludePanel.Children.Clear();
        var excluded = OptionRandomizer.ParseExcludedKeys(_options.RandomExcludedKeys);
        foreach (var field in OptionRandomizer.RandomizableFields(_options.Template))
        {
            var check = new CheckBox
            {
                Content = field.Label,
                IsChecked = excluded.Contains(field.Key),
                Margin = new Thickness(0, 4, 0, 0),
                Tag = field.Key
            };
            check.SetResourceReference(Control.ForegroundProperty, "TextBrush");
            AutomationProperties.SetAutomationId(check, "RandomExclude" + field.Key);
            AutomationProperties.SetName(check, field.Label + " 랜덤 제외");
            check.Checked += RandomExclude_Toggled;
            check.Unchecked += RandomExclude_Toggled;
            RandomExcludePanel.Children.Add(check);
        }
    }

    private void RandomExclude_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading || sender is not CheckBox check || check.Tag is not string key) return;
        var excluded = OptionRandomizer.ParseExcludedKeys(_options.RandomExcludedKeys);
        if (check.IsChecked == true) excluded.Add(key);
        else excluded.Remove(key);
        _options.RandomExcludedKeys =
            OptionRandomizer.FormatExcludedKeys(_options.Template, excluded);
        Notify();
    }

    /// <summary>풀다운에서 고른 색상 테마를 현재 템플릿에서 쓰는 색상 옵션에 적용한다.</summary>
    internal int ApplyColorTheme(ColorTheme theme)
    {
        var changed = ColorThemeCatalog.Apply(_options, theme);
        _randomized = false;
        _appliedPresetId = TemplatePresetCatalog.MatchId(_options, _options.Template);
        Rebuild();
        Notify();
        return changed;
    }

    private void ColorTheme_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (ColorThemeCombo.SelectedItem is ColorThemeItem item) ApplyColorTheme(item.Theme);
    }

    private void RefreshColorThemeCombo()
    {
        ColorThemeCombo.ItemTemplate ??= CreateColorThemeTemplate();
        var items = ColorThemeCatalog.All.Select(theme => new ColorThemeItem(theme)).ToArray();
        ColorThemeCombo.ItemsSource = items;
        var active = ColorThemeCatalog.All.FirstOrDefault(theme => ColorThemeCatalog.IsActive(_options, theme));
        ColorThemeCombo.SelectedItem = active is null
            ? null
            : items.First(item => item.Theme == active);
    }

    private static DataTemplate CreateColorThemeTemplate()
    {
        var stack = new FrameworkElementFactory(typeof(StackPanel));
        stack.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
        foreach (var property in new[]
        {
            nameof(ColorThemeItem.BackgroundBrush), nameof(ColorThemeItem.PrimaryBrush),
            nameof(ColorThemeItem.SecondaryBrush), nameof(ColorThemeItem.AccentBrush)
        })
        {
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetBinding(Border.BackgroundProperty, new Binding(property));
            border.SetValue(Border.WidthProperty, 14.0);
            border.SetValue(Border.HeightProperty, 14.0);
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(3));
            border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
            border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            border.SetValue(Border.MarginProperty, new Thickness(0, 0, 3, 0));
            border.SetValue(Border.VerticalAlignmentProperty, VerticalAlignment.Center);
            stack.AppendChild(border);
        }

        var text = new FrameworkElementFactory(typeof(TextBlock));
        text.SetBinding(TextBlock.TextProperty, new Binding(nameof(ColorThemeItem.Name)));
        // 글자색은 콤보 항목(ComboBoxItem)에서 상속한다. 여기서 테마 글자색을 직접
        // 고정하면 강조(선택) 배경 위에서 글자가 묻힌다.
        text.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center);
        text.SetValue(TextBlock.MarginProperty, new Thickness(2, 0, 0, 0));
        stack.AppendChild(text);
        return new DataTemplate { VisualTree = stack };
    }

    private sealed class ColorThemeItem(ColorTheme theme)
    {
        public ColorTheme Theme { get; } = theme;
        public string Name => Theme.Name;
        public Brush BackgroundBrush => TryParseBrush(Theme.Background);
        public Brush PrimaryBrush => TryParseBrush(Theme.Primary);
        public Brush SecondaryBrush => TryParseBrush(Theme.Secondary);
        public Brush AccentBrush => TryParseBrush(Theme.Accent);
        public override string ToString() => Name;
    }

    private TextBlock CreateLabel(OptionField field)
    {
        var label = new TextBlock
        {
            Text = field.Label,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 10, 0, 4)
        };
        label.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        return label;
    }

    private UIElement CreateSlider(OptionField field)
    {
        var raw = Convert.ToDouble(Get(field.Key) ?? Default(field.Key) ?? field.Min);
        var value = AiProjectValidator.ClampAndSnap(raw, field);
        var slider = new Slider
        {
            Minimum = field.Min,
            Maximum = field.Max,
            TickFrequency = field.Step,
            IsSnapToTickEnabled = true,
            Value = value
        };
        AutomationProperties.SetAutomationId(slider, "Option" + field.Key);
        AutomationProperties.SetName(slider, field.Label);
        var label = new TextBlock
        {
            Text = Format(value, field),
            Width = 46,
            TextAlignment = TextAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        label.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
        slider.ValueChanged += (_, e) =>
        {
            if (_loading) return;
            label.Text = Format(e.NewValue, field);
            Set(field.Key, e.NewValue);
        };
        return new DockPanel { LastChildFill = true, Children = { label, slider } };
    }

    private static string Format(double value, OptionField field) =>
        field.Type == FieldType.Integer
            ? Math.Round(value).ToString("0", System.Globalization.CultureInfo.InvariantCulture)
            : value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

    private UIElement CreateColorField(OptionField field)
    {
        var text = new TextBox { Text = (Get(field.Key) ?? Default(field.Key))?.ToString() ?? string.Empty };
        AutomationProperties.SetAutomationId(text, "Option" + field.Key);
        AutomationProperties.SetName(text, field.Label);
        var swatch = new Border
        {
            Width = 22, Height = 22, BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1),
            Background = TryParseBrush(text.Text)
        };
        var button = new Button { Content = "선택", Width = 50, Margin = new Thickness(4, 0, 0, 0) };
        AutomationProperties.SetAutomationId(button, "Option" + field.Key + "Button");
        AutomationProperties.SetName(button, field.Label + " 선택");

        text.TextChanged += (_, _) =>
        {
            if (_loading) return;
            swatch.Background = TryParseBrush(text.Text);
            Set(field.Key, text.Text);
        };
        button.Click += (_, _) =>
        {
            var current = TryParseColor(text.Text);
            var dialog = new Windows.ColorPickerWindow(
                Color.FromArgb(current.A, current.R, current.G, current.B))
            {
                Owner = Window.GetWindow(this)
            };
            if (dialog.ShowDialog() == true) text.Text = Windows.ColorPickerWindow.ToHex(dialog.Color);
        };

        var panel = new DockPanel();
        panel.Children.Add(button);
        DockPanel.SetDock(button, Dock.Right);
        panel.Children.Add(swatch);
        DockPanel.SetDock(swatch, Dock.Right);
        panel.Children.Add(text);
        return panel;
    }

    private UIElement CreateTextBox(OptionField field)
    {
        var text = new TextBox { Text = (Get(field.Key) ?? Default(field.Key))?.ToString() ?? string.Empty, AcceptsReturn = false };
        AutomationProperties.SetAutomationId(text, "Option" + field.Key);
        AutomationProperties.SetName(text, field.Label);
        text.TextChanged += (_, _) => { if (!_loading) Set(field.Key, text.Text); };
        return text;
    }

    private sealed record FontItem(string Name, string Display);

    private static readonly FontItem[] SystemFonts = LoadSystemFonts();

    private static FontItem[] LoadSystemFonts()
    {
        try
        {
            return SKFontManager.Default.GetFontFamilies()
                .Where(f => !string.IsNullOrWhiteSpace(f))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                // 값은 Skia가 보고한 패밀리 이름 그대로 둔다. 현지화 이름으로 바꾸면 저장값과 콤보 선택이 어긋난다.
                .Select(f => new FontItem(f, f))
                .OrderBy(f => f.Display, StringComparer.CurrentCultureIgnoreCase)
                .ToArray();
        }
        catch
        {
            return [new FontItem("Malgun Gothic", "Malgun Gothic")];
        }
    }

    private static string CanonicalFontName(string name)
    {
        try
        {
            return SKFontManager.Default.MatchFamily(name)?.FamilyName ?? name;
        }
        catch
        {
            return name;
        }
    }

    private UIElement CreateFontField(OptionField field)
    {
        var current = Get(field.Key)?.ToString() ?? string.Empty;
        var hasCurrent = SystemFonts.Any(f =>
            string.Equals(f.Name, current, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(CanonicalFontName(f.Name), current, StringComparison.OrdinalIgnoreCase));
        var items = hasCurrent || current.Length == 0
            ? SystemFonts
            : [new FontItem(current, current), .. SystemFonts];
        var combo = new ComboBox
        {
            IsEditable = true,
            ItemsSource = items,
            DisplayMemberPath = nameof(FontItem.Display),
            SelectedValuePath = nameof(FontItem.Name),
            SelectedValue = current,
            ToolTip = field.Hint
        };
        AutomationProperties.SetAutomationId(combo, "Option" + field.Key);
        AutomationProperties.SetName(combo, field.Label);
        combo.SelectionChanged += (_, _) =>
        {
            if (!_loading && combo.SelectedValue is string family) Set(field.Key, family);
        };
        // 사용자가 직접 입력한 이름도 그대로 보존한다. 콤보 텍스트를 다시 정규화하면 값이 계속 바뀐다.
        combo.LostKeyboardFocus += (_, _) =>
        {
            if (!_loading) Set(field.Key, combo.SelectedValue as string ?? combo.Text);
        };
        combo.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) Set(field.Key, combo.SelectedValue as string ?? combo.Text);
        };
        return combo;
    }

    private UIElement CreateCheckBox(OptionField field)
    {
        var check = new CheckBox
        {
            Content = field.Label,
            IsChecked = Get(field.Key) is bool b && b,
            Margin = new Thickness(0, 10, 0, 0)
        };
        check.SetResourceReference(Control.ForegroundProperty, "TextBrush");
        AutomationProperties.SetAutomationId(check, "Option" + field.Key);
        AutomationProperties.SetName(check, field.Label);
        check.Checked += (_, _) => { if (!_loading) Set(field.Key, true); };
        check.Unchecked += (_, _) => { if (!_loading) Set(field.Key, false); };
        return check;
    }

    private UIElement CreateComboBox(OptionField field)
    {
        var combo = new ComboBox
        {
            ItemsSource = field.Items ?? [],
            DisplayMemberPath = nameof(SelectItem.Label),
            SelectedValuePath = nameof(SelectItem.Value),
            SelectedValue = (Get(field.Key) ?? Default(field.Key))?.ToString() ?? field.Items?.FirstOrDefault()?.Value
        };
        AutomationProperties.SetAutomationId(combo, "Option" + field.Key);
        AutomationProperties.SetName(combo, field.Label);
        combo.SelectionChanged += (_, _) =>
        {
            if (!_loading && combo.SelectedValue is not null) Set(field.Key, combo.SelectedValue.ToString()!);
        };
        return combo;
    }

    private UIElement CreateImageAssetField(OptionField field)
    {
        var text = new TextBox
        {
            Text = (Get(field.Key) ?? Default(field.Key))?.ToString() ?? string.Empty,
            IsReadOnly = true,
            ToolTip = field.Hint
        };
        AutomationProperties.SetAutomationId(text, "Option" + field.Key);
        AutomationProperties.SetName(text, field.Label);

        var preview = new Image
        {
            Width = 54,
            Height = 36,
            Stretch = Stretch.Uniform,
            Margin = new Thickness(4, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed
        };

        void RefreshPreview()
        {
            preview.Source = null;
            preview.Visibility = Visibility.Collapsed;
            var path = ProjectStore.ResolveMedia(text.Text);
            if (path is null || !File.Exists(path)) return;
            try
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.UriSource = new Uri(path, UriKind.Absolute);
                image.EndInit();
                image.Freeze();
                preview.Source = image;
                preview.Visibility = Visibility.Visible;
            }
            catch
            {
                preview.Source = null;
                preview.Visibility = Visibility.Collapsed;
            }
        }

        var selectButton = new Button { Content = "선택", Width = 50, Margin = new Thickness(4, 0, 0, 0) };
        AutomationProperties.SetAutomationId(selectButton, "Option" + field.Key + "Button");
        AutomationProperties.SetName(selectButton, field.Label + " 선택");
        var removeButton = new Button { Content = "제거", Width = 50, Margin = new Thickness(4, 0, 0, 0) };
        AutomationProperties.SetAutomationId(removeButton, "Option" + field.Key + "RemoveButton");
        AutomationProperties.SetName(removeButton, field.Label + " 제거");

        text.TextChanged += (_, _) => RefreshPreview();
        selectButton.Click += (_, _) =>
        {
            var dialog = new OpenFileDialog
            {
                Filter = "이미지 파일|*.png;*.jpg;*.jpeg;*.bmp;*.webp;*.gif"
            };
            if (dialog.ShowDialog() != true) return;
            try
            {
                var asset = ProjectStore.ImportMedia(dialog.FileName);
                text.Text = asset;
                Set(field.Key, asset);
                RefreshPreview();
                MediaChanged?.Invoke();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"이미지를 추가할 수 없습니다: {ex.Message}",
                    "AhBiYout Screen SaverCraft", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        };
        removeButton.Click += (_, _) =>
        {
            text.Text = string.Empty;
            Set(field.Key, string.Empty);
            RefreshPreview();
            MediaChanged?.Invoke();
        };

        RefreshPreview();
        var panel = new DockPanel();
        panel.Children.Add(selectButton);
        DockPanel.SetDock(selectButton, Dock.Right);
        panel.Children.Add(removeButton);
        DockPanel.SetDock(removeButton, Dock.Right);
        panel.Children.Add(preview);
        DockPanel.SetDock(preview, Dock.Right);
        panel.Children.Add(text);
        return panel;
    }

    private UIElement CreateAudioAssetField(OptionField field)
    {
        var text = new TextBox
        {
            Text = (Get(field.Key) ?? Default(field.Key))?.ToString() ?? string.Empty,
            IsReadOnly = true,
            ToolTip = field.Hint
        };
        AutomationProperties.SetAutomationId(text, "Option" + field.Key);
        AutomationProperties.SetName(text, field.Label);

        var selectButton = new Button { Content = LocalizationManager.GetString("Common.Pick"), Width = 50, Margin = new Thickness(4, 0, 0, 0) };
        AutomationProperties.SetAutomationId(selectButton, "Option" + field.Key + "Button");
        AutomationProperties.SetName(selectButton, string.Format(LocalizationManager.GetString("Options.SelectTip"), field.Label));
        var removeButton = new Button { Content = LocalizationManager.GetString("Common.Remove"), Width = 50, Margin = new Thickness(4, 0, 0, 0) };
        AutomationProperties.SetAutomationId(removeButton, "Option" + field.Key + "RemoveButton");
        AutomationProperties.SetName(removeButton, string.Format(LocalizationManager.GetString("Options.RemoveTip"), field.Label));

        selectButton.Click += (_, _) =>
        {
            var dialog = new OpenFileDialog
            {
                Filter = LocalizationManager.GetString("Options.AudioFilter")
            };
            if (dialog.ShowDialog() != true) return;
            try
            {
                var asset = ProjectStore.ImportMedia(dialog.FileName);
                text.Text = asset;
                Set(field.Key, asset);
                MediaChanged?.Invoke();
            }
            catch (Exception ex)
            {
                MessageBox.Show(string.Format(LocalizationManager.GetString("Options.AudioAddFailed"), ex.Message),
                    "AhBiYout Screen SaverCraft", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        };
        removeButton.Click += (_, _) =>
        {
            text.Text = string.Empty;
            Set(field.Key, string.Empty);
            MediaChanged?.Invoke();
        };

        var panel = new DockPanel();
        panel.Children.Add(selectButton);
        DockPanel.SetDock(selectButton, Dock.Right);
        panel.Children.Add(removeButton);
        DockPanel.SetDock(removeButton, Dock.Right);
        panel.Children.Add(text);
        return panel;
    }

    private UIElement CreateMediaList(OptionField field)
    {
        var list = new ListBox { Height = 105 };
        list.SetResourceReference(ListBox.BackgroundProperty, "SurfaceBrush");
        list.SetResourceReference(Control.ForegroundProperty, "TextBrush");
        foreach (var file in _options.MediaFiles) list.Items.Add(file);

        var addButton = new Button { Content = "추가", Width = 58, Margin = new Thickness(0, 4, 4, 0) };
        var removeButton = new Button { Content = "제거", Width = 58, Margin = new Thickness(0, 4, 0, 0) };
        var upButton = new Button { Content = "▲", Width = 30, Margin = new Thickness(4, 4, 0, 0) };
        var downButton = new Button { Content = "▼", Width = 30, Margin = new Thickness(0, 4, 0, 0) };

        addButton.Click += (_, _) =>
        {
            var filter = _options.Template == Templates.Slideshow
                ? "이미지 파일|*.png;*.jpg;*.jpeg;*.bmp;*.webp"
                : "영상 / GIF|*.mp4;*.wmv;*.avi;*.mkv;*.webm;*.gif";
            var dialog = new OpenFileDialog { Multiselect = true, Filter = filter };
            if (dialog.ShowDialog() != true) return;
            foreach (var path in dialog.FileNames)
            {
                try
                {
                    var asset = ProjectStore.ImportMedia(path);
                    _options.MediaFiles.Add(asset);
                    list.Items.Add(asset);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"파일을 추가할 수 없습니다: {ex.Message}", "AhBiYout Screen SaverCraft", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            Notify();
            MediaChanged?.Invoke();
        };

        removeButton.Click += (_, _) =>
        {
            if (list.SelectedIndex < 0) return;
            var index = list.SelectedIndex;
            _options.MediaFiles.RemoveAt(index);
            list.Items.RemoveAt(index);
            Notify();
            MediaChanged?.Invoke();
        };

        upButton.Click += (_, _) => Move(list, -1);
        downButton.Click += (_, _) => Move(list, 1);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(addButton);
        buttons.Children.Add(removeButton);
        buttons.Children.Add(upButton);
        buttons.Children.Add(downButton);

        return new StackPanel { Children = { list, buttons } };
    }

    private void Move(ListBox list, int delta)
    {
        var index = list.SelectedIndex;
        var next = index + delta;
        if (index < 0 || next < 0 || next >= _options.MediaFiles.Count) return;
        (_options.MediaFiles[index], _options.MediaFiles[next]) = (_options.MediaFiles[next], _options.MediaFiles[index]);
        list.Items.Clear();
        foreach (var file in _options.MediaFiles) list.Items.Add(file);
        list.SelectedIndex = next;
        Notify();
        MediaChanged?.Invoke();
    }

    private object? Get(string key) => typeof(SaverOptions).GetProperty(key)?.GetValue(_options);

    // 값이 없을 때 스키마 하한이나 임의 색상을 보여주지 않고 실제 기본 프로젝트 값을 사용한다.
    private object? Default(string key) => typeof(SaverOptions).GetProperty(key)?.GetValue(
        ScreenSaverProject.CreateDefault(_options.Template).Options);

    private void Set(string key, object value)
    {
        var property = typeof(SaverOptions).GetProperty(key);
        if (property is null || !property.CanWrite) return;
        try
        {
            var target = property.PropertyType;
            object converted;
            if (target == typeof(int)) converted = Convert.ToInt32(value);
            else if (target == typeof(double)) converted = Convert.ToDouble(value);
            else if (target == typeof(bool)) converted = Convert.ToBoolean(value);
            else converted = value;
            property.SetValue(_options, converted);
            Notify();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"옵션 설정 실패({key}): {ex.Message}");
        }
    }

    private void Notify() => OptionsChanged?.Invoke();

    private static SolidColorBrush TryParseBrush(string hex)
    {
        var color = TryParseColor(hex);
        return new SolidColorBrush(Color.FromArgb(color.A, color.R, color.G, color.B));
    }

    private static (byte A, byte R, byte G, byte B) TryParseColor(string hex)
    {
        try
        {
            var value = hex.Trim().TrimStart('#');
            if (value.Length == 6) value = "FF" + value;
            if (value.Length != 8) return (255, 0, 0, 0);
            return (Convert.ToByte(value[..2], 16), Convert.ToByte(value.Substring(2, 2), 16),
                Convert.ToByte(value.Substring(4, 2), 16), Convert.ToByte(value.Substring(6, 2), 16));
        }
        catch
        {
            return (255, 0, 0, 0);
        }
    }
}
