using System.Text;

namespace PortedSplashScreen.Services;

/// <summary>设计器中可插入的占位符。</summary>
public sealed record CustomSplashPlaceholder(string Token, string Description)
{
    public override string ToString() => $"{Token}  {Description}";
}

/// <summary>
/// 自定义样式文本中的占位符替换，例如 <c>{SplashStatus}</c>。
/// </summary>
public static class CustomSplashTextFormatter
{
    /// <summary>设计器“插入占位符”菜单中列出的常用占位符。</summary>
    public static readonly IReadOnlyList<CustomSplashPlaceholder> WellKnown =
    [
        new("{SplashStatus}", "当前启动状态"),
        new("{Progress}", "进度数值 0~100"),
        new("{ProgressPercent}", "带百分号的进度"),
        new("{Version}", "ClassIsland 版本"),
        new("{AppVersion}", "同 Version"),
        new("{CodeName}", "ClassIsland 代号"),
        new("{PluginVersion}", "插件版本"),
        new("{Time}", "当前时间 HH:mm:ss"),
        new("{TimeShort}", "当前时间 HH:mm"),
        new("{Date}", "当前日期 yyyy-MM-dd"),
        new("{DateTime}", "日期与时间"),
        new("{Year}", "年"),
        new("{Month}", "月"),
        new("{Day}", "日"),
        new("{Hour}", "时"),
        new("{Minute}", "分"),
        new("{Second}", "秒"),
        new("{DayOfWeek}", "星期"),
        new("{UserName}", "当前用户名"),
        new("{MachineName}", "计算机名"),
        new("{OS}", "操作系统"),
        new("{hitokoto}", "一言（自动获取并更新）"),
        new("{json:https://example.com/api|data.text}", "从 JSON 接口按路径取值")
    ];

    /// <summary>
    /// 向占位符字典补充时间、日期、系统与插件版本等通用值。
    /// 调用方负责提供 SplashStatus、Progress、Version 等业务值。
    /// </summary>
    public static void AddRuntimePlaceholders(IDictionary<string, string?> values, DateTime now)
    {
        values["Time"] = now.ToString("HH:mm:ss");
        values["TimeShort"] = now.ToString("HH:mm");
        values["Date"] = now.ToString("yyyy-MM-dd");
        values["DateTime"] = now.ToString("yyyy-MM-dd HH:mm:ss");
        values["Year"] = now.Year.ToString();
        values["Month"] = now.Month.ToString();
        values["Day"] = now.Day.ToString();
        values["Hour"] = now.Hour.ToString();
        values["Minute"] = now.Minute.ToString();
        values["Second"] = now.Second.ToString();
        values["DayOfWeek"] = now.DayOfWeek switch
        {
            DayOfWeek.Monday => "星期一",
            DayOfWeek.Tuesday => "星期二",
            DayOfWeek.Wednesday => "星期三",
            DayOfWeek.Thursday => "星期四",
            DayOfWeek.Friday => "星期五",
            DayOfWeek.Saturday => "星期六",
            _ => "星期日"
        };
        values["UserName"] = Environment.UserName;
        values["MachineName"] = Environment.MachineName;
        values["OS"] = System.Runtime.InteropServices.RuntimeInformation.OSDescription;
        values["PluginVersion"] =
            typeof(CustomSplashTextFormatter).Assembly.GetName().Version?.ToString() ?? "";

        if (values.TryGetValue("Version", out var version))
        {
            values["AppVersion"] = version;
        }

        if (values.TryGetValue("Progress", out var progress) &&
            int.TryParse(progress, out var percent))
        {
            values["ProgressPercent"] = $"{percent}%";
        }
    }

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
