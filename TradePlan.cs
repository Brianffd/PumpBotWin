using System.Globalization;
using System.Text.Json;

namespace PumpBot;

/// <summary>지정 코인 1개의 분할매수·전량매도 계획. 가격은 시총: "40" = 40 SOL, "10K"·"1.5M" = 달러</summary>
public sealed class TradePlan
{
    public bool Enabled { get; set; } = true;
    public string Mint { get; set; } = "";
    public string Name { get; set; } = "";
    public string Buys { get; set; } = "";       // 쉼표로 여러 단계. 예: 10K, 8K, 6K
    public double SolEach { get; set; } = 0.02;
    public string TargetPct { get; set; } = "";  // 평균 매수가보다 이 % 오르면 전량 매도
    public string StopPct { get; set; } = "";    // 평균 매수가보다 이 % 내리면 전량 매도. 비우면 손절 없음
    public string TrailPct { get; set; } = "";   // 최고 수익률에서 이 %p 낮아지면 전량 매도. 비우면 사용 안 함
    public bool HoldAbove { get; set; }          // 목표 수익률을 넘으면 팔지 않고, 최고점에서 TrailPct 만큼 내려오면 매도
    public int Filled { get; set; }              // 체결된 매수 단계 수

    public readonly record struct Price(double Value, bool Usd)
    {
        /// <summary>현재 시총(SOL)을 같은 단위로 바꿈. 달러인데 시세를 모르면 null</summary>
        public double? Current(double mcSol, double solUsd) => !Usd ? mcSol : solUsd > 0 ? mcSol * solUsd : null;
    }

    public static Price? Parse(string? text)
    {
        string s = (text ?? "").Trim().Replace("$", "").ToUpperInvariant();
        if (s.Length == 0) return null;
        bool usd = (text ?? "").Contains('$') || s[^1] is 'K' or 'M';
        double unit = s[^1] == 'K' ? 1_000 : s[^1] == 'M' ? 1_000_000 : 1;
        if (unit > 1) s = s[..^1];
        return double.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v) && v > 0
            ? new Price(v * unit, usd) : null;
    }

    /// <summary>매수 단계 (높은 가격부터)</summary>
    public List<Price> BuyLevels() =>
        Buys.Split(new[] { ',', '/' }, StringSplitOptions.RemoveEmptyEntries).Select(x => Parse(x)).Where(x => x != null)
            .Select(x => x!.Value).OrderByDescending(x => x.Value).ToList();

    /// <summary>문제가 없으면 null</summary>
    public string? Validate()
    {
        try { if (Base58.Decode(Mint.Trim()).Length != 32) return "토큰 주소가 올바르지 않습니다."; }
        catch { return "토큰 주소가 올바르지 않습니다."; }
        var buys = BuyLevels();
        if (buys.Count == 0 || buys.Count != Buys.Split(new[] { ',', '/' }, StringSplitOptions.RemoveEmptyEntries).Length)
            return "매수가를 확인하세요. 예: 10K, 8K, 6K (천 단위 쉼표는 쓰지 않습니다)";
        if (SolEach <= 0) return "회당 금액이 올바르지 않습니다.";
        if (buys.Any(b => b.Usd != buys[0].Usd)) return "매수가의 단위(SOL 또는 K/M)를 통일하세요.";
        if (Percent(TargetPct) is not { } target || target <= 0) return "목표 수익률(%)을 입력하세요. 예: 50";
        if (StopPct.Trim().Length > 0 && (Percent(StopPct) is not { } stop || stop <= 0 || stop >= 100)) return "손절 %는 0보다 크고 100보다 작아야 합니다.";
        if (TrailPct.Trim().Length > 0 && (Percent(TrailPct) is not { } trail || trail <= 0 || trail >= 100))
            return "고점 대비 하락 %는 0보다 크고 100보다 작아야 합니다.";
        if (!HoldAbove && Percent(TrailPct) is { } d && (1 + target / 100) * (1 - d / 100) <= 1)
            return "하락 %가 목표 수익에 비해 커서 작동하지 않습니다. 하락 %를 줄이거나 '돌파 시 매도 보류'를 켜세요.";
        if (HoldAbove && Percent(TrailPct) is null) return "'돌파 시 매도 보류'를 쓰려면 '고점 대비 하락 %'를 입력하세요.";
        return null;
    }

    public static double? Percent(string? text) =>
        double.TryParse((text ?? "").Trim().TrimEnd('%'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v) ? v : null;

    public static List<TradePlan> LoadAll(string path) =>
        File.Exists(path) ? JsonSerializer.Deserialize<List<TradePlan>>(File.ReadAllText(path)) ?? new() : new();

    public static void SaveAll(string path, List<TradePlan> plans) =>
        File.WriteAllText(path, JsonSerializer.Serialize(plans, new JsonSerializerOptions { WriteIndented = true }));
}
