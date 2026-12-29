using System.Globalization;

namespace PumpBot;

/// <summary>지정가 매수·매도 기록 (plan_trades.csv). 봇이 꺼져 있어도, 다시 켜도 볼 수 있음</summary>
public sealed partial class Bot
{
    public sealed record PlanTrade(string Time, string Mode, string Side, string Name, string Mint,
                                   double Mcap, double Sol, double? Pnl, double? Pct, string Reason);

    public static string PlanTradeFile => Path.Combine(Path.GetDirectoryName(CsvPath) ?? "", "plan_trades.csv");

    private void RecordPlanTrade(string side, string name, string mint, double mcap, double sol, double? pnl, string reason)
    {
        var ci = CultureInfo.InvariantCulture;
        try
        {
            string line = string.Join(",", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", ci), _live == null ? "모의" : "실거래", side,
                name.Replace(',', ' ').Replace('\n', ' '), mint, mcap.ToString("0.0###", ci), sol.ToString("0.######", ci),
                pnl?.ToString("0.000000", ci) ?? "", pnl is { } x && sol > 0 ? (x / sol * 100).ToString("0.0", ci) : "", reason);
            if (!File.Exists(PlanTradeFile))
                File.AppendAllText(PlanTradeFile, "시각,모드,구분,이름,토큰주소,시총SOL,금액SOL,손익SOL,수익률%,사유" + Environment.NewLine);
            File.AppendAllText(PlanTradeFile, line + Environment.NewLine);
        }
        catch (Exception ex) { Log("[지정가] 매매 기록 저장 실패: " + ex.Message); }
    }

    /// <summary>최근 기록부터 돌려줌</summary>
    public static List<PlanTrade> LoadPlanTrades(int max = 500)
    {
        var list = new List<PlanTrade>();
        if (!File.Exists(PlanTradeFile)) return list;
        var ci = CultureInfo.InvariantCulture;
        double? Num(string s) => double.TryParse(s, NumberStyles.Float, ci, out var v) ? v : null;
        foreach (var line in File.ReadLines(PlanTradeFile).Skip(1).Reverse().Take(max))
        {
            var c = line.Split(',');
            if (c.Length >= 10) list.Add(new PlanTrade(c[0], c[1], c[2], c[3], c[4], Num(c[5]) ?? 0, Num(c[6]) ?? 0, Num(c[7]), Num(c[8]), c[9]));
        }
        return list;
    }

    /// <summary>지금 보유 중인 지정가 코인</summary>
    public List<(string Name, string Mint, double Sol, double Entry, double Now, bool Active, double Peak, bool BrokeOut)> PlanHoldings()
    {
        lock (_lock)
            return _pos.Values.Where(p => p.Plan)
                .Select(p => (p.Symbol, p.Mint, p.SolIn, p.EntryMcap, p.PeakMcap > 0 ? p.PeakMcap : p.EntryMcap, _plans.ContainsKey(p.Mint), Math.Max(p.PeakSinceBuy, p.EntryMcap), p.BrokeOut)).ToList();
    }
}
