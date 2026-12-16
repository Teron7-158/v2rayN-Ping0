using System.Globalization;

namespace ServiceLib.Services;

/// <summary>Parses the documented /geo response and the visible text of Ping0's result card.</summary>
public static partial class Ping0Parser
{
    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"^(?:[（(]\s*(?:说明|help|about|details?)\s*[?？]?\s*[)）]\s*)+", RegexOptions.IgnoreCase)]
    private static partial Regex Explanation();

    [GeneratedRegex(@"^(?:IP\s*地址|IP\s*Address)\s*(?![（(]\s*数字)[：:]?\s*(.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex AddressLabel();

    [GeneratedRegex(@"^(?:IP\s*位置|IP\s*定位|IP\s*Location|Location)\s*[：:]?\s*(.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex LocationLabel();

    [GeneratedRegex(@"^(?:IP\s*类型|IP\s*Type)\s*[：:]?\s*(.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex TypeLabel();

    [GeneratedRegex(@"^(?:IP\s*)?(?:风控值|风控指数|Risk(?:\s*(?:Score|Level|Value))?|Fraud\s*Score)\s*[：:]?\s*(.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex RiskLabel();

    [GeneratedRegex(@"^(?:共享人数|共享用户数|Shared\s*(?:Users?|Count|People)|Sharing\s*Users?|User\s*Count)\s*[：:]?\s*(.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex SharedLabel();

    [GeneratedRegex(@"^(100|[0-9]{1,2})\s*(?:[%％]|/\s*100|$)")]
    private static partial Regex RiskValue();

    [GeneratedRegex(@"^([0-9]{1,8})\s*(?:(?:[-–—~～至－])\s*([0-9]{1,8})|(\+|＋|以上))?(?=\s|人|[（(]|$)")]
    private static partial Regex SharedValue();

    [GeneratedRegex(@"^(?:IDC\s*机房(?:宽带)?|家庭宽带|住宅(?:宽带)?|商业宽带|数据中心|机房|移动网络|Residential|Data\s*Center|Hosting|Mobile|Business|ISP|IDC)(?:\s*IP)?(?=\s|$|[（(])", RegexOptions.IgnoreCase)]
    private static partial Regex IpTypeValue();

    private static string Clean(string s) => Spaces().Replace(s.Replace("\u200b", "").Trim(), " ");

    private static string LocationOnly(string input)
    {
        var value = input.Split(["错误提交", "提交纠错", "Report error", " — ", " 动态IP"], StringSplitOptions.None)[0].Trim();
        return value.Length is > 0 and <= 160 && !value.Contains('<') && value is not ("ASN" or "—" or "-") ? value : "";
    }

    public static Ping0Result? ParseGeo(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 8192 || text.Contains('<')) return null;
        var rows = text.TrimStart('\uFEFF').Split('\n', StringSplitOptions.TrimEntries);
        if (rows.Length < 2 || !TryAddress(rows[0], out var ip)) return null;
        return new(Ping0Stage.Loading, ip, LocationOnly(Clean(rows[1])));
    }

    public static bool TryAddress(string s, out string ip)
    {
        ip = "";
        if (s.Length is < 2 or > 45 || !(s.Contains(':') || s.Count(c => c == '.') == 3)
            || s.Any(c => !(char.IsAsciiHexDigit(c) || c is '.' or ':'))
            || !IPAddress.TryParse(s, out var parsed)) return false;
        ip = parsed.IsIPv4MappedToIPv6 ? parsed.MapToIPv4().ToString() : parsed.ToString();
        return true;
    }

    public static Ping0Result ParsePage(string? visible, Ping0Result geo)
    {
        if (string.IsNullOrWhiteSpace(visible) || visible.Length > 16384)
            return geo with { Stage = Ping0Stage.Unavailable };

        var lines = visible.Split(['\n','\r','\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(Clean).Where(s => s.Length > 0).ToArray();
        string Field(Regex label)
        {
            for (var i = 0; i < lines.Length; i++)
            {
                var match = label.Match(lines[i]);
                if (!match.Success) continue;
                var value = Explanation().Replace(match.Groups[1].Value, "").Trim();
                for (var j = i + 1; value.Length == 0 && j < lines.Length && j <= i + 3; j++)
                    value = Explanation().Replace(lines[j], "").Trim();
                return value;
            }
            return "";
        }

        if (!TryAddress(Field(AddressLabel()).Split(' ')[0], out var address))
            return geo with { Stage = Ping0Stage.Unavailable };
        if (geo.Address.Length > 0 && geo.Address != address)
            return geo with { Stage = Ping0Stage.Mismatch };

        var typeText = Field(TypeLabel());
        var type = IpTypeValue().Match(typeText).Value;
        var riskText = RiskValue().Match(Field(RiskLabel()));
        int? risk = riskText.Success ? int.Parse(riskText.Groups[1].Value, CultureInfo.InvariantCulture) : null;
        var shared = SharedValue().Match(Field(SharedLabel()).Replace(",", "").Replace("，", ""));
        var users = "";
        if (shared.Success)
        {
            var low = int.Parse(shared.Groups[1].Value, CultureInfo.InvariantCulture);
            if (shared.Groups[2].Success)
            {
                var high = int.Parse(shared.Groups[2].Value, CultureInfo.InvariantCulture);
                if (high >= low) users = $"{low}–{high}";
            }
            else
            {
                users = low.ToString(CultureInfo.InvariantCulture) + (shared.Groups[3].Success ? "+" : "");
            }
        }

        var location = LocationOnly(Field(LocationLabel()));
        if (location.Length == 0) location = geo.Location;
        if (type.Length == 0 && !risk.HasValue && users.Length == 0)
            return new(Ping0Stage.Unavailable, address, location);
        return new(Ping0Stage.Ready, address, location, type, risk, users);
    }
}
