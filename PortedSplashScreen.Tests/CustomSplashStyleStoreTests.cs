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
}
