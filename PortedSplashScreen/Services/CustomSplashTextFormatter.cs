using System.Text;

namespace PortedSplashScreen.Services;

/// <summary>
/// 自定义样式文本中的占位符替换，例如 <c>{SplashStatus}</c>。
/// </summary>
public static class CustomSplashTextFormatter
{
    /// <summary>
    /// 用给定值替换文本中的 <c>{名称}</c> 占位符。
    /// 未提供值的占位符会原样保留，方便在设计器中看出来。
    /// </summary>
    public static string ReplacePlaceholders(string? text, IReadOnlyDictionary<string, string?>? values)
    {
        if (string.IsNullOrEmpty(text))
        {
            return "";
        }

        if (values == null || values.Count == 0)
        {
            return text;
        }

        var builder = new StringBuilder(text.Length);
        var index = 0;
        while (index < text.Length)
        {
            var start = text.IndexOf('{', index);
            if (start < 0)
            {
                builder.Append(text, index, text.Length - index);
                break;
            }

            var end = text.IndexOf('}', start + 1);
            if (end < 0)
            {
                builder.Append(text, index, text.Length - index);
                break;
            }

            builder.Append(text, index, start - index);
            var key = text.Substring(start + 1, end - start - 1);
            if (TryGetValue(values, key, out var value))
            {
                builder.Append(value);
            }
            else
            {
                builder.Append(text, start, end - start + 1);
            }

            index = end + 1;
        }

        return builder.ToString();
    }

    private static bool TryGetValue(IReadOnlyDictionary<string, string?> values, string key, out string? value)
    {
        if (values.TryGetValue(key, out value))
        {
            value ??= "";
            return true;
        }

        foreach (var pair in values)
        {
            if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                value = pair.Value ?? "";
                return true;
            }
        }

        value = null;
        return false;
    }
}
