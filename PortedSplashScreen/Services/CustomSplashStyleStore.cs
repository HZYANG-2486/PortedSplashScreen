using PortedSplashScreen.Models;

namespace PortedSplashScreen.Services;

/// <summary>样式目录中的一个样式文件。</summary>
public sealed class CustomSplashStyleEntry
{
    public required string FileName { get; init; }

    public required CustomSplashStyle Style { get; init; }

    /// <summary>列表中显示的名称，样式未命名时退回文件名。</summary>
    public string DisplayName =>
        string.IsNullOrWhiteSpace(Style.Name) ? Path.GetFileNameWithoutExtension(FileName) : Style.Name;
}

/// <summary>
/// 自定义样式文件的存取：扫描、导入、导出与文件名归一化。
/// 样式统一放在插件配置目录的 Styles 子目录中，配置里只保存文件名，便于迁移。
/// </summary>
public static class CustomSplashStyleStore
{
    /// <summary>样式目录；由插件初始化时指向配置目录。</summary>
    public static string RootDirectory { get; set; } =
        Path.Combine(AppContext.BaseDirectory, "Styles");

    /// <summary>获取样式目录，不存在时自动创建。</summary>
    public static string GetDirectory() => EnsureDirectory();

    /// <summary>列举可用的样式文件，损坏或校验失败的文件会被跳过。</summary>
    public static IReadOnlyList<CustomSplashStyleEntry> List()
    {
        var directory = EnsureDirectory();
        var entries = new List<CustomSplashStyleEntry>();
        foreach (var path in Directory.EnumerateFiles(directory, "*.json"))
        {
            try
            {
                var json = File.ReadAllText(path);
                if (!CustomSplashStyleSerializer.TryDeserialize(json, out var style, out _) ||
                    style == null)
                {
                    continue;
                }

                entries.Add(new CustomSplashStyleEntry
                {
                    FileName = Path.GetFileName(path),
                    Style = style
                });
            }
            catch (Exception)
            {
                // 单个文件读取失败不影响其它样式
            }
        }

        return entries.OrderBy(e => e.DisplayName, StringComparer.CurrentCulture).ToList();
    }

