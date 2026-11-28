using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using FluentAvalonia.UI.Controls;
using PortedSplashScreen.Models;
using PortedSplashScreen.Services;

namespace PortedSplashScreen.Views.Editors;

/// <summary>
/// 独立的自定义启动画面设计器窗口：左侧添加控件与属性，中间画布可拖拽摆放。
/// </summary>
public partial class CustomStyleEditorWindow : Window
{
    private readonly CustomSplashStyle _style;
    private string _fileName;
    private readonly Dictionary<string, Bitmap?> _images = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<CustomSplashElement, Border> _wrappers = new();
    private CustomSplashElement? _selected;
    private NumberBox? _xBox;
    private NumberBox? _yBox;
    private NumberBox? _widthBox;
    private NumberBox? _heightBox;
    private bool _syncing;
    private bool _dragging;
    private Point _dragOrigin;
    private double _dragStartX;
    private double _dragStartY;
    private CustomSplashElement? _dragElement;
    private bool _suppressNextClick;

    public CustomStyleEditorWindow(CustomSplashStyle style, string fileName)
    {
        _style = style;
        _fileName = fileName;

        InitializeComponent();

        StylePathText.Text = fileName;
        _syncing = true;
        StyleNameBox.Text = style.Name;
        CanvasWidthBox.Value = style.Width;
        CanvasHeightBox.Value = style.Height;
        CanvasColorPicker.Color = ParseColor(style.BackgroundColor, Colors.Black);
        EditorColorPicker.Color = Plugin.Instance?.Settings.CustomStyleEditorBackgroundColor
                                  ?? Color.Parse("#FF2B2B2B");
        _syncing = false;

        CanvasColorPicker.PropertyChanged += (_, e) =>
        {
            if (!_syncing && e.Property == ColorPicker.ColorProperty)
            {
                _style.BackgroundColor = ToHex(CanvasColorPicker.Color);
                DesignCanvas.Background = new SolidColorBrush(CanvasColorPicker.Color);
            }
        };
        EditorColorPicker.PropertyChanged += (_, e) =>
        {
            if (!_syncing && e.Property == ColorPicker.ColorProperty &&
                Plugin.Instance?.Settings is { } settings)
            {
                settings.CustomStyleEditorBackgroundColor = EditorColorPicker.Color;
                EditorBackground.Background = new SolidColorBrush(EditorColorPicker.Color);
            }
        };

        CanvasWidthBox.ValueChanged += OnCanvasSizeChanged;
        CanvasHeightBox.ValueChanged += OnCanvasSizeChanged;
        DesignCanvas.PointerMoved += OnCanvasPointerMoved;
        DesignCanvas.PointerReleased += OnCanvasPointerReleased;
        KeyDown += OnWindowKeyDown;
        Opened += async (_, _) =>
        {
            await LoadImagesAsync();
            BuildCanvas();
        };
    }

    private CustomSplashRenderContext CreateContext() => new()
    {
        Progress = 0.6,
        ShowImagePlaceholders = true,
        ImageResolver = key => string.IsNullOrWhiteSpace(key) || !_images.TryGetValue(key, out var image)
            ? null
            : image,
        Placeholders = new Dictionary<string, string?>
        {
            ["SplashStatus"] = "正在启动…",
            ["Progress"] = "60",
            ["Version"] = "1.1.0.1",
            ["CodeName"] = "ClassIsland"
        }
    };

