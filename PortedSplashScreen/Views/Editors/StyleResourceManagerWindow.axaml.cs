using System.Globalization;
using Avalonia.Controls;
using Avalonia.Interactivity;
using PortedSplashScreen.Models;
using PortedSplashScreen.Services;

namespace PortedSplashScreen.Views.Editors;

/// <summary>逐项查看样式资源，支持移除引用、删除旧资源目录中的文件与清理未使用项。</summary>
public partial class StyleResourceManagerWindow : Window
{
    private readonly CustomSplashStyle _style;
    private readonly string _fileName;
    private readonly Action _onChanged;

    public StyleResourceManagerWindow(CustomSplashStyle style, string fileName, Action onChanged)
    {
        _style = style;
        _fileName = fileName;
        _onChanged = onChanged;

        InitializeComponent();
        HintText.Text =
            $"样式：{style.Name}（{fileName}）。本地资源只记录原路径；删除文件仅作用于该样式的旧资源目录。";
        RefreshItems();
    }

    /// <summary>资源列表项。公开属性供 Avalonia 绑定。</summary>
    public sealed record ResourceItem(
        string Reference,
        string DisplayName,
        string UsageText,
        string StateText,
        string SizeText,
        bool IsUsed,
        bool IsManaged,
        bool IsRemote);

    private ResourceItem? Selected => ResourceList.SelectedItem as ResourceItem;

    private void RefreshItems()
    {
        var items = new List<ResourceItem>();
        var references = CustomSplashStyleStore.CollectReferences(_style);

        foreach (var reference in references)
        {
            var (usage, usageText) = CountUsage(reference);
            var isRemote = reference.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                           reference.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
            var exists = CustomSplashStyleStore.TryResolveResourcePath(reference, out var path);
            var managed = CustomSplashStyleStore.IsManagedAsset(_fileName, path);
            var state = isRemote ? "远程" : exists ? usage > 0 ? "已使用" : "未使用" : "文件不存在";
            items.Add(new ResourceItem(
                reference,
                GetDisplayName(reference, isRemote),
                usageText,
                state,
                exists && path != null ? FormatSize(path) : "-",
                usage > 0,
                managed,
                isRemote));
        }

        var known = new HashSet<string>(references, StringComparer.OrdinalIgnoreCase);
        var assetDirectory = CustomSplashStyleStore.GetStyleAssetDirectory(_fileName);
        if (assetDirectory != null)
        {
            var folder = Path.GetFileName(assetDirectory);
            foreach (var file in CustomSplashStyleStore.EnumerateStyleAssets(_fileName))
            {
                var reference = folder + "/" + Path.GetFileName(file);
                if (known.Contains(reference))
                {
                    continue;
                }

                items.Add(new ResourceItem(
                    reference,
                    Path.GetFileName(file),
                    "旧资源目录",
                    "未使用",
                    FormatSize(file),
                    IsUsed: false,
                    IsManaged: true,
                    IsRemote: false));
            }
        }

        ResourceList.ItemsSource = items;
        StatusText.Text = items.Count == 0 ? "当前样式没有资源引用。" : $"共 {items.Count} 项资源。";
    }

