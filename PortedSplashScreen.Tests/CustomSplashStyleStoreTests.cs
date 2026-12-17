using System.IO.Compression;
using PortedSplashScreen.Models;
using PortedSplashScreen.Services;

namespace PortedSplashScreen.Tests;

public sealed class CustomSplashStyleStoreTests : IDisposable
{
    private readonly string _root;

    public CustomSplashStyleStoreTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "ported-splash-tests-" + Guid.NewGuid().ToString("N"));
        CustomSplashStyleStore.RootDirectory = _root;
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, true);
            }
        }
        catch (Exception)
        {
            // 清理失败不影响测试结果
        }
    }

    [Theory]
    [InlineData("../../evil", "evil.json")]
    [InlineData("a/b/c", "c.json")]
    [InlineData("My Style", "My Style.json")]
    [InlineData("style.JSON", "style.json")]
    public void NormalizeFileName_RemovesDirectoriesAndFixesExtension(string input, string expected)
    {
        Assert.Equal(expected, CustomSplashStyleStore.NormalizeFileName(input, null));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void NormalizeFileName_RejectsEmpty(string? input)
    {
        Assert.Null(CustomSplashStyleStore.NormalizeFileName(input, null));
    }

    [Fact]
    public void NormalizeFileName_FallsBackToStyleName()
    {
        Assert.Equal("回退名称.json", CustomSplashStyleStore.NormalizeFileName(null, "回退名称"));
    }

    [Fact]
    public void SaveThenLoad_RoundTrips()
    {
        var style = CustomSplashStyleStore.CreateSample();
        style.Name = "往返测试";

        Assert.True(CustomSplashStyleStore.TrySave(style, "roundtrip.json", out var fileName, out var error),
            error);
        Assert.Equal("roundtrip.json", fileName);

        var loaded = CustomSplashStyleStore.Load(fileName);
        Assert.NotNull(loaded);
        Assert.Equal("往返测试", loaded!.Name);
        Assert.Equal(style.Elements.Count, loaded.Elements.Count);
    }

    [Fact]
    public void List_SkipsBrokenFiles()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(Path.Combine(_root, "broken.json"), "{ not json");
        Assert.True(CustomSplashStyleStore.TrySave(
            CustomSplashStyleStore.CreateSample(), "good.json", out _, out _));

        var entries = CustomSplashStyleStore.List();

        Assert.Single(entries);
        Assert.Equal("good.json", entries[0].FileName);
    }

    [Fact]
    public void Import_UniquifiesExistingName()
    {
        Directory.CreateDirectory(_root);
        Assert.True(CustomSplashStyleStore.TrySave(
            CustomSplashStyleStore.CreateSample(), "imported.json", out _, out _));

        var source = Path.Combine(_root, "imported.json");
        Assert.True(CustomSplashStyleStore.TryImport(source, out var fileName, out var error), error);
        Assert.Equal("imported-2.json", fileName);
        Assert.True(File.Exists(Path.Combine(_root, "imported-2.json")));
    }

    [Fact]
    public void Import_RejectsInvalidJson()
    {
        Directory.CreateDirectory(_root);
        var source = Path.Combine(_root, "invalid.json");
        File.WriteAllText(source, "{ \"schemaVersion\": 99 }");

        Assert.False(CustomSplashStyleStore.TryImport(source, out _, out var error));
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public void CreateSample_PassesValidation()
    {
        Assert.Null(CustomSplashStyleSerializer.Validate(CustomSplashStyleStore.CreateSample()));
    }

    [Fact]
    public void ResolvePath_TraversalStaysInsideRoot()
    {
        var path = CustomSplashStyleStore.ResolvePath("../../outside.json");

        Assert.NotNull(path);
        Assert.Equal(Path.Combine(_root, "outside.json"), path);
    }

    [Fact]
    public void TryCreateStyle_UniquifiesName()
    {
        Assert.True(CustomSplashStyleStore.TryCreateStyle("新样式", out var first, out var firstFile,
            out var error), error);
        Assert.True(CustomSplashStyleStore.TryCreateStyle("新样式", out var second, out var secondFile,
            out error), error);

        Assert.Equal("新样式.json", firstFile);
        Assert.Equal("新样式-2.json", secondFile);
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.NotEqual(first!.Id, second!.Id);
        Assert.True(File.Exists(Path.Combine(_root, firstFile!)));
        Assert.True(File.Exists(Path.Combine(_root, secondFile!)));
    }

    [Fact]
    public void TryImportImage_ReferencesOriginalPathWithoutCopying()
    {
        var source = Path.Combine(_root, "源图.png");
        Directory.CreateDirectory(_root);
        File.WriteAllBytes(source, [1, 2, 3]);

        Assert.True(CustomSplashStyleStore.TryImportImage(source, out var reference, out var error), error);

        Assert.Equal(Path.GetFullPath(source), reference);
        Assert.False(Directory.Exists(Path.Combine(_root, "Images")));
        Assert.True(File.Exists(source));
    }

    [Fact]
    public void ExportPackage_ThenImport_RestoresAssetAndRewritesReference()
    {
        Directory.CreateDirectory(_root);
        var imagePath = Path.Combine(_root, "pic.png");
        File.WriteAllBytes(imagePath, [1, 2, 3]);

        var style = CustomSplashStyleStore.CreateBlank("打包测试");
        style.Elements.Add(new CustomSplashElement
        {
            Kind = CustomSplashElement.KindImage,
            Width = 32,
            Height = 32,
            ImageKey = imagePath
        });
        style.Images.Add(imagePath);

        var package = Path.Combine(Path.GetTempPath(),
            "ported-splash-package-" + Guid.NewGuid().ToString("N") + ".zip");
        try
        {
            Assert.True(CustomSplashStyleStore.TryExport(style, package, out var error), error);
            Assert.True(CustomSplashStyleStore.TryImport(package, out var fileName, out error), error);
            Assert.NotNull(fileName);

            var imported = CustomSplashStyleStore.Load(fileName);
            Assert.NotNull(imported);
            var image = Assert.Single(imported!.Elements,
                e => e.Kind == CustomSplashElement.KindImage);
            Assert.False(Path.IsPathRooted(image.ImageKey));
            Assert.True(File.Exists(Path.Combine(_root, image.ImageKey)));
            Assert.Contains(image.ImageKey, imported.Images);
        }
        finally
        {
            if (File.Exists(package))
            {
                File.Delete(package);
            }
        }
    }

    [Fact]
    public void ExportPackage_IncludesMaskFeatureAsset()
    {
        Directory.CreateDirectory(_root);
        var maskPath = Path.Combine(_root, "mask.png");
        File.WriteAllBytes(maskPath, [4, 5, 6]);

        var style = CustomSplashStyleStore.CreateBlank("蒙版打包");
        style.Images.Add(maskPath);
        style.Elements.Add(new CustomSplashElement
        {
            Kind = CustomSplashElement.KindText,
            Features =
            [
                new ElementFeature
                {
                    Kind = CustomSplashFeatureKinds.Mask,
                    Mode = "Image",
                    ImageKey = maskPath
                }
            ]
        });

        var package = Path.Combine(Path.GetTempPath(),
            "ported-splash-package-" + Guid.NewGuid().ToString("N") + ".zip");
        try
        {
            Assert.True(CustomSplashStyleStore.TryExport(style, package, out var error), error);
            using var archive = ZipFile.OpenRead(package);
            Assert.Contains(archive.Entries,
                entry => entry.FullName.StartsWith("assets/", StringComparison.Ordinal) &&
                         entry.Name == "mask.png");

            var jsonEntry = archive.GetEntry("style.json");
            Assert.NotNull(jsonEntry);
            using var reader = new StreamReader(jsonEntry!.Open());
            Assert.Contains("assets/mask.png", reader.ReadToEnd());
        }
        finally
        {
            if (File.Exists(package))
            {
                File.Delete(package);
            }
        }
    }

    [Fact]
    public void ExportJson_WritesPlainStyleFile()
    {
        Directory.CreateDirectory(_root);
        var style = CustomSplashStyleStore.CreateBlank("JSON 导出");
        var target = Path.Combine(_root, "exported.json");

        Assert.True(CustomSplashStyleStore.TryExport(style, target, out var error), error);
        Assert.True(File.Exists(target));
        Assert.Contains("\"name\"", File.ReadAllText(target));
    }

    [Fact]
    public void Validate_RejectsInvalidCornerRadius()
    {
        var style = CustomSplashStyleStore.CreateBlank("圆角");
        style.CornerRadius = 2000;

        Assert.NotNull(CustomSplashStyleSerializer.Validate(style));
    }

    [Fact]
    public void Validate_AcceptsMaskElement()
    {
        var style = CustomSplashStyleStore.CreateBlank("蒙版");
        style.Elements.Add(new CustomSplashElement
        {
            Kind = CustomSplashElement.KindMask,
            Width = 100,
            Height = 100,
            MaskShape = "Radial"
        });

        Assert.Null(CustomSplashStyleSerializer.Validate(style));
    }

    [Fact]
    public void Serialize_RoundTripsImageMaskSettings()
    {
        var style = CustomSplashStyleStore.CreateBlank("图片蒙版");
        style.Images.Add("mask.png");
        style.Elements.Add(new CustomSplashElement
        {
            Kind = CustomSplashElement.KindMask,
            Width = 100,
            Height = 100,
            ImageKey = "mask.png",
            MaskInvert = true,
            MaskAnimate = true
        });

        var json = CustomSplashStyleSerializer.Serialize(style);
        Assert.True(CustomSplashStyleSerializer.TryDeserialize(json, out var restored, out var error), error);
        var mask = Assert.Single(restored!.Elements, e => e.Kind == CustomSplashElement.KindMask);
        Assert.Equal("mask.png", mask.ImageKey);
        Assert.True(mask.MaskInvert);
        Assert.True(mask.MaskAnimate);
    }

    [Fact]
    public void CreateBlank_ContainsTextAndProgressAndPassesValidation()
    {
        var style = CustomSplashStyleStore.CreateBlank("空白样式");

        Assert.Equal("空白样式", style.Name);
        Assert.Contains(style.Elements, e => e.Kind == CustomSplashElement.KindText);
        Assert.Contains(style.Elements, e => e.Kind == CustomSplashElement.KindProgress);
        Assert.Null(CustomSplashStyleSerializer.Validate(style));
    }

    [Fact]
    public void TryDelete_RemovesExistingFile()
    {
        Assert.True(CustomSplashStyleStore.TryCreateStyle("待删除", out _, out var fileName, out _));
        Assert.NotNull(fileName);
        var path = Path.Combine(_root, fileName!);
        Assert.True(File.Exists(path));

        Assert.True(CustomSplashStyleStore.TryDelete(fileName, out var error), error);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void TryDelete_MissingFileFails()
    {
        Directory.CreateDirectory(_root);

        Assert.False(CustomSplashStyleStore.TryDelete("missing.json", out var error));
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public void TryDelete_RejectsInvalidName()
    {
        Assert.False(CustomSplashStyleStore.TryDelete("   ", out _));
    }

    [Theory]
    [InlineData("a.gif", true)]
    [InlineData("a.GIF", true)]
    [InlineData("a.webp", true)]
    [InlineData("a.png", false)]
    [InlineData("a.mp4", false)]
    [InlineData(null, false)]
    public void IsAnimatedImageCandidate_DetectsGifAndWebp(string? path, bool expected)
    {
        Assert.Equal(expected, StyleMedia.IsAnimatedImageCandidate(path));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1000, true)]
    [InlineData(-0.01, false)]
    [InlineData(1000.01, false)]
    public void Validate_CornerRadiusBoundaries(double value, bool valid)
    {
        var style = CustomSplashStyleStore.CreateBlank("圆角边界");
        style.CornerRadius = value;

        Assert.Equal(valid, CustomSplashStyleSerializer.Validate(style) == null);
    }

    [Fact]
    public void Serialize_RoundTripsExtremeMaskAngle()
    {
        var style = CustomSplashStyleStore.CreateBlank("角度");
        style.Elements.Add(new CustomSplashElement
        {
            Kind = CustomSplashElement.KindMask,
            MaskAngle = -720.5
        });

        Assert.True(CustomSplashStyleSerializer.TryDeserialize(
            CustomSplashStyleSerializer.Serialize(style), out var restored, out var error), error);
        var mask = Assert.Single(restored!.Elements, e => e.Kind == CustomSplashElement.KindMask);
        Assert.Equal(-720.5, mask.MaskAngle);
    }

    [Fact]
    public void TryImportPackage_WithoutStyleJson_Fails()
    {
        Directory.CreateDirectory(_root);
        var package = Path.Combine(Path.GetTempPath(),
            "ported-splash-empty-" + Guid.NewGuid().ToString("N") + ".zip");
        try
        {
            using (var zip = ZipFile.Open(package, ZipArchiveMode.Create))
            {
                var entry = zip.CreateEntry("assets/pic.png");
                using var stream = entry.Open();
                stream.Write([1, 2, 3]);
            }

            Assert.False(CustomSplashStyleStore.TryImport(package, out var fileName, out var error));
            Assert.Null(fileName);
            Assert.Contains("style.json", error);
        }
        finally
        {
            if (File.Exists(package))
            {
                File.Delete(package);
            }
        }
    }

    [Fact]
    public void ExportPackage_WithMissingAsset_KeepsOriginalReference()
    {
        Directory.CreateDirectory(_root);
        var missing = Path.Combine(_root, "missing.png");
        var style = CustomSplashStyleStore.CreateBlank("缺图打包");
        style.Images.Add(missing);
        style.Elements.Add(new CustomSplashElement
        {
            Kind = CustomSplashElement.KindImage,
            Width = 50,
            Height = 50,
            ImageKey = missing
        });

        var package = Path.Combine(Path.GetTempPath(),
            "ported-splash-missing-" + Guid.NewGuid().ToString("N") + ".zip");
        try
        {
            Assert.True(CustomSplashStyleStore.TryExport(style, package, out var error), error);
            Assert.True(CustomSplashStyleStore.TryImport(package, out var fileName, out error), error);

            var imported = CustomSplashStyleStore.Load(fileName);
            var image = Assert.Single(imported!.Elements,
                e => e.Kind == CustomSplashElement.KindImage);
            Assert.Equal(missing, image.ImageKey);
        }
        finally
        {
            if (File.Exists(package))
            {
                File.Delete(package);
            }
        }
    }

    [Fact]
    public void TryImportPackage_SanitizesTraversalEntryNames()
    {
        Directory.CreateDirectory(_root);
        var style = CustomSplashStyleStore.CreateBlank("解压安全");
        style.Images.Add("assets/../evil.png");
        style.Elements.Add(new CustomSplashElement
        {
            Kind = CustomSplashElement.KindMask,
            Width = 10,
            Height = 10,
            ImageKey = "assets/../evil.png"
        });

        var package = Path.Combine(Path.GetTempPath(),
            "ported-splash-traversal-" + Guid.NewGuid().ToString("N") + ".zip");
        try
        {
            using (var zip = ZipFile.Open(package, ZipArchiveMode.Create))
            {
                var styleEntry = zip.CreateEntry("style.json");
                using (var writer = new StreamWriter(styleEntry.Open()))
                {
                    writer.Write(CustomSplashStyleSerializer.Serialize(style));
                }

                var assetEntry = zip.CreateEntry("assets/../evil.png");
                using var stream = assetEntry.Open();
                stream.Write([1, 2, 3]);
            }

            Assert.True(CustomSplashStyleStore.TryImport(package, out var fileName, out var error), error);
            Assert.NotNull(fileName);

            // 不允许解压到样式根目录之外
            Assert.False(File.Exists(Path.Combine(_root, "evil.png")));
            var stem = Path.GetFileNameWithoutExtension(fileName!);
            Assert.True(File.Exists(Path.Combine(_root, stem + "-assets", "evil.png")));

            var imported = CustomSplashStyleStore.Load(fileName);
            var mask = Assert.Single(imported!.Elements, e => e.Kind == CustomSplashElement.KindMask);
            Assert.Equal(stem + "-assets/evil.png", mask.ImageKey);
        }
        finally
        {
            if (File.Exists(package))
            {
                File.Delete(package);
            }
        }
    }

    [Fact]
    public void Resources_CollectReferencesAndSeparateUnused()
    {
        var style = new CustomSplashStyle
        {
            BackgroundImage = "style-assets/bg.png",
            Images = ["style-assets/bg.png", "style-assets/unused.png", "style-assets/feature.png"],
            Elements =
            [
                new CustomSplashElement
                {
                    Kind = CustomSplashElement.KindImage,
                    ImageKey = "style-assets/bg.png",
                    Features =
                    [
                        new ElementFeature
                        {
                            Kind = CustomSplashFeatureKinds.Mask,
                            ImageKey = "style-assets/feature.png"
                        }
                    ]
                }
            ]
        };

        var all = CustomSplashStyleStore.CollectReferences(style);
        Assert.Contains("style-assets/bg.png", all);
        Assert.Contains("style-assets/unused.png", all);
        Assert.Contains("style-assets/feature.png", all);

        var used = CustomSplashStyleStore.CollectUsedReferences(style);
        Assert.Contains("style-assets/bg.png", used);
        Assert.Contains("style-assets/feature.png", used);
        Assert.DoesNotContain("style-assets/unused.png", used);

        var unused = CustomSplashStyleStore.GetUnusedReferences(style);
        Assert.Equal(["style-assets/unused.png"], unused);
    }

    [Fact]
    public void Resources_RemoveReferenceClearsAllOccurrences()
    {
        var style = new CustomSplashStyle
        {
            BackgroundImage = "style-assets/shared.png",
            Images = ["style-assets/shared.png"],
            Elements =
            [
                new CustomSplashElement
                {
                    Kind = CustomSplashElement.KindImage,
                    ImageKey = "style-assets/shared.png",
                    Features =
                    [
                        new ElementFeature
                        {
                            Kind = CustomSplashFeatureKinds.Mask,
                            ImageKey = "style-assets/shared.png"
                        }
                    ]
                }
            ]
        };

        Assert.True(CustomSplashStyleStore.RemoveReference(style, "style-assets/shared.png"));
        Assert.Equal("", style.BackgroundImage);
        Assert.Empty(style.Images);
        Assert.Equal("", style.Elements[0].ImageKey);
        Assert.Equal("", style.Elements[0].Features[0].ImageKey);
    }

    [Fact]
    public void Resources_CleanupRemovesUnusedReferencesAndOrphanFiles()
    {
        const string fileName = "style.json";
        var assetDirectory = Path.Combine(_root, "style-assets");
        Directory.CreateDirectory(assetDirectory);
        var usedPath = Path.Combine(assetDirectory, "used.png");
        var featurePath = Path.Combine(assetDirectory, "feature.png");
        var orphanPath = Path.Combine(assetDirectory, "orphan.png");
        File.WriteAllText(usedPath, "used");
        File.WriteAllText(featurePath, "feature");
        File.WriteAllText(orphanPath, "orphan");

        var style = new CustomSplashStyle
        {
            Images = ["style-assets/used.png", "style-assets/feature.png", "style-assets/orphan.png"],
            Elements =
            [
                new CustomSplashElement
                {
                    Kind = CustomSplashElement.KindImage,
                    ImageKey = "style-assets/used.png",
                    Features =
                    [
                        new ElementFeature
                        {
                            Kind = CustomSplashFeatureKinds.Mask,
                            ImageKey = "style-assets/feature.png"
                        }
                    ]
                }
            ]
        };

        Assert.True(CustomSplashStyleStore.TryCleanupUnusedAssets(style, fileName,
            out var removed, out var deleted, out var error), error);
        Assert.Equal(1, removed);
        Assert.Equal(1, deleted);
        Assert.True(File.Exists(usedPath));
        Assert.True(File.Exists(featurePath));
        Assert.False(File.Exists(orphanPath));
        Assert.DoesNotContain("style-assets/orphan.png", style.Images);
    }

    [Fact]
    public void Resources_DeleteManagedAssetRejectsOutsidePath()
    {
        const string fileName = "style.json";
        Directory.CreateDirectory(_root);
        var outside = Path.Combine(_root, "outside.png");
        File.WriteAllText(outside, "outside");

        Assert.False(CustomSplashStyleStore.TryDeleteStyleAsset(fileName, outside, out var error));
        Assert.Contains("资源目录", error);
        Assert.True(File.Exists(outside));
    }
}
