using System.IO.Compression;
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
        if (Path.GetExtension(sourcePath).Equals(".zip", StringComparison.OrdinalIgnoreCase))
        {
            return TryImportPackage(sourcePath, out savedFileName, out error);
        }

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

    /// <summary>把样式导出到指定路径；<c>.zip</c> 会连同引用的本地资源一起打包。</summary>
    public static bool TryExport(CustomSplashStyle style, string targetPath, out string? error)
    {
        if (Path.GetExtension(targetPath).Equals(".zip", StringComparison.OrdinalIgnoreCase))
        {
            return TryExportPackage(style, targetPath, out error);
        }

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

    /// <summary>
    /// 把样式及其引用的本地图片/视频打包成 ZIP：<c>style.json</c> 中引用改写为包内的
    /// <c>assets/…</c>，导入时会再解压回样式目录。
    /// </summary>
    public static bool TryExportPackage(CustomSplashStyle style, string targetPath, out string? error)
    {
        error = null;
        try
        {
            var clone = CustomSplashStyleSerializer.TryDeserialize(
                CustomSplashStyleSerializer.Serialize(style), out var parsed, out var parseError)
                ? parsed
                : null;
            if (clone == null)
            {
                error = parseError ?? "样式文件无效。";
                return false;
            }

            var mapping = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var references = new List<string>();
            if (!string.IsNullOrWhiteSpace(clone.BackgroundImage))
            {
                references.Add(clone.BackgroundImage!);
            }

            references.AddRange(clone.Images);
            references.AddRange(clone.Elements
                .Where(e => e.Kind == CustomSplashElement.KindImage &&
                            !string.IsNullOrWhiteSpace(e.ImageKey))
                .Select(e => e.ImageKey));

            using var zip = ZipFile.Open(targetPath, ZipArchiveMode.Create);
            foreach (var reference in references.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (mapping.ContainsKey(reference))
                {
                    continue;
                }

                var local = ResolveLocalAsset(reference);
                if (local == null)
                {
                    continue;
                }

                var entryName = MakeUniqueEntryName(Path.GetFileName(local), used);
                zip.CreateEntryFromFile(local, "assets/" + entryName, CompressionLevel.Optimal);
                mapping[reference] = "assets/" + entryName;
            }

            RewriteReferences(clone, reference =>
                mapping.TryGetValue(reference, out var mapped) ? mapped : reference);

            var entry = zip.CreateEntry("style.json", CompressionLevel.Optimal);
            using var writer = new StreamWriter(entry.Open());
            writer.Write(CustomSplashStyleSerializer.Serialize(clone));
            return true;
        }
        catch (Exception exception)
        {
            error = exception.Message;
            return false;
        }
    }

    /// <summary>导入 ZIP 样式包：解压资源到样式目录并改写引用。</summary>
    public static bool TryImportPackage(string sourcePath, out string? savedFileName, out string? error)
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

            using var zip = ZipFile.OpenRead(sourcePath);
            var styleEntry = zip.GetEntry("style.json");
            if (styleEntry == null)
            {
                error = "压缩包中缺少 style.json。";
                return false;
            }

            string json;
            using (var reader = new StreamReader(styleEntry.Open()))
            {
                json = reader.ReadToEnd();
            }

            if (json.Length > CustomSplashStyleSerializer.MaxFileBytes)
            {
                error = "样式文件过大。";
                return false;
            }

            if (!CustomSplashStyleSerializer.TryDeserialize(json, out var style, out var parseError) ||
                style == null)
            {
                error = parseError ?? "样式文件无效。";
                return false;
            }

            var preferred = NormalizeFileName(Path.GetFileNameWithoutExtension(sourcePath), style.Name)
                            ?? "custom-splash.json";
            var fileName = MakeUniqueFileName(preferred);
            var stem = Path.GetFileNameWithoutExtension(fileName);
            var assetFolderName = stem + "-assets";
            var assetFolder = Path.Combine(EnsureDirectory(), assetFolderName);
            Directory.CreateDirectory(assetFolder);

            var used = new HashSet<string>(
                Directory.EnumerateFiles(assetFolder).Select(Path.GetFileName)!,
                StringComparer.OrdinalIgnoreCase);
            var mapping = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in zip.Entries)
            {
                var normalized = entry.FullName.Replace('\\', '/');
                if (!normalized.StartsWith("assets/", StringComparison.OrdinalIgnoreCase) ||
                    string.IsNullOrEmpty(entry.Name))
                {
                    continue;
                }

                var name = MakeUniqueEntryName(entry.Name, used);
                entry.ExtractToFile(Path.Combine(assetFolder, name), overwrite: true);
                mapping[normalized] = assetFolderName + "/" + name;
            }

            RewriteReferences(style, reference =>
                mapping.TryGetValue(reference, out var mapped) ? mapped : reference);

            foreach (var element in style.Elements
                         .Where(e => e.Kind == CustomSplashElement.KindImage))
            {
                if (!string.IsNullOrWhiteSpace(element.ImageKey) &&
                    !style.Images.Contains(element.ImageKey, StringComparer.Ordinal))
                {
                    style.Images.Add(element.ImageKey);
                }
            }

            var validation = CustomSplashStyleSerializer.Validate(style);
            if (validation != null)
            {
                error = validation;
                return false;
            }

            File.WriteAllText(Path.Combine(EnsureDirectory(), fileName),
                CustomSplashStyleSerializer.Serialize(style));
            savedFileName = fileName;
            return true;
        }
        catch (Exception exception)
        {
            error = exception.Message;
            return false;
        }
    }

    /// <summary>把样式中的图片引用按给定映射改写。</summary>
    private static void RewriteReferences(CustomSplashStyle style, Func<string, string> map)
    {
        if (!string.IsNullOrWhiteSpace(style.BackgroundImage))
        {
            style.BackgroundImage = map(style.BackgroundImage);
        }

        for (var index = 0; index < style.Images.Count; index++)
        {
            style.Images[index] = map(style.Images[index]);
        }

        foreach (var element in style.Elements)
        {
            if (!string.IsNullOrWhiteSpace(element.ImageKey))
            {
                element.ImageKey = map(element.ImageKey);
            }
        }
    }

    /// <summary>把图片引用解析为本地文件路径；网络地址与不存在的文件返回 null。</summary>
    private static string? ResolveLocalAsset(string? reference)
    {
        if (string.IsNullOrWhiteSpace(reference) || RemoteImageProvider.IsRemote(reference))
        {
            return null;
        }

        var path = Path.IsPathRooted(reference)
            ? reference
            : Path.Combine(GetDirectory(), reference);
        return File.Exists(path) ? path : null;
    }

    private static string MakeUniqueEntryName(string fileName, HashSet<string> used)
    {
        // 只取最后一段并剔除非法字符，避免压缩包中的目录穿越
        var name = Path.GetFileName(fileName);
        if (!string.IsNullOrWhiteSpace(name))
        {
            var invalid = Path.GetInvalidFileNameChars();
            name = new string(name.Where(c => !invalid.Contains(c)).ToArray()).Trim();
        }

        if (string.IsNullOrWhiteSpace(name) || name is "." or "..")
        {
            name = "asset";
        }

        var stem = Path.GetFileNameWithoutExtension(name);
        var extension = Path.GetExtension(name);
        var candidate = name;
        var index = 2;
        while (!used.Add(candidate))
        {
            candidate = $"{stem}-{index}{extension}";
            index++;
        }

        return candidate;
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
    /// 导入图片时只记录原文件路径，不再复制到样式目录，避免占用额外空间；
    /// 导出样式包时再把这些文件收进 ZIP。
    /// </summary>
    public static bool TryImportImage(string sourcePath, out string? reference, out string? error)
    {
        reference = null;
        error = null;

        try
        {
            if (!File.Exists(sourcePath))
            {
                error = "图片文件不存在。";
                return false;
            }

            reference = Path.GetFullPath(sourcePath);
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