    /// <summary>按文件名读取样式。</summary>
    public static CustomSplashStyle? Load(string? fileName)
    {
        var path = ResolvePath(fileName);
        if (path == null || !File.Exists(path))
        {
            return null;
        }

        try
        {
            return CustomSplashStyleSerializer.TryDeserialize(File.ReadAllText(path), out var style, out _)
                ? style
                : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>把样式保存到样式目录，返回最终使用的文件名。</summary>
    public static bool TrySave(CustomSplashStyle style, string? fileName, out string? savedFileName,
        out string? error)
    {
        savedFileName = null;
        error = null;

        var normalized = NormalizeFileName(fileName, style.Name);
        if (normalized == null)
        {
            error = "样式文件名无效。";
            return false;
        }

        var validation = CustomSplashStyleSerializer.Validate(style);
        if (validation != null)
        {
            error = validation;
            return false;
        }

        try
        {
            var path = Path.Combine(EnsureDirectory(), normalized);
            File.WriteAllText(path, CustomSplashStyleSerializer.Serialize(style));
            savedFileName = normalized;
            return true;
        }
        catch (Exception exception)
        {
            error = exception.Message;
            return false;
        }
    }

    /// <summary>
    /// 从外部文件导入样式，复制到样式目录。文件名冲突时自动追加序号。
    /// </summary>
    public static bool TryImport(string sourcePath, out string? savedFileName, out string? error)
    {
        savedFileName = null;
        error = null;

        try
        {
            if (!File.Exists(sourcePath))
            {
                error = "文件不存在。";
                return false;
            }

            if (new FileInfo(sourcePath).Length > CustomSplashStyleSerializer.MaxFileBytes)
            {
                error = "样式文件过大。";
                return false;
            }

            if (!CustomSplashStyleSerializer.TryDeserialize(File.ReadAllText(sourcePath), out var style,
                    out var parseError) || style == null)
            {
                error = parseError ?? "样式文件无效。";
                return false;
            }

            var preferred = NormalizeFileName(Path.GetFileNameWithoutExtension(sourcePath), style.Name)
                            ?? "custom-splash.json";
            var fileName = MakeUniqueFileName(preferred);
            var target = Path.Combine(EnsureDirectory(), fileName);
            File.WriteAllText(target, CustomSplashStyleSerializer.Serialize(style));
            savedFileName = fileName;
            return true;
        }
        catch (Exception exception)
        {
            error = exception.Message;
            return false;
        }
    }

    /// <summary>把样式导出到指定路径。</summary>
    public static bool TryExport(CustomSplashStyle style, string targetPath, out string? error)
    {
        error = null;
        try
        {
            File.WriteAllText(targetPath, CustomSplashStyleSerializer.Serialize(style));
            return true;
        }
        catch (Exception exception)
        {
            error = exception.Message;
            return false;
        }
    }

    /// <summary>删除样式目录中的指定样式文件。</summary>
    public static bool TryDelete(string? fileName, out string? error)
    {
        error = null;
        var path = ResolvePath(fileName);
        if (path == null)
        {
            error = "样式文件名无效。";
            return false;
        }

        try
        {
            if (!File.Exists(path))
            {
                error = "样式文件不存在。";
                return false;
            }

            File.Delete(path);
            return true;
        }
        catch (Exception exception)
        {
            error = exception.Message;
            return false;
        }
    }

    /// <summary>把文件名解析为样式目录内的完整路径；非法文件名返回 null。</summary>
    public static string? ResolvePath(string? fileName)
    {
        var normalized = NormalizeFileName(fileName, null);
        return normalized == null ? null : Path.Combine(RootDirectory, normalized);
    }

    /// <summary>
    /// 归一化样式文件名：去掉目录部分与非法字符，补上 .json 后缀。
    /// </summary>
    public static string? NormalizeFileName(string? fileName, string? fallbackName)
    {
        var candidate = fileName;
        if (string.IsNullOrWhiteSpace(candidate))
        {
            candidate = fallbackName;
        }

        if (string.IsNullOrWhiteSpace(candidate))
        {
            return null;
        }

        // 只保留最后一段，避免 ../ 之类的目录穿越
        candidate = Path.GetFileName(candidate).Trim();
        var invalid = Path.GetInvalidFileNameChars();
        var chars = candidate.Where(c => !invalid.Contains(c)).ToArray();
        candidate = new string(chars).Trim(' ', '.');

        if (string.IsNullOrWhiteSpace(candidate))
        {
            return null;
        }

        if (candidate.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            candidate = candidate[..^5];
        }

        candidate = candidate.Trim(' ', '.');
        if (string.IsNullOrWhiteSpace(candidate))
        {
            return null;
        }

        return candidate + ".json";
    }

    /// <summary>生成不与现有文件冲突的文件名。</summary>
    public static string MakeUniqueFileName(string fileName)
    {
        var directory = EnsureDirectory();
        var stem = Path.GetFileNameWithoutExtension(fileName);
        var candidate = fileName;
        var index = 2;
        while (File.Exists(Path.Combine(directory, candidate)))
        {
            candidate = $"{stem}-{index}.json";
            index++;
        }

        return candidate;
    }

    /// <summary>内置示例样式，用于“导出模板”和首次进入自定义样式的预览。</summary>
    public static CustomSplashStyle CreateSample() => new()
    {
        Id = "sample",
        Name = "示例样式",
        Width = 960,
        Height = 540,
        BackgroundColor = "#FF1E1E1E",
        Elements =
        [
            new CustomSplashElement
            {
                Kind = CustomSplashElement.KindShape,
                X = 0,
                Y = 0,
                Width = 960,
                Height = 8,
                Foreground = "#FF4CC2FF",
                Layer = 0
            },
            new CustomSplashElement
            {
                Kind = CustomSplashElement.KindText,
                X = 80,
                Y = 120,
                Width = 800,
                Height = 96,
                Text = "ClassIsland",
                FontSize = 64,
                FontWeight = "Bold",
                Foreground = "#FFFFFFFF",
                Layer = 1
            },
            new CustomSplashElement
            {
                Kind = CustomSplashElement.KindText,
                X = 80,
                Y = 224,
                Width = 800,
                Height = 40,
                Text = "{SplashStatus}",
                FontSize = 22,
                Foreground = "#FFB0B0B0",
                Layer = 2
            },
            new CustomSplashElement
            {
                Kind = CustomSplashElement.KindProgress,
                X = 80,
                Y = 460,
                Width = 800,
                Height = 8,
                Foreground = "#FF4CC2FF",
                TrackColor = "#33FFFFFF",
                CornerRadius = 4,
                Layer = 3
            }
        ]
    };

    /// <summary>新建样式的初始内容：深色画布、标题、状态文字与进度条。</summary>
    public static CustomSplashStyle CreateBlank(string name) => new()
    {
        Id = Guid.NewGuid().ToString("N"),
        Name = name,
        Width = 960,
        Height = 540,
        BackgroundColor = "#FF202020",
        Elements =
        [
            new CustomSplashElement
            {
                Kind = CustomSplashElement.KindText,
                X = 80,
                Y = 180,
                Width = 800,
                Height = 88,
                Text = "ClassIsland",
                FontSize = 56,
                FontWeight = "Bold",
                Foreground = "#FFFFFFFF"
            },
            new CustomSplashElement
            {
                Kind = CustomSplashElement.KindText,
                X = 80,
                Y = 280,
                Width = 800,
                Height = 36,
                Text = "{SplashStatus}",
                FontSize = 20,
                Foreground = "#FFB0B0B0"
            },
            new CustomSplashElement
            {
                Kind = CustomSplashElement.KindProgress,
                X = 80,
                Y = 452,
                Width = 800,
                Height = 8,
                Foreground = "#FF4CC2FF",
                TrackColor = "#33FFFFFF",
                CornerRadius = 4
            }
        ]
    };

    /// <summary>
    /// 新建一个样式并写入样式目录，文件名冲突时自动加序号。
    /// </summary>
    public static bool TryCreateStyle(string baseName, out CustomSplashStyle? style,
        out string? fileName, out string? error)
    {
        style = null;
        fileName = null;
        error = null;

        for (var index = 1; index <= 100; index++)
        {
            var name = index == 1 ? baseName : $"{baseName}-{index}";
            var candidate = NormalizeFileName(name, null);
            if (candidate == null)
            {
                error = "样式名称无效。";
                return false;
            }

            var path = Path.Combine(GetDirectory(), candidate);
            if (File.Exists(path))
            {
                continue;
            }

            var created = CreateBlank(name);
            if (!TrySave(created, candidate, out var saved, out error) || saved == null)
            {
                return false;
            }

            style = created;
            fileName = saved;
            return true;
        }

        error = "同名样式过多。";
        return false;
    }

    /// <summary>
    /// 把图片复制到样式目录的 Images 子目录，返回样式内使用的相对路径。
    /// </summary>
    public static bool TryImportImage(string sourcePath, out string? relativePath, out string? error)
    {
        relativePath = null;
        error = null;

        try
        {
            if (!File.Exists(sourcePath))
            {
                error = "图片文件不存在。";
                return false;
            }

            var imagesDirectory = Path.Combine(GetDirectory(), "Images");
            Directory.CreateDirectory(imagesDirectory);

            var sourceName = Path.GetFileName(sourcePath);
            var stem = Path.GetFileNameWithoutExtension(sourceName);
            var extension = Path.GetExtension(sourceName);
            var candidate = sourceName;
            var index = 2;
            while (File.Exists(Path.Combine(imagesDirectory, candidate)))
            {
                candidate = $"{stem}-{index}{extension}";
                index++;
            }

            File.Copy(sourcePath, Path.Combine(imagesDirectory, candidate));
            relativePath = "Images/" + candidate;
            return true;
        }
        catch (Exception exception)
        {
            error = exception.Message;
            return false;
        }
    }

    private static string EnsureDirectory()
    {
        Directory.CreateDirectory(RootDirectory);
        return RootDirectory;
    }
}
