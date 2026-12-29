using System.Globalization;
using System.Text.Json;

namespace PumpBot;

/// <summary>SOL 시총을 pump.fun 처럼 달러(K·M)로도 표시. SOL 시세는 Coinbase 공개 API 에서 1분마다 조회</summary>
public partial class MainForm
{
    private double _solUsd;                                     // 0 = 아직 모름 (달러 표시 생략)
    private readonly HttpClient _priceHttp = new() { Timeout = TimeSpan.FromSeconds(10) };
    private readonly System.Windows.Forms.Timer _priceTimer = new() { Interval = 60_000 };
    private readonly ToolTip _usdTip = new();
    private readonly Label _usdSummary = new() { AutoSize = true, Margin = new Padding(6), MaximumSize = new Size(900, 0) };

    // 시총(SOL)을 입력하는 설정 칸
    private static readonly (string Prop, string Name)[] McapInputs =
    {
        ("MinEntryMarketCapSol", "최소 진입"), ("MaxEntryMarketCapSol", "최대 진입"),
        ("ExistMinMcapSol", "기존 토큰 최소"), ("ExistMaxMcapSol", "기존 토큰 최대"),
        ("EntryMcapAtLeast", "이 값 이상만 매수"), ("Tier1Mcap", "금액 구간1"), ("Tier2Mcap", "금액 구간2"),
        ("CopyMaxMcapSol", "따라매수 상한")
    };

    private void InitUsdDisplay()
    {
        flowSettings.Controls.Add(_usdSummary);
        flowSettings.Controls.SetChildIndex(_usdSummary, 0);

        foreach (var (prop, _) in McapInputs)
        {
            if (!_nuds.TryGetValue(prop, out var input)) continue;
            input.ValueChanged += (_, _) =>
            {
                UpdateUsdSummary();
                // 직접 바꾸는 중이면 칸 옆에 바로 환산값을 띄움
                if (_ready && !_loading && input.ContainsFocus && _solUsd > 0)
                    _usdTip.Show($"{input.Value:0.#} SOL ≈ {Usd((double)input.Value)}", input, input.Width + 4, 0, 2500);
            };
        }

        foreach (var column in new[] { lvPosColEntryMcap, lvPosColMcap, lvTokColMcap, lvClosedColEntryMcap, lvClosedColExitMcap })
            column.Width = Math.Max(column.Width, 130);
        lvTokColMcap.Text = "시총(SOL · $)";

        _priceTimer.Tick += async (_, _) => await RefreshSolPriceAsync();
        _priceTimer.Start();
        _ = RefreshSolPriceAsync();
        UpdateUsdSummary();
    }

    private async Task RefreshSolPriceAsync()
    {
        try
        {
            using var doc = JsonDocument.Parse(await _priceHttp.GetStringAsync("https://api.coinbase.com/v2/prices/SOL-USD/spot"));
            _solUsd = double.Parse(doc.RootElement.GetProperty("data").GetProperty("amount").GetString()!, CultureInfo.InvariantCulture);
        }
        catch { return; }          // 조회에 실패하면 화면에는 직전 시세를 그대로 사용
        _bot?.SetSolPrice(_solUsd);
        if (!IsDisposed) UpdateUsdSummary();
    }

    private string Usd(double sol)
    {
        double v = sol * _solUsd;
        var ci = CultureInfo.InvariantCulture;
        return v >= 1_000_000 ? "$" + (v / 1_000_000).ToString("0.00", ci) + "M"
             : v >= 1_000 ? "$" + (v / 1_000).ToString("0.0", ci) + "K"
             : "$" + v.ToString("0", ci);
    }

    /// <summary>목록에 쓰는 시총 글자</summary>
    private string McapText(double sol) => _solUsd > 0 && sol > 0 ? $"{sol:0.0} · {Usd(sol)}" : sol.ToString("0.0");

    private void UpdateUsdSummary()
    {
        if (_solUsd <= 0) { _usdSummary.Text = "SOL 시세를 조회하는 중이거나 조회에 실패했습니다 (달러 환산 생략)"; return; }
        var parts = McapInputs.Where(x => _nuds.TryGetValue(x.Prop, out var n) && n.Value > 0)
            .Select(x => $"{x.Name} {_nuds[x.Prop].Value:0.#} SOL ≈ {Usd((double)_nuds[x.Prop].Value)}");
        _usdSummary.Text = $"SOL 시세 ${_solUsd.ToString("0.00", CultureInfo.InvariantCulture)}  |  설정 시총: " + string.Join("  ·  ", parts);
    }
}