    private async Task LoadImagesAsync()
    {
        var keys = new List<string>();
        if (!string.IsNullOrWhiteSpace(_style.BackgroundImage))
        {
            keys.Add(_style.BackgroundImage);
        }

        keys.AddRange(_style.Images);
        keys.AddRange(_style.Elements
            .Where(e => e.Kind == CustomSplashElement.KindImage && !string.IsNullOrWhiteSpace(e.ImageKey))
            .Select(e => e.ImageKey));

        foreach (var key in keys.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!_images.ContainsKey(key))
            {
                _images[key] = await StyleImageLoader.LoadAsync(key);
            }
        }
    }

    private void BuildCanvas()
    {
        DesignCanvas.Width = Math.Max(1, _style.Width);
        DesignCanvas.Height = Math.Max(1, _style.Height);
        DesignCanvas.Background = new SolidColorBrush(ParseColor(_style.BackgroundColor, Colors.Black));
        EditorBackground.Background = new SolidColorBrush(EditorColorPicker.Color);
        DesignCanvas.Children.Clear();
        _wrappers.Clear();

        foreach (var element in _style.Elements.OrderBy(e => e.Layer))
        {
            DesignCanvas.Children.Add(CreateWrapper(element));
        }

        UpdateSelectionVisuals();
        BuildElementSettings();
    }

    private Border CreateWrapper(CustomSplashElement element)
    {
        var wrapper = new Border
        {
            Width = Math.Max(1, element.Width),
            Height = Math.Max(1, element.Height),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(1),
            BorderBrush = Brushes.Transparent,
            Child = CustomSplashStyleRenderer.RenderElement(element, CreateContext()),
            Tag = element,
            Cursor = new Cursor(StandardCursorType.SizeAll)
        };
        wrapper.PointerPressed += OnElementPointerPressed;
        Canvas.SetLeft(wrapper, element.X);
        Canvas.SetTop(wrapper, element.Y);
        wrapper.ZIndex = element.Layer;
        _wrappers[element] = wrapper;
        return wrapper;
    }

    private void UpdateSelectionVisuals()
    {
        foreach (var (element, wrapper) in _wrappers)
        {
            wrapper.BorderBrush = ReferenceEquals(element, _selected)
                ? new SolidColorBrush(Color.Parse("#FF4CC2FF"))
                : Brushes.Transparent;
        }
    }

    private void OnElementPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Border wrapper || wrapper.Tag is not CustomSplashElement element)
        {
            return;
        }

        SelectElement(element);
        _dragging = true;
        _dragElement = element;
        _dragOrigin = e.GetPosition(DesignCanvas);
        _dragStartX = element.X;
        _dragStartY = element.Y;
        e.Pointer.Capture(wrapper);
        e.Handled = true;
    }

    private void OnCanvasPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_dragging || _dragElement is not { } element || !_wrappers.TryGetValue(element, out var wrapper))
        {
            return;
        }

        var position = e.GetPosition(DesignCanvas);
        element.X = Math.Round(Math.Clamp(_dragStartX + position.X - _dragOrigin.X, -element.Width,
            _style.Width - 4));
        element.Y = Math.Round(Math.Clamp(_dragStartY + position.Y - _dragOrigin.Y, -element.Height,
            _style.Height - 4));
        Canvas.SetLeft(wrapper, element.X);
        Canvas.SetTop(wrapper, element.Y);
        if (_xBox != null) _xBox.Value = element.X;
        if (_yBox != null) _yBox.Value = element.Y;
    }

    private void OnCanvasPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _dragging = false;
        _dragElement = null;
    }

    private void SelectElement(CustomSplashElement element)
    {
        _selected = element;
        UpdateSelectionVisuals();
        BuildElementSettings();
    }

    private async void OnPalettePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Button button || button.Tag is not string kind)
        {
            return;
        }

        var data = new DataObject();
        data.Set("ported-splash-element", kind);
        var result = await DragDrop.DoDragDrop(e, data, DragDropEffects.Copy);
        if (result != DragDropEffects.None)
        {
            // 拖拽成功后系统仍可能补发一次 Click，避免重复添加
            _suppressNextClick = true;
            e.Handled = true;
        }
    }

    private void OnCanvasDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = e.Data.Contains("ported-splash-element")
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnCanvasDrop(object? sender, DragEventArgs e)
    {
        if (e.Data.Get("ported-splash-element") is not string kind)
        {
            return;
        }

        var position = e.GetPosition(DesignCanvas);
        AddElement(kind, position.X, position.Y);
        e.Handled = true;
    }

    private void OnAddElementClick(object? sender, RoutedEventArgs e)
    {
        if (_suppressNextClick || sender is not Button { Tag: string kind })
        {
            return;
        }

        AddElement(kind, _style.Width / 2 - 120, _style.Height / 2 - 20);
    }

    private void AddElement(string kind, double x, double y)
    {
        var element = new CustomSplashElement
        {
            Kind = kind,
            X = Math.Max(0, Math.Round(x)),
            Y = Math.Max(0, Math.Round(y)),
            Layer = _style.Elements.Count == 0 ? 0 : _style.Elements.Max(e => e.Layer) + 1
        };

        switch (kind)
        {
            case CustomSplashElement.KindImage:
                element.Width = 240;
                element.Height = 160;
                element.ImageKey = _style.Images.FirstOrDefault() ?? "";
                break;
            case CustomSplashElement.KindShape:
                element.Width = 160;
                element.Height = 120;
                element.Shape = "Rect";
                element.Foreground = "#FF4CC2FF";
                break;
            case CustomSplashElement.KindProgress:
                element.Width = 320;
                element.Height = 10;
                element.CornerRadius = 5;
                element.Foreground = "#FF4CC2FF";
                element.TrackColor = "#33FFFFFF";
                break;
            default:
                element.Width = 240;
                element.Height = 44;
                element.Text = "新文字";
                element.FontSize = 24;
                element.Foreground = "#FFFFFFFF";
                break;
        }

        _style.Elements.Add(element);
        BuildCanvas();
        SelectElement(element);
        StatusText.Text = $"已添加{KindName(kind)}，可直接在画布上拖动。";
    }

    private static string KindName(string kind) => kind switch
    {
        CustomSplashElement.KindImage => "图片",
        CustomSplashElement.KindShape => "图形",
        CustomSplashElement.KindProgress => "进度条",
        _ => "文字"
    };

    private void BuildElementSettings()
    {
        ElementSettingsHost.Children.Clear();
        _xBox = _yBox = _widthBox = _heightBox = null;

        if (_selected is not { } element)
        {
            ElementSettingsHost.Children.Add(new TextBlock
            {
                Text = "点击画布中的元素进行编辑，或从左侧添加控件。",
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.Parse("#777777")),
                TextWrapping = TextWrapping.Wrap
            });
            return;
        }

        ElementSettingsHost.Children.Add(new TextBlock
        {
            Text = KindName(element.Kind),
            FontWeight = FontWeight.SemiBold
        });

        AddNumberRow("X", element.X,
            value => { if (_selected is { } el) el.X = Math.Round(value); RefreshSelectedGeometry(); },
            box => _xBox = box);
        AddNumberRow("Y", element.Y,
            value => { if (_selected is { } el) el.Y = Math.Round(value); RefreshSelectedGeometry(); },
            box => _yBox = box);
        AddNumberRow("宽", element.Width,
            value => { if (_selected is { } el) el.Width = Math.Max(1, Math.Round(value)); RefreshSelectedGeometry(); },
            box => _widthBox = box);
        AddNumberRow("高", element.Height,
            value => { if (_selected is { } el) el.Height = Math.Max(1, Math.Round(value)); RefreshSelectedGeometry(); },
            box => _heightBox = box);
        AddNumberRow("旋转", element.Rotation,
            value => { if (_selected is { } el) el.Rotation = value; RefreshSelectedContent(); });
        AddNumberRow("不透明度", element.Opacity,
            value => { if (_selected is { } el) el.Opacity = Math.Clamp(value, 0, 1); RefreshSelectedContent(); });
        AddNumberRow("层级", element.Layer,
            value => { if (_selected is { } el) el.Layer = (int)value; RefreshSelectedContent(); });

        switch (element.Kind)
        {
            case CustomSplashElement.KindText:
                AddTextRow("文字", element.Text, value =>
                {
                    element.Text = value;
                    RefreshSelectedContent();
                });
                AddNumberRow("字号", element.FontSize, value =>
                {
                    element.FontSize = Math.Max(1, value);
                    RefreshSelectedContent();
                });
                AddWeightRow(element);
                AddSwitchRow("斜体", element.Italic, value =>
                {
                    element.Italic = value;
                    RefreshSelectedContent();
                });
                AddColorRow("颜色", element.Foreground, value =>
                {
                    element.Foreground = value;
                    RefreshSelectedContent();
                });
                break;

            case CustomSplashElement.KindImage:
                AddImageKeyRow(element);
                AddStretchRow(element);
                break;

            case CustomSplashElement.KindShape:
                AddShapeRow(element);
                AddColorRow("颜色", element.Foreground, value =>
                {
                    element.Foreground = value;
                    RefreshSelectedContent();
                });
                AddNumberRow("圆角", element.CornerRadius, value =>
                {
                    element.CornerRadius = Math.Max(0, value);
                    RefreshSelectedContent();
                });
                break;

            case CustomSplashElement.KindProgress:
                AddColorRow("进度色", element.Foreground, value =>
                {
                    element.Foreground = value;
                    RefreshSelectedContent();
                });
                AddColorRow("轨道色", element.TrackColor, value =>
                {
                    element.TrackColor = value;
                    RefreshSelectedContent();
                });
                AddNumberRow("圆角", element.CornerRadius, value =>
                {
                    element.CornerRadius = Math.Max(0, value);
                    RefreshSelectedContent();
                });
                break;
        }

        var deleteButton = new Button
        {
            Content = "删除此元素",
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 8, 0, 0)
        };
        deleteButton.Click += (_, _) =>
        {
            _style.Elements.Remove(element);
            _selected = null;
            BuildCanvas();
            StatusText.Text = "已删除元素。";
        };
        ElementSettingsHost.Children.Add(deleteButton);
    }

    private void AddNumberRow(string label, double value, Action<double> apply,
        Action<NumberBox>? capture = null)
    {
        var box = new NumberBox
        {
            Value = value,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact,
            Margin = new Thickness(0)
        };
        box.ValueChanged += (_, args) =>
        {
            if (_syncing)
            {
                return;
            }

            apply(args.NewValue);
        };
        capture?.Invoke(box);
        AddRow(label, box);
    }

    private void AddTextRow(string label, string value, Action<string> apply)
    {
        var box = new TextBox
        {
            Text = value,
            AcceptsReturn = true,
            MinHeight = 64,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0)
        };
        box.TextChanged += (_, _) =>
        {
            if (!_syncing)
            {
                apply(box.Text ?? "");
            }
        };
        AddRow(label, box);
    }

    private void AddColorRow(string label, string value, Action<string> apply)
    {
        var picker = new ColorPicker
        {
            Color = ParseColor(value, Colors.White),
            Margin = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        picker.PropertyChanged += (_, e) =>
        {
            if (!_syncing && e.Property == ColorPicker.ColorProperty)
            {
                apply(ToHex(picker.Color));
            }
        };
        AddRow(label, picker);
    }

    private void AddWeightRow(CustomSplashElement element)
    {
        var combo = new ComboBox
        {
            ItemsSource = CustomSplashStyleValues.Weights,
            SelectedItem = CustomSplashStyleValues.NormalizeWeight(element.FontWeight),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        combo.SelectionChanged += (_, _) =>
        {
            if (_syncing || combo.SelectedItem is not string weight)
            {
                return;
            }

            element.FontWeight = weight;
            RefreshSelectedContent();
        };
        AddRow("字重", combo);
    }

    private void AddStretchRow(CustomSplashElement element)
    {
        var combo = new ComboBox
        {
            ItemsSource = CustomSplashStyleValues.Stretches,
            SelectedItem = CustomSplashStyleValues.NormalizeStretch(element.Stretch),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        combo.SelectionChanged += (_, _) =>
        {
            if (_syncing || combo.SelectedItem is not string stretch)
            {
                return;
            }

            element.Stretch = stretch;
            RefreshSelectedContent();
        };
        AddRow("填充方式", combo);
    }

    private void AddShapeRow(CustomSplashElement element)
    {
        var combo = new ComboBox
        {
            ItemsSource = CustomSplashStyleValues.Shapes,
            SelectedItem = CustomSplashStyleValues.NormalizeShape(element.Shape),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        combo.SelectionChanged += (_, _) =>
        {
            if (_syncing || combo.SelectedItem is not string shape)
            {
                return;
            }

            element.Shape = shape;
            RefreshSelectedContent();
        };
        AddRow("图形", combo);
    }

    private void AddImageKeyRow(CustomSplashElement element)
    {
        var panel = new StackPanel { Spacing = 4 };
        var combo = new ComboBox
        {
            ItemsSource = _style.Images,
            SelectedItem = element.ImageKey,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        combo.SelectionChanged += (_, _) =>
        {
            if (_syncing)
            {
                return;
            }

            element.ImageKey = combo.SelectedItem as string ?? "";
            RefreshSelectedContent();
        };
        panel.Children.Add(combo);

        var button = new Button { Content = "选择图片…", HorizontalAlignment = HorizontalAlignment.Left };
        button.Click += async (_, _) => await PickImageAsync(element);
        panel.Children.Add(button);
        AddRow("图片", panel);
    }

    private async Task PickImageAsync(CustomSplashElement element)
    {
        var storageProvider = StorageProvider;
        var files = await storageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "选择样式图片",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("图片")
                {
                    Patterns = ["*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp", "*.gif"]
                }
            ]
        });
        if (files.Count == 0)
        {
            return;
        }

        var source = files[0].TryGetLocalPath() ?? files[0].Path.LocalPath;
        if (!CustomSplashStyleStore.TryImportImage(source, out var relativePath, out var error) ||
            relativePath == null)
        {
            StatusText.Text = $"导入图片失败：{error}";
            return;
        }

        if (!_style.Images.Contains(relativePath, StringComparer.OrdinalIgnoreCase))
        {
            _style.Images.Add(relativePath);
        }

        element.ImageKey = relativePath;
        _images[relativePath] = await StyleImageLoader.LoadAsync(relativePath);
        BuildCanvas();
        SelectElement(element);
        StatusText.Text = $"已加入图片：{relativePath}";
    }

    private void AddSwitchRow(string label, bool value, Action<bool> apply)
    {
        var toggle = new ToggleSwitch
        {
            IsChecked = value,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        toggle.IsCheckedChanged += (_, _) =>
        {
            if (!_syncing)
            {
                apply(toggle.IsChecked == true);
            }
        };
        AddRow(label, toggle);
    }

    private void AddRow(string label, Control editor)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("72,*") };
        grid.Children.Add(new TextBlock
        {
            Text = label,
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = 12
        });
        Grid.SetColumn(editor, 1);
        grid.Children.Add(editor);
        ElementSettingsHost.Children.Add(grid);
    }

    private void RefreshSelectedContent()
    {
        if (_selected is not { } element || !_wrappers.TryGetValue(element, out var wrapper))
        {
            return;
        }

        wrapper.Width = Math.Max(1, element.Width);
        wrapper.Height = Math.Max(1, element.Height);
        wrapper.Child = CustomSplashStyleRenderer.RenderElement(element, CreateContext());
        Canvas.SetLeft(wrapper, element.X);
        Canvas.SetTop(wrapper, element.Y);
        wrapper.ZIndex = element.Layer;
    }

    private void RefreshSelectedGeometry()
    {
        if (_selected is not { } element || !_wrappers.TryGetValue(element, out var wrapper))
        {
            return;
        }

        wrapper.Width = Math.Max(1, element.Width);
        wrapper.Height = Math.Max(1, element.Height);
        Canvas.SetLeft(wrapper, element.X);
        Canvas.SetTop(wrapper, element.Y);
    }

    private void OnStyleNameChanged(object? sender, TextChangedEventArgs e)
    {
        if (!_syncing)
        {
            _style.Name = StyleNameBox.Text ?? "";
        }
    }

    private void OnCanvasSizeChanged(object? sender, NumberBoxValueChangedEventArgs e)
    {
        if (_syncing)
        {
            return;
        }

        _style.Width = Math.Clamp(CanvasWidthBox.Value, 200, 1920);
        _style.Height = Math.Clamp(CanvasHeightBox.Value, 80, 1080);
        BuildCanvas();
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Delete || _selected is not { } element || e.Source is TextBox)
        {
            return;
        }

        _style.Elements.Remove(element);
        _selected = null;
        BuildCanvas();
        StatusText.Text = "已删除元素。";
    }

    private void OnSaveClick(object? sender, RoutedEventArgs e)
    {
        if (!CustomSplashStyleStore.TrySave(_style, _fileName, out var saved, out var error) ||
            saved == null)
        {
            StatusText.Text = $"保存失败：{error}";
            return;
        }

        _fileName = saved;
        StylePathText.Text = saved;
        StatusText.Text = $"已保存：{saved}";
    }

    private async void OnExportClick(object? sender, RoutedEventArgs e)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "导出自定义启动画面样式",
            SuggestedFileName = Path.GetFileNameWithoutExtension(_fileName),
            DefaultExtension = "json",
            FileTypeChoices = [new FilePickerFileType("样式文件") { Patterns = ["*.json"] }]
        });
        if (file == null)
        {
            return;
        }

        var target = file.TryGetLocalPath() ?? file.Path.LocalPath;
        StatusText.Text = CustomSplashStyleStore.TryExport(_style, target, out var error)
            ? $"已导出：{target}"
            : $"导出失败：{error}";
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

    private static Color ParseColor(string? text, Color fallback) =>
        CustomSplashStyleValues.IsValidColor(text) ? Color.Parse(text!.Trim()) : fallback;

    private static string ToHex(Color color) =>
        $"#{color.A:X2}{color.R:X2}{color.G:X2}{color.B:X2}";
}