    private (int Count, string Text) CountUsage(string reference)
    {
        var count = 0;
        var parts = new List<string>();

        if (string.Equals(_style.BackgroundImage, reference, StringComparison.OrdinalIgnoreCase))
        {
            count++;
            parts.Add("背景");
        }

        var elementCount = 0;
        var featureCount = 0;
        foreach (var element in _style.Elements)
        {
            if (element.Kind is CustomSplashElement.KindImage or CustomSplashElement.KindMask &&
                string.Equals(element.ImageKey, reference, StringComparison.OrdinalIgnoreCase))
            {
                elementCount++;
            }

            foreach (var feature in element.Features)
            {
                if (feature != null &&
                    feature.Kind.Equals(CustomSplashFeatureKinds.Mask, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(feature.ImageKey, reference, StringComparison.OrdinalIgnoreCase))
                {
                    featureCount++;
                }
            }
        }

        count += elementCount + featureCount;
        if (elementCount > 0)
        {
            parts.Add($"元素 ×{elementCount}");
        }

        if (featureCount > 0)
        {
            parts.Add($"蒙版特性 ×{featureCount}");
        }

        return (count, parts.Count == 0 ? "未使用" : string.Join("、", parts));
    }

    private static string GetDisplayName(string reference, bool isRemote)
    {
        if (isRemote && Uri.TryCreate(reference, UriKind.Absolute, out var uri))
        {
            var name = Path.GetFileName(uri.AbsolutePath);
            return string.IsNullOrWhiteSpace(name) ? uri.Host : name;
        }

        var localName = Path.GetFileName(reference);
        return string.IsNullOrWhiteSpace(localName) ? reference : localName;
    }

    private static string FormatSize(string path)
    {
        try
        {
            var bytes = new FileInfo(path).Length;
            return bytes switch
            {
                >= 1024 * 1024 => (bytes / 1024d / 1024d).ToString("0.0", CultureInfo.InvariantCulture) + " MB",
                >= 1024 => (bytes / 1024d).ToString("0.0", CultureInfo.InvariantCulture) + " KB",
                _ => bytes + " B"
            };
        }
        catch (Exception)
        {
            return "-";
        }
    }

    private void OnRefreshClick(object? sender, RoutedEventArgs e) => RefreshItems();

    private void OnUseAssetClick(object? sender, RoutedEventArgs e)
    {
        if (Selected is not { } item)
        {
            return;
        }

        if (item.IsUsed)
        {
            StatusText.Text = "该资源已经在样式元素中使用。";
            return;
        }

        if (item.IsRemote)
        {
            StatusText.Text = "远程地址可直接在选择资源时填写，不需要加入本地资源列表。";
            return;
        }

        if (!_style.Images.Contains(item.Reference, StringComparer.OrdinalIgnoreCase))
        {
            _style.Images.Add(item.Reference);
        }

        if (SaveStyle())
        {
            RefreshItems();
            StatusText.Text = $"已加入资源列表：{item.DisplayName}，可在设计器图片/蒙版中选择。";
        }
    }

    private void OnRemoveReferenceClick(object? sender, RoutedEventArgs e)
    {
        if (Selected is not { } item)
        {
            return;
        }

        if (!CustomSplashStyleStore.RemoveReference(_style, item.Reference))
        {
            StatusText.Text = "该资源没有被样式引用。";
            return;
        }

        if (SaveStyle())
        {
            RefreshItems();
            StatusText.Text = $"已移除引用：{item.DisplayName}";
        }
    }

    private void OnDeleteFileClick(object? sender, RoutedEventArgs e)
    {
        if (Selected is not { } item)
        {
            return;
        }

        if (item.IsRemote)
        {
            StatusText.Text = "远程资源没有本地文件，请使用“移除引用”。";
            return;
        }

        if (!CustomSplashStyleStore.TryResolveResourcePath(item.Reference, out var path) || path == null)
        {
            StatusText.Text = "本地文件不存在，只能移除引用。";
            return;
        }

        if (!CustomSplashStyleStore.IsManagedAsset(_fileName, path))
        {
            StatusText.Text = "插件只删除样式旧资源目录内的文件；外部原文件请手动处理。";
            return;
        }

        if (!CustomSplashStyleStore.TryDeleteStyleAsset(_fileName, path, out var error))
        {
            StatusText.Text = $"删除失败：{error}";
            return;
        }

        CustomSplashStyleStore.RemoveReference(_style, item.Reference);
        if (SaveStyle())
        {
            RefreshItems();
            StatusText.Text = $"已删除文件并移除引用：{item.DisplayName}";
        }
    }

    private void OnCleanupClick(object? sender, RoutedEventArgs e)
    {
        if (!CustomSplashStyleStore.TryCleanupUnusedAssets(_style, _fileName,
                out var removedReferences, out var deletedFiles, out var error))
        {
            StatusText.Text = $"清理失败：{error}";
            return;
        }

        if (SaveStyle())
        {
            RefreshItems();
            StatusText.Text = $"清理完成：移除 {removedReferences} 个引用，删除 {deletedFiles} 个文件。";
        }
    }

    private bool SaveStyle()
    {
        if (!CustomSplashStyleStore.TrySave(_style, _fileName, out _, out var error))
        {
            StatusText.Text = $"保存失败：{error}";
            return false;
        }

        _onChanged();
        return true;
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();
}
