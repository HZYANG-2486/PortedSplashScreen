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
    private NumberBox? _rotationBox;
    private bool _syncing;
    private bool _dragging;
    private Point _dragOrigin;
    private double _dragStartX;
    private double _dragStartY;
    private CustomSplashElement? _dragElement;
    private bool _suppressNextClick;
    private readonly StyleEditHistory _history = new();
    private readonly List<Border> _handles = [];
    private Border? _rotationHandle;
    private bool _restoring;
    private bool _resizing;
    private bool _rotating;
    private int _resizeCorner;
    private Rect _resizeStart;
    private Point _rotateCenter;
    private double _rotateStartAngle;
    private double _rotateStartPointer;
    private bool _syncingElementList;
    private bool _syncingGridSize;

    /// <summary>吸附网格下拉框对应的像素值，0 表示关闭。</summary>
    private static readonly int[] GridSizes = [0, 1, 2, 4, 8, 10, 16, 32];

    private double GridSize =>
        Math.Clamp(Plugin.Instance?.Settings.CustomStyleEditorGridSize ?? 8, 0, 64);
    private bool _dirty;
    private bool _closeConfirmed;

    /// <summary>右侧图层列表中的一项。</summary>
    private sealed record ElementListItem(
        CustomSplashElement Element,
        string DisplayName,
        string KindLabel,
        string KindGlyph,
        string LayerLabel);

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
        CanvasCornerRadiusBox.Value = style.CornerRadius;
        CanvasColorPicker.Color = ParseColor(style.BackgroundColor, Colors.Black);
        EditorColorPicker.Color = Plugin.Instance?.Settings.CustomStyleEditorBackgroundColor
                                  ?? Color.Parse("#FF2B2B2B");
        _syncing = false;

        CanvasColorPicker.PropertyChanged += (_, e) =>
        {
            if (!_syncing && e.Property == ColorPicker.ColorProperty)
            {
                PushUndo();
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
        CanvasCornerRadiusBox.ValueChanged += OnCanvasCornerRadiusChanged;
        ZoomBox.SelectionChanged += (_, _) => ApplyZoom();
        InitializeGridSizeBox();
        CreateSelectionHandles();
        DesignCanvas.PointerMoved += OnCanvasPointerMoved;
        DesignCanvas.PointerReleased += OnCanvasPointerReleased;
        KeyDown += OnWindowKeyDown;
        Closing += OnWindowClosing;
        ApplyZoom();
        Opened += async (_, _) =>
        {
            await LoadImagesAsync();
            BuildCanvas();
        };
    }

    private CustomSplashRenderContext CreateContext()
    {
        var placeholders = new Dictionary<string, string?>
        {
            ["SplashStatus"] = "正在启动…",
            ["Progress"] = "60",
            ["Version"] = "1.1.0.1",
            ["CodeName"] = "ClassIsland"
        };
        CustomSplashTextFormatter.AddRuntimePlaceholders(placeholders, DateTime.Now);

        return new CustomSplashRenderContext
        {
            Progress = 0.6,
            ShowImagePlaceholders = true,
            ImageResolver = key => string.IsNullOrWhiteSpace(key) || !_images.TryGetValue(key, out var image)
                ? null
                : image,
            Placeholders = placeholders,
            EnableAnimations = false
        };
    }

    private async Task LoadImagesAsync()
    {
        var keys = new List<string>();
        if (!string.IsNullOrWhiteSpace(_style.BackgroundImage))
        {
            keys.Add(_style.BackgroundImage);
        }

        keys.AddRange(_style.Images);
        keys.AddRange(_style.Elements
            .Where(e => e.Kind is CustomSplashElement.KindImage or CustomSplashElement.KindMask &&
                        !string.IsNullOrWhiteSpace(e.ImageKey))
            .Select(e => e.ImageKey));
        keys.AddRange(_style.Elements
            .SelectMany(e => e.Features)
            .Where(f => f != null &&
                        f.Kind.Equals(CustomSplashFeatureKinds.Mask, StringComparison.OrdinalIgnoreCase) &&
                        !string.IsNullOrWhiteSpace(f.ImageKey))
            .Select(f => f.ImageKey));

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
        var cornerRadius = Math.Max(0, _style.CornerRadius);
        DesignCanvas.Clip = cornerRadius > 0.01
            ? new RectangleGeometry(new Rect(0, 0, DesignCanvas.Width, DesignCanvas.Height))
            {
                RadiusX = cornerRadius,
                RadiusY = cornerRadius
            }
            : null;
        EditorBackground.CornerRadius = new CornerRadius(cornerRadius);
        EditorBackground.Background = new SolidColorBrush(EditorColorPicker.Color);
        DesignCanvas.Children.Clear();
        _wrappers.Clear();

        if (!string.IsNullOrWhiteSpace(_style.BackgroundImage) &&
            _images.TryGetValue(_style.BackgroundImage, out var background) && background != null)
        {
            var image = new Image
            {
                Width = _style.Width,
                Height = _style.Height,
                Stretch = Stretch.UniformToFill,
                IsHitTestVisible = false,
                Source = background
            };
            Canvas.SetLeft(image, 0);
            Canvas.SetTop(image, 0);
            DesignCanvas.Children.Add(image);
        }

        foreach (var element in _style.Elements.OrderBy(e => e.Layer))
        {
            DesignCanvas.Children.Add(CreateWrapper(element));
        }

        foreach (var handle in _handles)
        {
            handle.ZIndex = 10000;
            DesignCanvas.Children.Add(handle);
        }

        UpdateSelectionVisuals();
        BuildElementSettings();
        RefreshElementList();

        _syncing = true;
        CanvasBackgroundImageBox.Text = _style.BackgroundImage ?? "";
        _syncing = false;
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

        var visible = _selected != null;
        foreach (var handle in _handles)
        {
            handle.IsVisible = visible;
        }

        UpdateHandlePositions();
    }

    private void CreateSelectionHandles()
    {
        var cursors = new[]
        {
            StandardCursorType.TopLeftCorner,
            StandardCursorType.TopRightCorner,
            StandardCursorType.BottomLeftCorner,
            StandardCursorType.BottomRightCorner
        };

        for (var index = 0; index < cursors.Length; index++)
        {
            var handle = new Border
            {
                Width = 10,
                Height = 10,
                Background = new SolidColorBrush(Color.Parse("#FF4CC2FF")),
                BorderBrush = Brushes.White,
                BorderThickness = new Thickness(1),
                IsVisible = false,
                Cursor = new Cursor(cursors[index]),
                Tag = index
            };
            handle.PointerPressed += OnHandlePointerPressed;
            _handles.Add(handle);
        }

        _rotationHandle = new Border
        {
            Width = 12,
            Height = 12,
            Background = new SolidColorBrush(Color.Parse("#FFFFB74D")),
            BorderBrush = Brushes.White,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            IsVisible = false,
            Cursor = new Cursor(StandardCursorType.Hand),
            Tag = 4
        };
        _rotationHandle.PointerPressed += OnHandlePointerPressed;
        _handles.Add(_rotationHandle);
    }

    private void UpdateHandlePositions()
    {
        if (_selected is not { } element)
        {
            return;
        }

        var points = new[]
        {
            new Point(element.X, element.Y),
            new Point(element.X + element.Width, element.Y),
            new Point(element.X, element.Y + element.Height),
            new Point(element.X + element.Width, element.Y + element.Height)
        };

        for (var index = 0; index < _handles.Count && index < points.Length; index++)
        {
            Canvas.SetLeft(_handles[index], points[index].X - 5);
            Canvas.SetTop(_handles[index], points[index].Y - 5);
        }

        if (_rotationHandle != null)
        {
            var center = new Point(element.X + element.Width / 2, element.Y + element.Height / 2);
            // 旋转手柄放在元素上方 24px，并跟随元素旋转，便于观察当前角度
            var radians = element.Rotation * Math.PI / 180;
            var distance = element.Height / 2 + 24;
            var offsetX = Math.Sin(radians) * distance;
            var offsetY = -Math.Cos(radians) * distance;
            Canvas.SetLeft(_rotationHandle, center.X + offsetX - 6);
            Canvas.SetTop(_rotationHandle, center.Y + offsetY - 6);
        }
    }

    private void OnHandlePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_selected is not { } element || sender is not Border { Tag: int corner } handle)
        {
            return;
        }

        PushUndo();
        if (corner == 4)
        {
            _rotating = true;
            _rotateCenter = new Point(element.X + element.Width / 2, element.Y + element.Height / 2);
            _rotateStartAngle = element.Rotation;
            var pointer = e.GetPosition(DesignCanvas);
            _rotateStartPointer = Math.Atan2(pointer.Y - _rotateCenter.Y, pointer.X - _rotateCenter.X);
            e.Pointer.Capture(handle);
            e.Handled = true;
            return;
        }

        _resizing = true;
        _resizeCorner = corner;
        _resizeStart = new Rect(element.X, element.Y, element.Width, element.Height);
        e.Pointer.Capture(handle);
        e.Handled = true;
    }

    private void ResizeSelected(Point position)
    {
        if (_selected is not { } element)
        {
            return;
        }

        var left = _resizeStart.X;
        var top = _resizeStart.Y;
        var right = _resizeStart.X + _resizeStart.Width;
        var bottom = _resizeStart.Y + _resizeStart.Height;
        var leftSide = _resizeCorner is 0 or 2;
        var topSide = _resizeCorner is 0 or 1;

        if (leftSide)
        {
            left = Math.Round(Math.Min(SnapEdge(position.X, true), right - 8));
        }
        else
        {
            right = Math.Round(Math.Max(SnapEdge(position.X, true), left + 8));
        }

        if (topSide)
        {
            top = Math.Round(Math.Min(SnapEdge(position.Y, false), bottom - 8));
        }
        else
        {
            bottom = Math.Round(Math.Max(SnapEdge(position.Y, false), top + 8));
        }

        element.X = left;
        element.Y = top;
        element.Width = Math.Max(8, right - left);
        element.Height = Math.Max(8, bottom - top);

        RefreshSelectedContent();
        SyncGeometryBoxes(element);
        UpdateHandlePositions();
    }

    /// <summary>把边缘吸附到 8px 网格；接近画布边缘或中线时优先吸附到对齐线。</summary>
    private double SnapEdge(double value, bool horizontal)
    {
        var max = horizontal ? _style.Width : _style.Height;
        foreach (var target in new[] { 0d, max / 2, max })
        {
            if (Math.Abs(value - target) <= 6)
            {
                return target;
            }
        }

        return CustomSplashStyleValues.SnapToGrid(value, GridSize);
    }

    private void SyncGeometryBoxes(CustomSplashElement element)
    {
        _syncing = true;
        if (_xBox != null) _xBox.Value = element.X;
        if (_yBox != null) _yBox.Value = element.Y;
        if (_widthBox != null) _widthBox.Value = element.Width;
        if (_heightBox != null) _heightBox.Value = element.Height;
        _syncing = false;
    }

    private void OnElementPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Border wrapper || wrapper.Tag is not CustomSplashElement element)
        {
            return;
        }

        PushUndo();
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
        if (_rotating && _selected is { } rotated)
        {
            var pointer = e.GetPosition(DesignCanvas);
            var angle = Math.Atan2(pointer.Y - _rotateCenter.Y, pointer.X - _rotateCenter.X);
            var rotation = _rotateStartAngle + (angle - _rotateStartPointer) * 180 / Math.PI;
            while (rotation > 180) rotation -= 360;
            while (rotation < -180) rotation += 360;
            rotated.Rotation = Math.Round(rotation * 10) / 10;
            RefreshSelectedContent();
            if (_rotationBox != null)
            {
                _syncing = true;
                _rotationBox.Value = rotated.Rotation;
                _syncing = false;
            }

            UpdateHandlePositions();
            return;
        }

        if (_resizing)
        {
            ResizeSelected(e.GetPosition(DesignCanvas));
            return;
        }

        if (!_dragging || _dragElement is not { } element || !_wrappers.TryGetValue(element, out var wrapper))
        {
            return;
        }

        var position = e.GetPosition(DesignCanvas);
        element.X = SnapPosition(Math.Clamp(_dragStartX + position.X - _dragOrigin.X, -element.Width,
            _style.Width - 4), element.Width, true);
        element.Y = SnapPosition(Math.Clamp(_dragStartY + position.Y - _dragOrigin.Y, -element.Height,
            _style.Height - 4), element.Height, false);
        Canvas.SetLeft(wrapper, element.X);
        Canvas.SetTop(wrapper, element.Y);
        UpdateHandlePositions();
        _syncing = true;
        if (_xBox != null) _xBox.Value = element.X;
        if (_yBox != null) _yBox.Value = element.Y;
        _syncing = false;
    }

    /// <summary>拖动元素时吸附到 8px 网格，并优先对齐画布左边/中线/右边。</summary>
    private double SnapPosition(double value, double size, bool horizontal)
    {
        var max = horizontal ? _style.Width : _style.Height;
        foreach (var target in new[] { 0d, (max - size) / 2, max - size })
        {
            if (Math.Abs(value - target) <= 6)
            {
                return Math.Round(target);
            }
        }

        return CustomSplashStyleValues.SnapToGrid(value, GridSize);
    }

    private void OnCanvasPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _dragging = false;
        _dragElement = null;
        _resizing = false;
        _rotating = false;
    }

    private void SelectElement(CustomSplashElement element)
    {
        _selected = element;
        UpdateSelectionVisuals();
        BuildElementSettings();
        SyncElementListSelection();
    }

    /// <summary>按层级从高到低刷新图层列表，便于在元素重叠时快速选中。</summary>
    private void RefreshElementList()
    {
        var items = _style.Elements
            .OrderByDescending(e => e.Layer)
            .Select(CreateListItem)
            .ToList();

        _syncingElementList = true;
        ElementListBox.ItemsSource = items;
        ElementListBox.SelectedItem = items.FirstOrDefault(item => ReferenceEquals(item.Element, _selected));
        _syncingElementList = false;
    }

    private void SyncElementListSelection()
    {
        if (ElementListBox.ItemsSource is not IEnumerable<ElementListItem> items)
        {
            return;
        }

        _syncingElementList = true;
        ElementListBox.SelectedItem = items.FirstOrDefault(item => ReferenceEquals(item.Element, _selected));
        _syncingElementList = false;
    }

    private void OnElementListSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingElementList || ElementListBox.SelectedItem is not ElementListItem item)
        {
            return;
        }

        SelectElement(item.Element);
    }

    private static ElementListItem CreateListItem(CustomSplashElement element)
    {
        var kind = KindName(element.Kind);
        var title = element.Kind switch
        {
            CustomSplashElement.KindText => TrimDetail(element.Text) ?? "空文字",
            CustomSplashElement.KindImage => Path.GetFileName(element.ImageKey ?? "") is { Length: > 0 } name
                ? name
                : "未选择图片",
            CustomSplashElement.KindShape => CustomSplashStyleValues.NormalizeShape(element.Shape) == "Ellipse"
                ? "椭圆"
                : "矩形",
            CustomSplashElement.KindProgress => "启动进度条",
            CustomSplashElement.KindMask => CustomSplashStyleValues.NormalizeMask(element.MaskShape) == "Radial"
                ? "径向蒙版"
                : "线性蒙版",
            _ => kind
        };

        var glyph = element.Kind switch
        {
            CustomSplashElement.KindText => "T",
            CustomSplashElement.KindImage => "▣",
            CustomSplashElement.KindShape => "◆",
            CustomSplashElement.KindProgress => "▬",
            CustomSplashElement.KindMask => "◐",
            _ => "?"
        };

        return new ElementListItem(element, title, kind, glyph, $"L{element.Layer}");
    }

    private static string? TrimDetail(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var text = value.Replace("\r", " ").Replace("\n", " ").Trim();
        return text.Length > 20 ? text[..20] + "…" : text;
    }

    private void InitializeGridSizeBox()
    {
        var size = Plugin.Instance?.Settings.CustomStyleEditorGridSize ?? 8;
        var index = Array.IndexOf(GridSizes, size);
        _syncingGridSize = true;
        GridSizeBox.SelectedIndex = index >= 0 ? index : Array.IndexOf(GridSizes, 8);
        _syncingGridSize = false;

        GridSizeBox.SelectionChanged += (_, _) =>
        {
            if (_syncingGridSize || GridSizeBox.SelectedIndex < 0 ||
                GridSizeBox.SelectedIndex >= GridSizes.Length)
            {
                return;
            }

            if (Plugin.Instance?.Settings is { } settings)
            {
                settings.CustomStyleEditorGridSize = GridSizes[GridSizeBox.SelectedIndex];
            }
        };
    }

    private void ApplyZoom()
    {
        var scale = ZoomBox.SelectedIndex switch
        {
            0 => 0.5,
            1 => 0.75,
            3 => 1.25,
            4 => 1.5,
            5 => 2.0,
            _ => 1.0
        };

        CanvasScaleHost.LayoutTransform = new ScaleTransform(scale, scale);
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
        PushUndo();
        var element = CustomSplashComponentRegistry.Create(
            kind,
            Math.Max(0, Math.Round(x)),
            Math.Max(0, Math.Round(y)),
            _style.Elements.Count == 0 ? 0 : _style.Elements.Max(e => e.Layer) + 1);

        if (element.Kind.Equals(CustomSplashElement.KindImage, StringComparison.OrdinalIgnoreCase))
        {
            element.ImageKey = _style.Images.FirstOrDefault() ?? "";
        }

        _style.Elements.Add(element);
        BuildCanvas();
        SelectElement(element);
        StatusText.Text = $"已添加{CustomSplashComponentRegistry.GetDisplayName(kind)}，可直接在画布上拖动。";
    }

    private static string KindName(string kind) =>
        CustomSplashComponentRegistry.GetDisplayName(kind);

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
                Foreground = new SolidColorBrush(Color.Parse("#FF9A9A9A")),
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
        AddNumberRow("旋转", CustomSplashFeatureRegistry.GetRotation(element),
            value =>
            {
                if (_selected is { } el)
                {
                    el.Rotation = Math.Clamp(value, -180, 180);
                    SetCommonFeature(el, CustomSplashFeatureKinds.Rotate,
                        feature => feature.Angle = el.Rotation, el.Rotation);
                }

                RefreshSelectedContent();
            },
            box => _rotationBox = box);
        AddNumberRow("不透明度", CustomSplashFeatureRegistry.GetOpacity(element),
            value =>
            {
                if (_selected is { } el)
                {
                    el.Opacity = Math.Clamp(value, 0, 1);
                    SetCommonFeature(el, CustomSplashFeatureKinds.Opacity,
                        feature => feature.Value = el.Opacity, el.Opacity - 1);
                }

                RefreshSelectedContent();
            });
        AddNumberRow("层级", element.Layer,
            value => { if (_selected is { } el) el.Layer = (int)value; RefreshSelectedContent(); });

        foreach (var property in CustomSplashComponentRegistry.Get(element.Kind).Properties)
        {
            AddComponentProperty(element, property);
        }

        AddCommonFeatureSection(element);

        var layerPanel = new StackPanel { Spacing = 6 };
        layerPanel.Children.Add(new TextBlock
        {
            Text = "层级",
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.Parse("#FF9A9A9A"))
        });
        var layerButtons = new WrapPanel { Orientation = Orientation.Horizontal };
        layerButtons.Children.Add(CreateLayerButton("置顶", () => SendToLayerEdge(element, front: true)));
        layerButtons.Children.Add(CreateLayerButton("上移", () => MoveLayer(element, 1)));
        layerButtons.Children.Add(CreateLayerButton("下移", () => MoveLayer(element, -1)));
        layerButtons.Children.Add(CreateLayerButton("置底", () => SendToLayerEdge(element, front: false)));
        layerPanel.Children.Add(layerButtons);
        ElementSettingsHost.Children.Add(layerPanel);

        var deleteButton = new Button
        {
            Content = "删除此元素",
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 8, 0, 0)
        };
        deleteButton.Click += (_, _) =>
        {
            PushUndo();
            _style.Elements.Remove(element);
            _selected = null;
            BuildCanvas();
            StatusText.Text = "已删除元素。";
        };
        ElementSettingsHost.Children.Add(deleteButton);
    }

    private void AddComponentProperty(CustomSplashElement element,
        CustomSplashPropertyDescriptor property)
    {
        switch (property.Editor)
        {
            case CustomSplashPropertyEditor.Text:
                AddTextRow(property.Label, property.Get(element) as string ?? "", value =>
                {
                    property.Set(element, value);
                    RefreshSelectedContent();
                });
                break;

            case CustomSplashPropertyEditor.PlaceholderText:
                AddPlaceholderTextRow(element, property);
                break;

            case CustomSplashPropertyEditor.Number:
                AddNumberRow(property.Label, AsDouble(property.Get(element)), value =>
                {
                    property.Set(element, Math.Clamp(value, property.Min, property.Max));
                    RefreshSelectedContent();
                });
                break;

            case CustomSplashPropertyEditor.Color:
                AddColorRow(property.Label, property.Get(element) as string ?? "", value =>
                {
                    property.Set(element, value);
                    RefreshSelectedContent();
                });
                break;

            case CustomSplashPropertyEditor.Switch:
                AddSwitchRow(property.Label, property.Get(element) is true, value =>
                {
                    property.Set(element, value);
                    RefreshSelectedContent();
                });
                break;

            case CustomSplashPropertyEditor.Combo:
                AddComponentComboRow(element, property);
                break;

            case CustomSplashPropertyEditor.Image:
                AddComponentImageRow(element, property, allowVideo: true);
                break;

            case CustomSplashPropertyEditor.MaskImage:
                AddComponentImageRow(element, property, allowVideo: false);
                break;
        }
    }

    private void AddPlaceholderTextRow(CustomSplashElement element,
        CustomSplashPropertyDescriptor property)
    {
        var panel = new StackPanel { Spacing = 4 };
        var textBox = new TextBox
        {
            Text = property.Get(element) as string ?? "",
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 62
        };
        textBox.TextChanged += (_, _) =>
        {
            if (_syncing)
            {
                return;
            }

            property.Set(element, textBox.Text ?? "");
            RefreshSelectedContent();
        };
        panel.Children.Add(textBox);

        var insertRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var placeholders = new ComboBox
        {
            ItemsSource = CustomSplashTextFormatter.WellKnown,
            SelectedIndex = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var insert = new Button { Content = "插入", Margin = new Thickness(6, 0, 0, 0) };
        insert.Click += (_, _) =>
        {
            if (placeholders.SelectedItem is not CustomSplashPlaceholder placeholder)
            {
                return;
            }

            var text = textBox.Text ?? "";
            var start = textBox.SelectionStart;
            var end = textBox.SelectionEnd;
            if (start < 0 || end < start)
            {
                start = Math.Clamp(textBox.CaretIndex, 0, text.Length);
                end = start;
            }

            start = Math.Clamp(start, 0, text.Length);
            end = Math.Clamp(end, start, text.Length);
            textBox.Text = text.Remove(start, end - start).Insert(start, placeholder.Token);
            textBox.CaretIndex = start + placeholder.Token.Length;
            property.Set(element, textBox.Text);
            RefreshSelectedContent();
        };
        insertRow.Children.Add(placeholders);
        Grid.SetColumn(insert, 1);
        insertRow.Children.Add(insert);
        panel.Children.Add(insertRow);

        panel.Children.Add(new TextBlock
        {
            Text = "占位符会在预览和真实启动时替换；未知占位符保持原样。",
            FontSize = 11,
            Foreground = new SolidColorBrush(Color.Parse("#FF9A9A9A")),
            TextWrapping = TextWrapping.Wrap
        });

        AddRow(property.Label, panel);
    }

    private void AddComponentComboRow(CustomSplashElement element,
        CustomSplashPropertyDescriptor property)
    {
        var options = property.Options ?? [];
        var current = property.Get(element) as string ?? "";
        var combo = new ComboBox
        {
            ItemsSource = options,
            SelectedItem = options.FirstOrDefault(option =>
                option.Value.Equals(current, StringComparison.OrdinalIgnoreCase)),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        combo.SelectionChanged += (_, _) =>
        {
            if (_syncing || combo.SelectedItem is not CustomSplashPropertyOption option)
            {
                return;
            }

            PushUndo();
            property.Set(element, option.Value);
            RefreshSelectedContent();
        };
        AddRow(property.Label, combo);
    }

    private void AddComponentImageRow(CustomSplashElement element,
        CustomSplashPropertyDescriptor property, bool allowVideo)
    {
        var panel = new StackPanel { Spacing = 4 };
        var current = property.Get(element) as string ?? "";
        var combo = new ComboBox
        {
            ItemsSource = _style.Images,
            SelectedItem = current,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        combo.SelectionChanged += (_, _) =>
        {
            if (_syncing)
            {
                return;
            }

            PushUndo();
            property.Set(element, combo.SelectedItem as string ?? "");
            RefreshSelectedContent();
        };
        panel.Children.Add(combo);

        var pick = new Button
        {
            Content = allowVideo ? "选择图片或视频…" : "选择图片…",
            HorizontalAlignment = HorizontalAlignment.Left
        };
        pick.Click += async (_, _) =>
        {
            var reference = await PickImageReferenceAsync(
                allowVideo ? "选择样式图片或视频" : "选择图片", allowVideo);
            if (reference == null)
            {
                return;
            }

            PushUndo();
            property.Set(element, reference);
            BuildCanvas();
            SelectElement(element);
            StatusText.Text = $"已加入图片：{reference}";
        };

        var remote = new Button { Content = "网络地址…" };
        remote.Click += async (_, _) =>
        {
            var url = await PromptForTextAsync("添加网络资源",
                "输入图片或视频的 http/https 地址：", "https://example.com/bg.mp4");
            if (url == null)
            {
                return;
            }

            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                StatusText.Text = "网络地址无效，需要 http 或 https 链接。";
                return;
            }

            PushUndo();
            if (!_style.Images.Contains(url, StringComparer.OrdinalIgnoreCase))
            {
                _style.Images.Add(url);
            }

            property.Set(element, url);
            _ = StyleImageLoader.ResolveLocalPathAsync(url);
            RefreshSelectedContent();
            StatusText.Text = "已添加网络资源，启动时会下载并缓存。";
        };

        var clear = new Button { Content = "清除" };
        clear.Click += (_, _) =>
        {
            PushUndo();
            property.Set(element, "");
            RefreshSelectedContent();
            BuildElementSettings();
        };

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        buttons.Children.Add(pick);
        buttons.Children.Add(remote);
        buttons.Children.Add(clear);
        panel.Children.Add(buttons);

        if (!string.IsNullOrWhiteSpace(property.Hint))
        {
            panel.Children.Add(new TextBlock
            {
                Text = property.Hint,
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.Parse("#FF9A9A9A")),
                TextWrapping = TextWrapping.Wrap
            });
        }

        AddRow(property.Label, panel);
    }

    private static double AsDouble(object? value) => value switch
    {
        double number => number,
        float number => number,
        int number => number,
        long number => number,
        _ => 0
    };

    private void AddCommonFeatureSection(CustomSplashElement element)
    {
        ElementSettingsHost.Children.Add(new TextBlock
        {
            Text = "通用特性",
            FontWeight = FontWeight.SemiBold,
            Margin = new Thickness(0, 12, 0, 0)
        });
        ElementSettingsHost.Children.Add(new TextBlock
        {
            Text = "圆角、描边、阴影、字体与蒙版可以应用到任意控件。",
            FontSize = 11,
            Foreground = new SolidColorBrush(Color.Parse("#FF9A9A9A")),
            TextWrapping = TextWrapping.Wrap
        });

        var fontBox = new AutoCompleteBox
        {
            Text = element.FontFamily,
            Watermark = "默认字体或已安装字体名",
            MinimumPrefixLength = 0
        };
        try
        {
            fontBox.ItemsSource = FontManager.Current.SystemFonts
                .Select(font => font.Name)
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(name => name, StringComparer.CurrentCulture)
                .ToList();
        }
        catch (Exception)
        {
            // 某些无字体服务的环境下忽略字体列表，仍允许手动输入
        }

        fontBox.PropertyChanged += (_, args) =>
        {
            if (_syncing || args.Property != AutoCompleteBox.TextProperty)
            {
                return;
            }

            element.FontFamily = fontBox.Text?.Trim() ?? "";
            RefreshSelectedContent();
        };
        AddRow("字体", fontBox);

        AddNumberRow("圆角", CustomSplashFeatureRegistry.GetCornerRadius(element), value =>
        {
            if (_selected is not { } selected)
            {
                return;
            }

            var radius = Math.Clamp(value, 0, 1000);
            selected.CornerRadius = radius;
            SetCommonFeature(selected, CustomSplashFeatureKinds.Corner,
                feature => feature.Radius = radius, radius);
            RefreshSelectedContent();
        });

        AddFeatureSwitchRow(element, CustomSplashFeatureKinds.Shadow, "阴影",
            feature =>
            {
                feature.Color = "#80000000";
                feature.Blur = 12;
                feature.OffsetX = 0;
                feature.OffsetY = 4;
            },
            feature =>
            {
                AddColorRow("阴影色", feature.Color, value =>
                {
                    feature.Color = value;
                    RefreshSelectedContent();
                });
                AddNumberRow("模糊", feature.Blur, value =>
                {
                    feature.Blur = Math.Max(0, value);
                    RefreshSelectedContent();
                });
                AddNumberRow("X 偏移", feature.OffsetX, value =>
                {
                    feature.OffsetX = value;
                    RefreshSelectedContent();
                });
                AddNumberRow("Y 偏移", feature.OffsetY, value =>
                {
                    feature.OffsetY = value;
                    RefreshSelectedContent();
                });
            });

        AddFeatureSwitchRow(element, CustomSplashFeatureKinds.Outline, "描边",
            feature =>
            {
                feature.Color = "#FFFFFFFF";
                feature.Thickness = 2;
            },
            feature =>
            {
                AddColorRow("描边色", feature.Color, value =>
                {
                    feature.Color = value;
                    RefreshSelectedContent();
                });
                AddNumberRow("描边宽", feature.Thickness, value =>
                {
                    feature.Thickness = Math.Max(0, value);
                    RefreshSelectedContent();
                });
            });

        AddFeatureSwitchRow(element, CustomSplashFeatureKinds.Mask, "蒙版",
            feature =>
            {
                feature.Mode = "Linear";
                feature.Color = "#FFFFFFFF";
                feature.EndColor = "#00000000";
                feature.Angle = 0;
            },
            feature => BuildMaskFeatureDetails(feature));
    }

    private void BuildMaskFeatureDetails(ElementFeature feature)
    {
        var mode = CustomSplashStyleValues.NormalizeFeatureMask(feature.Mode);
        var options = new List<NamedOption>
        {
            new("Linear", "线性渐变"),
            new("Radial", "径向渐变"),
            new("Image", "图片蒙版")
        };
        AddFeatureComboRow("蒙版类型", mode, options, value =>
        {
            feature.Mode = value;
            BuildElementSettings();
            RefreshSelectedContent();
        });

        if (mode == "Image")
        {
            AddFeatureImageRow(feature);
            AddSwitchRow("黑白反转", feature.Invert, value =>
            {
                feature.Invert = value;
                RefreshSelectedContent();
            });
            return;
        }

        AddColorRow("蒙版起始", feature.Color, value =>
        {
            feature.Color = value;
            RefreshSelectedContent();
        });
        AddColorRow("蒙版结束", feature.EndColor, value =>
        {
            feature.EndColor = value;
            RefreshSelectedContent();
        });

        if (mode == "Linear")
        {
            AddNumberRow("蒙版角度", feature.Angle, value =>
            {
                feature.Angle = Math.Clamp(value, -360, 360);
                RefreshSelectedContent();
            });
        }

        AddSwitchRow("动态旋转", feature.Animate, value =>
        {
            feature.Animate = value;
            RefreshSelectedContent();
        });
    }

    private void AddFeatureComboRow(string label, string current,
        IReadOnlyList<NamedOption> options, Action<string> changed)
    {
        var combo = new ComboBox
        {
            ItemsSource = options,
            SelectedItem = options.FirstOrDefault(option =>
                option.Value.Equals(current, StringComparison.OrdinalIgnoreCase)),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        combo.SelectionChanged += (_, _) =>
        {
            if (_syncing || combo.SelectedItem is not NamedOption option)
            {
                return;
            }

            PushUndo();
            changed(option.Value);
        };
        AddRow(label, combo);
    }

    private void AddFeatureImageRow(ElementFeature feature)
    {
        var panel = new StackPanel { Spacing = 4 };
        var combo = new ComboBox
        {
            ItemsSource = _style.Images,
            SelectedItem = feature.ImageKey,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        combo.SelectionChanged += (_, _) =>
        {
            if (_syncing)
            {
                return;
            }

            PushUndo();
            feature.ImageKey = combo.SelectedItem as string ?? "";
            RefreshSelectedContent();
        };
        panel.Children.Add(combo);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        var pick = new Button { Content = "选择蒙版图片…" };
        pick.Click += async (_, _) =>
        {
            var reference = await PickImageReferenceAsync("选择蒙版图片");
            if (reference == null)
            {
                return;
            }

            PushUndo();
            feature.ImageKey = reference;
            BuildElementSettings();
            RefreshSelectedContent();
        };
        var remote = new Button { Content = "网络地址…" };
        remote.Click += async (_, _) =>
        {
            var url = await PromptForTextAsync("添加网络蒙版",
                "输入图片的 http/https 地址：", "https://example.com/mask.png");
            if (url == null)
            {
                return;
            }

            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                StatusText.Text = "网络地址无效，需要 http 或 https 链接。";
                return;
            }

            PushUndo();
            if (!_style.Images.Contains(url, StringComparer.OrdinalIgnoreCase))
            {
                _style.Images.Add(url);
            }

            feature.ImageKey = url;
            _ = StyleImageLoader.ResolveLocalPathAsync(url);
            BuildElementSettings();
            RefreshSelectedContent();
        };
        var clear = new Button { Content = "清除" };
        clear.Click += (_, _) =>
        {
            PushUndo();
            feature.ImageKey = "";
            RefreshSelectedContent();
            BuildElementSettings();
        };
        buttons.Children.Add(pick);
        buttons.Children.Add(remote);
        buttons.Children.Add(clear);
        panel.Children.Add(buttons);

        panel.Children.Add(new TextBlock
        {
            Text = "图片蒙版按亮度生效：黑色区域保留控件，白色区域隐藏；可打开“黑白反转”。",
            FontSize = 11,
            Foreground = new SolidColorBrush(Color.Parse("#FF9A9A9A")),
            TextWrapping = TextWrapping.Wrap
        });

        AddRow("蒙版图片", panel);
    }

    private void AddFeatureSwitchRow(CustomSplashElement element, string kind, string label,
        Action<ElementFeature> applyDefaults, Action<ElementFeature> buildDetails)
    {
        var feature = CustomSplashFeatureRegistry.Find(element, kind);
        var toggle = new ToggleSwitch
        {
            IsChecked = feature != null,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        toggle.IsCheckedChanged += (_, _) =>
        {
            if (_syncing)
            {
                return;
            }

            PushUndo();
            if (toggle.IsChecked == true)
            {
                applyDefaults(CustomSplashFeatureRegistry.Ensure(element, kind));
            }
            else
            {
                CustomSplashFeatureRegistry.Remove(element, kind);
            }

            BuildElementSettings();
            RefreshSelectedContent();
        };

        AddRow(label, toggle);
        if (feature != null)
        {
            buildDetails(feature);
        }
    }

    /// <summary>同步通用特性；值为默认值时移除特性，避免样式文件出现无意义的条目。</summary>
    private static void SetCommonFeature(CustomSplashElement element, string kind,
        Action<ElementFeature> apply, double presenceValue)
    {
        if (Math.Abs(presenceValue) < 0.0001)
        {
            CustomSplashFeatureRegistry.Remove(element, kind);
            return;
        }

        apply(CustomSplashFeatureRegistry.Ensure(element, kind));
    }

    private void OnLayerTopClick(object? sender, RoutedEventArgs e) =>
        ApplyLayerAction(element => SendToLayerEdge(element, front: true));

    private void OnLayerUpClick(object? sender, RoutedEventArgs e) =>
        ApplyLayerAction(element => MoveLayer(element, 1));

    private void OnLayerDownClick(object? sender, RoutedEventArgs e) =>
        ApplyLayerAction(element => MoveLayer(element, -1));

    private void OnLayerBottomClick(object? sender, RoutedEventArgs e) =>
        ApplyLayerAction(element => SendToLayerEdge(element, front: false));

    private void ApplyLayerAction(Action<CustomSplashElement> action)
    {
        if (_selected is not { } element)
        {
            return;
        }

        PushUndo();
        action(element);
        RefreshAfterLayerChange();
        BuildElementSettings();
    }

    private Button CreateLayerButton(string text, Action action)
    {
        var button = new Button
        {
            Content = text,
            Margin = new Thickness(0, 0, 6, 6),
            FontSize = 12
        };
        button.Click += (_, _) =>
        {
            PushUndo();
            action();
            RefreshAfterLayerChange();
        };
        return button;
    }

    /// <summary>把元素与相邻层级的元素交换，实现上移/下移。</summary>
    private void MoveLayer(CustomSplashElement element, int direction)
    {
        var ordered = _style.Elements.OrderBy(e => e.Layer).ToList();
        // 导入的样式可能有多层相同数值，先规整为连续层级，交换才有意义
        for (var i = 0; i < ordered.Count; i++)
        {
            ordered[i].Layer = i;
        }

        var index = ordered.IndexOf(element);
        var target = index + direction;
        if (index < 0 || target < 0 || target >= ordered.Count)
        {
            return;
        }

        (ordered[index].Layer, ordered[target].Layer) = (ordered[target].Layer, ordered[index].Layer);
    }

    /// <summary>把元素放到最上层或最下层。</summary>
    private void SendToLayerEdge(CustomSplashElement element, bool front)
    {
        if (_style.Elements.Count == 0)
        {
            return;
        }

        element.Layer = front
            ? _style.Elements.Max(e => e.Layer) + 1
            : _style.Elements.Min(e => e.Layer) - 1;
    }

    private void RefreshAfterLayerChange()
    {
        foreach (var (element, wrapper) in _wrappers)
        {
            wrapper.ZIndex = element.Layer;
        }

        RefreshElementList();
        StatusText.Text = "已调整层级。";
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

            PushUndo();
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
                PushUndo();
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
                PushUndo();
                apply(ToHex(picker.Color));
            }
        };
        AddRow(label, picker);
    }

    /// <summary>ComboBox 中显示中文、保存英文值的选项。</summary>
    private sealed record NamedOption(string Value, string Display)
    {
        public override string ToString() => Display;
    }

    private async Task<string?> PickImageReferenceAsync(string title, bool allowVideo = false)
    {
        var filters = new List<FilePickerFileType>
        {
            new("图片")
            {
                Patterns = ["*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp", "*.gif"]
            }
        };
        if (allowVideo)
        {
            filters.Add(new FilePickerFileType("视频")
            {
                Patterns = ["*.mp4", "*.webm", "*.mov", "*.mkv", "*.m4v", "*.avi"]
            });
        }

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = filters
        });
        if (files.Count == 0)
        {
            return null;
        }

        var source = files[0].TryGetLocalPath() ?? files[0].Path.LocalPath;
        if (!CustomSplashStyleStore.TryImportImage(source, out var reference, out var error) ||
            reference == null)
        {
            StatusText.Text = $"导入图片失败：{error}";
            return null;
        }

        if (!_style.Images.Contains(reference, StringComparer.OrdinalIgnoreCase))
        {
            _style.Images.Add(reference);
        }

        _images[reference] = await StyleImageLoader.LoadAsync(reference);
        return reference;
    }

    private async void OnPickCanvasBackgroundClick(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "选择样式背景图片",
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

        PushUndo();
        _style.BackgroundImage = relativePath;
        if (!_style.Images.Contains(relativePath, StringComparer.OrdinalIgnoreCase))
        {
            _style.Images.Add(relativePath);
        }

        _images[relativePath] = await StyleImageLoader.LoadAsync(relativePath);
        BuildCanvas();
        StatusText.Text = $"已设置背景图片：{relativePath}";
    }

    private void OnClearCanvasBackgroundClick(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_style.BackgroundImage))
        {
            return;
        }

        PushUndo();
        _style.BackgroundImage = null;
        BuildCanvas();
        StatusText.Text = "已清除背景图片。";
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
                PushUndo();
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
        if (wrapper.Child is Control child)
        {
            child.Width = Math.Max(1, element.Width);
            child.Height = Math.Max(1, element.Height);
        }

        Canvas.SetLeft(wrapper, element.X);
        Canvas.SetTop(wrapper, element.Y);
    }

    private void OnStyleNameChanged(object? sender, TextChangedEventArgs e)
    {
        if (!_syncing)
        {
            PushUndo();
            _style.Name = StyleNameBox.Text ?? "";
        }
    }

    private void OnCanvasSizeChanged(object? sender, NumberBoxValueChangedEventArgs e)
    {
        if (_syncing)
        {
            return;
        }

        PushUndo();
        _style.Width = Math.Clamp(CanvasWidthBox.Value, 200, 1920);
        _style.Height = Math.Clamp(CanvasHeightBox.Value, 80, 1080);
        BuildCanvas();
    }

    private void OnCanvasCornerRadiusChanged(object? sender, NumberBoxValueChangedEventArgs e)
    {
        if (_syncing)
        {
            return;
        }

        PushUndo();
        _style.CornerRadius = Math.Clamp(CanvasCornerRadiusBox.Value, 0, 1000);
        BuildCanvas();
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) && e.Key == Key.Z)
        {
            Undo();
            e.Handled = true;
            return;
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) && e.Key == Key.Y)
        {
            Redo();
            e.Handled = true;
            return;
        }

        if (e.Key != Key.Delete || _selected is not { } element || e.Source is TextBox)
        {
            return;
        }

        PushUndo();
        _style.Elements.Remove(element);
        _selected = null;
        BuildCanvas();
        StatusText.Text = "已删除元素。";
    }

    private void OnSaveClick(object? sender, RoutedEventArgs e) => TrySaveNow();

    private bool TrySaveNow()
    {
        if (!CustomSplashStyleStore.TrySave(_style, _fileName, out var saved, out var error) ||
            saved == null)
        {
            StatusText.Text = $"保存失败：{error}";
            return false;
        }

        _fileName = saved;
        StylePathText.Text = saved;
        _dirty = false;
        StatusText.Text = $"已保存：{saved}";
        return true;
    }

    private async void OnExportClick(object? sender, RoutedEventArgs e)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "导出自定义启动画面样式",
            SuggestedFileName = Path.GetFileNameWithoutExtension(_fileName),
            DefaultExtension = "zip",
            FileTypeChoices =
            [
                new FilePickerFileType("样式包（含资源）") { Patterns = ["*.zip"] },
                new FilePickerFileType("仅样式 JSON") { Patterns = ["*.json"] }
            ]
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

    private void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_closeConfirmed || !_dirty)
        {
            return;
        }

        // 有未保存的修改：先取消关闭，询问用户后再真正关闭
        e.Cancel = true;
        _ = ConfirmCloseAsync();
    }

    private async Task ConfirmCloseAsync()
    {
        var choice = await ShowUnsavedDialogAsync();
        if (choice == UnsavedChoice.Cancel)
        {
            return;
        }

        if (choice == UnsavedChoice.Save && !TrySaveNow())
        {
            return;
        }

        _closeConfirmed = true;
        Close();
    }

    private enum UnsavedChoice
    {
        Save,
        Discard,
        Cancel
    }

    private async Task<string?> PromptForTextAsync(string title, string label, string watermark)
    {
        var tcs = new TaskCompletionSource<string?>();
        var dialog = new Window
        {
            Title = title,
            Width = 520,
            Height = 210,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };

        var box = new TextBox { Watermark = watermark };
        var okButton = new Button { Content = "确定", IsDefault = true };
        var cancelButton = new Button { Content = "取消", IsCancel = true };
        okButton.Click += (_, _) =>
        {
            var text = box.Text?.Trim();
            tcs.TrySetResult(string.IsNullOrWhiteSpace(text) ? null : text);
            dialog.Close();
        };
        cancelButton.Click += (_, _) =>
        {
            tcs.TrySetResult(null);
            dialog.Close();
        };
        dialog.Closed += (_, _) => tcs.TrySetResult(null);
        dialog.Opened += (_, _) => box.Focus();

        dialog.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 12,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap },
                box,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Children = { cancelButton, okButton }
                }
            }
        };

        dialog.Show(this);
        return await tcs.Task;
    }

    private async Task<UnsavedChoice> ShowUnsavedDialogAsync()
    {
        var tcs = new TaskCompletionSource<UnsavedChoice>();
        var dialog = new Window
        {
            Title = "未保存的更改",
            Width = 420,
            Height = 190,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };

        var saveButton = new Button { Content = "保存并关闭", IsDefault = true };
        var discardButton = new Button { Content = "不保存" };
        var cancelButton = new Button { Content = "取消", IsCancel = true };
        saveButton.Click += (_, _) => { tcs.TrySetResult(UnsavedChoice.Save); dialog.Close(); };
        discardButton.Click += (_, _) => { tcs.TrySetResult(UnsavedChoice.Discard); dialog.Close(); };
        cancelButton.Click += (_, _) => { tcs.TrySetResult(UnsavedChoice.Cancel); dialog.Close(); };
        dialog.Closed += (_, _) => tcs.TrySetResult(UnsavedChoice.Cancel);

        dialog.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 16,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Children =
            {
                new TextBlock
                {
                    Text = "当前样式有未保存的更改，直接关闭会丢失这些修改。",
                    TextWrapping = TextWrapping.Wrap
                },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Children = { cancelButton, discardButton, saveButton }
                }
            }
        };

        dialog.Show(this);
        return await tcs.Task;
    }

    private void PushUndo()
    {
        if (_restoring || _syncing)
        {
            return;
        }

        _history.Push(CustomSplashStyleSerializer.Serialize(_style));
        _dirty = true;
        UpdateHistoryButtons();
    }

    private void Undo()
    {
        if (_history.TryUndo(CustomSplashStyleSerializer.Serialize(_style), out var snapshot))
        {
            ApplySnapshot(snapshot);
        }
    }

    private void Redo()
    {
        if (_history.TryRedo(CustomSplashStyleSerializer.Serialize(_style), out var snapshot))
        {
            ApplySnapshot(snapshot);
        }
    }

    private void ApplySnapshot(string json)
    {
        if (!CustomSplashStyleSerializer.TryDeserialize(json, out var restored, out var error) ||
            restored == null)
        {
            StatusText.Text = $"无法撤销/重做：{error}";
            return;
        }

        _restoring = true;
        _syncing = true;
        _style.Name = restored.Name;
        _style.Width = restored.Width;
        _style.Height = restored.Height;
        _style.BackgroundColor = restored.BackgroundColor;
        _style.BackgroundImage = restored.BackgroundImage;
        _style.CornerRadius = restored.CornerRadius;
        _style.Images.Clear();
        _style.Images.AddRange(restored.Images);
        _style.Elements.Clear();
        _style.Elements.AddRange(restored.Elements);
        _selected = null;
        StyleNameBox.Text = restored.Name;
        CanvasWidthBox.Value = restored.Width;
        CanvasHeightBox.Value = restored.Height;
        CanvasCornerRadiusBox.Value = restored.CornerRadius;
        CanvasColorPicker.Color = ParseColor(restored.BackgroundColor, Colors.Black);
        _syncing = false;
        _restoring = false;
        _dirty = true;
        BuildCanvas();
        UpdateHistoryButtons();
    }

    private void UpdateHistoryButtons()
    {
        UndoButton.IsEnabled = _history.CanUndo;
        RedoButton.IsEnabled = _history.CanRedo;
    }

    private void OnUndoClick(object? sender, RoutedEventArgs e) => Undo();

    private void OnRedoClick(object? sender, RoutedEventArgs e) => Redo();

    private static Color ParseColor(string? text, Color fallback) =>
        CustomSplashStyleValues.IsValidColor(text) ? Color.Parse(text!.Trim()) : fallback;

    private static string ToHex(Color color) =>
        $"#{color.A:X2}{color.R:X2}{color.G:X2}{color.B:X2}";
}
