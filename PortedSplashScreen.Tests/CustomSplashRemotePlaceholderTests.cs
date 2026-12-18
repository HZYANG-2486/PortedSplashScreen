using PortedSplashScreen.Models;
using PortedSplashScreen.Services;

namespace PortedSplashScreen.Tests;

public sealed class CustomSplashRemotePlaceholderTests
{
    [Fact]
    public void FindTokens_FindsHitokotoAndJsonOnlyInTextElements()
    {
        var style = new CustomSplashStyle
        {
            Elements =
            [
                new CustomSplashElement
                {
                    Kind = CustomSplashElement.KindText,
                    Text = "你好 {hitokoto} {json:https://example.com/api|data.text} {SplashStatus}"
                },
                new CustomSplashElement
                {
                    Kind = CustomSplashElement.KindImage,
                    Text = "{hitokoto}"
                }
            ]
        };

        var tokens = CustomSplashRemotePlaceholderResolver.FindTokens(style);

        Assert.Contains("hitokoto", tokens);
        Assert.Contains("json:https://example.com/api|data.text", tokens);
        Assert.DoesNotContain("SplashStatus", tokens);
        Assert.Equal(2, tokens.Count);
    }

    [Theory]
    [InlineData("""{"data":{"text":"abc"}}""", "data.text", "abc")]
    [InlineData("""{"data":[{"text":"first"},{"text":"second"}]}""", "data[1].text", "second")]
    [InlineData("""{"count":42}""", "count", "42")]
    [InlineData("""{"ok":true}""", "ok", "true")]
    public void ParseJsonPath_ReadsNestedValues(string json, string path, string expected)
    {
        Assert.Equal(expected, CustomSplashRemotePlaceholderResolver.ParseJsonPath(json, path));
    }

    [Fact]
    public void ParseJsonPath_EmptyPathReturnsWholeDocument()
    {
        const string json = """{"a":1}""";
        Assert.Equal(json, CustomSplashRemotePlaceholderResolver.ParseJsonPath(json, ""));
    }

    [Theory]
    [InlineData("""{"data":{}}""", "data.text")]
    [InlineData("""{"data":[]}""", "data[0]")]
    [InlineData("""{"data":[1]}""", "data[2]")]
    [InlineData("""{"data":1}""", "data[0]")]
    public void ParseJsonPath_ThrowsForMissingPath(string json, string path)
    {
        Assert.ThrowsAny<Exception>(() =>
            CustomSplashRemotePlaceholderResolver.ParseJsonPath(json, path));
    }
}
