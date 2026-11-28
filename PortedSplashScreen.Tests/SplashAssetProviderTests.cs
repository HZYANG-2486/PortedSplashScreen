using PortedSplashScreen.Services;

namespace PortedSplashScreen.Tests;

public class SplashAssetProviderTests
{
    [Fact]
    public void DownloadSources_IncludeOfficialAndMirrors()
    {
        var sources = SplashAssetProvider.DownloadSources;

        Assert.True(sources.Count >= 6);
        Assert.Contains(sources, s => s.Contains("raw.githubusercontent.com", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(sources, s => s.Contains("jsdelivr", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(sources, s => s.Contains("gitmirror", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(sources, s => s.Contains("ghproxy", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void DownloadSources_AreDistinctHttpsAssetUrls()
    {
        var sources = SplashAssetProvider.DownloadSources;

        Assert.Equal(sources.Count, sources.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        foreach (var source in sources)
        {
            Assert.StartsWith("https://", source, StringComparison.Ordinal);
            Assert.EndsWith("Assets/", source, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("AndroidStudio/Griseo.webp")]
    [InlineData("AdobePhotoshop/Foremist.webp")]
    public void DownloadSources_ProduceAbsoluteUrls(string relativePath)
    {
        foreach (var source in SplashAssetProvider.DownloadSources)
        {
            Assert.True(Uri.TryCreate(source + relativePath, UriKind.Absolute, out var uri));
            Assert.Equal(Uri.UriSchemeHttps, uri!.Scheme);
        }
    }
}
