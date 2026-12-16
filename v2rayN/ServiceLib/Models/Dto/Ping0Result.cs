using System.Globalization;

namespace ServiceLib.Models.Dto;

public enum Ping0Stage
{
    Empty, Loading, Ready, Offline, Skipped, Cancelled, Verify, Throttled, Timeout, Unavailable, Mismatch
}

/// <summary>One immutable snapshot, so a row never mixes fields from different exits.</summary>
public sealed record Ping0Result(
    Ping0Stage Stage = Ping0Stage.Empty,
    string Address = "",
    string Location = "",
    string IpType = "",
    int? Risk = null,
    string Shared = "")
{
    public static readonly Ping0Result Empty = new();
    public static readonly Ping0Result Loading = new(Ping0Stage.Loading);

    public string Status => Stage switch
    {
        Ping0Stage.Loading => ResUI.Ping0Loading,
        Ping0Stage.Offline => ResUI.Ping0Offline,
        Ping0Stage.Skipped => ResUI.SpeedtestingSkip,
        Ping0Stage.Cancelled => ResUI.Ping0Cancelled,
        Ping0Stage.Verify => ResUI.Ping0Verify,
        Ping0Stage.Throttled => ResUI.Ping0Limited,
        Ping0Stage.Timeout => ResUI.Ping0Timeout,
        Ping0Stage.Mismatch => ResUI.Ping0Mismatch,
        Ping0Stage.Unavailable => ResUI.Ping0Failed,
        _ => ""
    };

    private string Missing => Stage == Ping0Stage.Empty ? "" : "—";
    public string LocationText => Location.Length > 0 ? Location : Status.Length > 0 ? Status : Missing;
    public string TypeText => IpType.Length > 0 ? IpType : Location.Length > 0 && Status.Length > 0 ? Status : Missing;
    public string RiskText => Risk.HasValue ? $"{Risk.Value}%" : Missing;
    public string SharedText => Shared.Length > 0 ? Shared : Missing;
    public int? SharedOrder => int.TryParse(Shared.Split(['–', '-', '+'])[0],
        NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;

    public string? ToolTip => Stage == Ping0Stage.Empty ? null :
        string.Join(Environment.NewLine, new[]
        {
            "Ping0" + (Address.Length > 0 ? "  ·  " + Address : ""),
            Location,
            IpType.Length > 0 ? $"{ResUI.Ping0Type}  {IpType}" : "",
            Risk.HasValue ? $"{ResUI.Ping0Risk}  {RiskText}" : "",
            Shared.Length > 0 ? $"{ResUI.Ping0Shared}  {Shared}" : "",
            Status,
            Stage == Ping0Stage.Verify ? ResUI.Ping0VerifyTip : "",
            Stage == Ping0Stage.Ready && (Shared.Length == 0 || !Risk.HasValue || IpType.Length == 0)
                ? ResUI.Ping0Missing : ""
        }.Where(s => !string.IsNullOrEmpty(s)));

    public static List<ProfileItemModel> Sort(IEnumerable<ProfileItemModel> items, EServerColName column, bool ascending)
    {
        static List<ProfileItemModel> By<T>(IEnumerable<ProfileItemModel> rows,
            Func<ProfileItemModel, T> key, bool asc)
        {
            var present = rows.OrderBy(r => key(r) is null);
            return (asc ? present.ThenBy(key) : present.ThenByDescending(key)).ThenBy(r => r.Sort).ToList();
        }

        return column switch
        {
            EServerColName.Ping0Location => By(items, t => t.Ping0.Location.Length == 0 ? null : t.Ping0.Location, ascending),
            EServerColName.Ping0Type => By(items, t => t.Ping0.IpType.Length == 0 ? null : t.Ping0.IpType, ascending),
            EServerColName.Ping0Risk => By(items, t => t.Ping0.Risk, ascending),
            EServerColName.Ping0Shared => By(items, t => t.Ping0.SharedOrder, ascending),
            _ => items.ToList()
        };
    }
}
