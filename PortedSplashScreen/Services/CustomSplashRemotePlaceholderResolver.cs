using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using PortedSplashScreen.Models;

namespace PortedSplashScreen.Services;

/// <summary>
/// 解析并获取网络占位符：
/// <c>{hitokoto}</c> 获取一言；<c>{json:https://host/api|data.text}</c> 按 JSON 路径取值。
/// 只允许 http/https，带超时与数量限制，避免样式文件阻塞启动。
/// </summary>
public sealed class CustomSplashRemotePlaceholderResolver
{
    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(6)
    };

    private static readonly Regex TokenRegex = new(
        @"\{(json:[^}]+|hitokoto)\}",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private readonly Dictionary<string, string?> _values = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>当前已获取的占位符值，键为不带花括号的 token。</summary>
    public IReadOnlyDictionary<string, string?> Values => _values;

    /// <summary>收集样式中所有网络占位符 token。</summary>
    public static IReadOnlyList<string> FindTokens(CustomSplashStyle style)
    {
        var tokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var element in style.Elements)
        {
            if (!element.Kind.Equals(CustomSplashElement.KindText, StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrEmpty(element.Text))
            {
                continue;
            }

            foreach (Match match in TokenRegex.Matches(element.Text))
            {
                tokens.Add(match.Groups[1].Value);
            }
        }

        return tokens.ToList();
    }

    /// <summary>清空缓存，切换样式时调用。</summary>
    public void Clear() => _values.Clear();

    /// <summary>获取样式中全部网络占位符，最多 10 个。</summary>
    public async Task RefreshAsync(CustomSplashStyle style, CancellationToken cancellationToken = default)
    {
        foreach (var token in FindTokens(style).Take(10))
        {
            try
            {
                _values[token] = await ResolveTokenAsync(token, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                _values[token] = "获取超时";
            }
            catch (Exception)
            {
                _values[token] = "获取失败";
            }
        }
    }

    private static async Task<string> ResolveTokenAsync(string token, CancellationToken cancellationToken)
    {
        string url;
        string path;

        if (token.Equals("hitokoto", StringComparison.OrdinalIgnoreCase))
        {
            url = "https://v1.hitokoto.cn/";
            path = "hitokoto";
        }
        else
        {
            var body = token["json:".Length..];
            var separator = body.IndexOf('|');
            url = separator >= 0 ? body[..separator] : body;
            path = separator >= 0 ? body[(separator + 1)..] : "";
        }

        if (url.Length > 500 ||
            !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return "地址无效";
        }

        using var response = await Http.GetAsync(uri, cancellationToken);
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        return ParseJsonPath(json, path);
    }

    /// <summary>按 <c>data.text</c>、<c>data[0].text</c> 这样的路径读取 JSON 值。</summary>
    public static string ParseJsonPath(string json, string path)
    {
        using var document = JsonDocument.Parse(json);
        var current = document.RootElement;

        if (!string.IsNullOrWhiteSpace(path))
        {
            foreach (var rawSegment in path.Split('.', StringSplitOptions.RemoveEmptyEntries))
            {
                var segment = rawSegment;
                var bracket = segment.IndexOf('[');
                var property = bracket >= 0 ? segment[..bracket] : segment;
                if (property.Length > 0)
                {
                    if (current.ValueKind != JsonValueKind.Object ||
                        !current.TryGetProperty(property, out current))
                    {
                        throw new JsonException($"JSON 路径不存在：{property}");
                    }
                }

                while (bracket >= 0)
                {
                    var end = segment.IndexOf(']', bracket);
                    if (end < 0 ||
                        !int.TryParse(segment[(bracket + 1)..end], out var index) ||
                        current.ValueKind != JsonValueKind.Array ||
                        index < 0 ||
                        index >= current.GetArrayLength())
                    {
                        throw new JsonException($"JSON 数组索引无效：{segment}");
                    }

                    current = current[index];
                    bracket = segment.IndexOf('[', end);
                }
            }
        }

        return current.ValueKind switch
        {
            JsonValueKind.String => current.GetString() ?? "",
            JsonValueKind.Null or JsonValueKind.Undefined => "",
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => current.GetRawText()
        };
    }
}
