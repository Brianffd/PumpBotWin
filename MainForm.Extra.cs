namespace PumpBot;

/// <summary>추가 조건 설정 칸 ([설정] 탭). Tag 로 BotConfig 와 자동 연결</summary>
public partial class MainForm
{
    private void InitExtraPanel()
    {
        var table = new TableLayoutPanel { AutoSize = true, ColumnCount = 3, Dock = DockStyle.Fill, Padding = new Padding(8) };
        int row = 0;

        CheckBox Check(string tag, string text)
        {
            var c = new CheckBox { Tag = tag, Text = text, AutoSize = true, Margin = new Padding(3, 6, 12, 3) };
            c.CheckedChanged += (_, _) => ApplyRsiEnabled();
            return c;
        }
        NumericUpDown Num(string tag, decimal min, decimal max, int decimals = 0) =>
            new() { Tag = tag, Minimum = min, Maximum = max, Value = min, DecimalPlaces = decimals, Width = 100 };
        Label Text(string text) => new() { Text = text, AutoSize = true, Anchor = AnchorStyles.Left };
        void Row(Control first, Control? input = null, string unit = "")
        {
            table.Controls.Add(first, 0, row);
            if (input != null) table.Controls.Add(input, 1, row);
            if (unit.Length > 0) table.Controls.Add(Text(unit), 2, row);
            if (input != null && first is CheckBox use) _rsiRows.Add((use, new[] { input }));
            row++;
        }

        Row(Check("UseStaleSell", "보유 중 가격 정체 시 매도"), Num("StaleSellSeconds", 5, 3600), "초");
        Row(Check("UseStaleRemove", "감시 중 가격 정체 시 제외"), Num("StaleRemoveSeconds", 5, 3600), "초");
        Row(Text("변동 없음으로 보는 폭"), Num("StaleChangePct", 0, 20, 1), "% 이하");
        Row(Check("UseMinEntryMcap", "진입 시총이 이 값 이상만 매수"), Num("EntryMcapAtLeast", 0, 100000, 1), "SOL");
        Row(Check("UseTargetReturn", "목표 수익률 도달 시 정지"), Num("TargetReturnPct", 0.1m, 10000, 1), "%");
        Row(Text("수익률 기준 자금 (0 = 자동)"), Num("BaseCapitalSol", 0, 10000, 3), "SOL");
        Row(Check("AutoWatchWinners", "수익 코인을 감시에 자동 등록"));
        Row(Text("같은 코인 최대 매수 횟수"), Num("BreakoutMaxEntries", 1, 100), "회");
        Row(Check("SoundOnBuy", "매수 알림음"));
        Row(Check("SoundOnSell", "매도 알림음 (수익·손실 음이 다름)"));
        Row(Check("OpenChartOnBuy", "매수 시 pump.fun 차트창 자동 열기"));
        var tier = Check("UseTierBuy", "시총이 높으면 매수 금액 변경");
        Row(tier);
        var tierInputs = new List<Control>();
        for (int n = 1; n <= 2; n++)
        {
            var at = Num($"Tier{n}Mcap", 0, 100000, 1);
            var sol = Num($"Tier{n}BuySol", 0.001m, 100, 3);
            var line = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            line.Controls.AddRange(new Control[] { Text("시총"), at, Text("SOL 이상 →"), sol, Text("SOL 매수") });
            table.Controls.Add(line, 0, row);
            table.SetColumnSpan(line, 3);
            tierInputs.Add(at); tierInputs.Add(sol);
            row++;
        }
        _rsiRows.Add((tier, tierInputs.ToArray()));
        Row(Check("LiveBreakout", "실거래에도 상승 돌파 사용 (실제 돈이 나갑니다)"));
        Row(Check("ExcludeMayhem", "메이햄 코인 제외"));
        var usd = Check("UseUsdRange", "진입 시총을 달러(K·M)로 지정");
        Row(usd);
        var usdMin = new TextBox { Tag = "UsdMinMcap", Width = 80, PlaceholderText = "10K" };
        var usdMax = new TextBox { Tag = "UsdMaxMcap", Width = 80, PlaceholderText = "1M" };
        var range = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
        range.Controls.AddRange(new Control[] { Text("최소"), usdMin, Text("~ 최대"), usdMax, Text("(빈 칸 = 제한 없음)") });
        table.Controls.Add(range, 0, row);
        table.SetColumnSpan(range, 3);
        _rsiRows.Add((usd, new Control[] { usdMin, usdMax }));
        row++;
        Row(Text("상승을 기다리는 감시 시간"), Num("BreakoutWindowSeconds", 30, 86400), "초");
        var ride = Check("UseRideSell", "상승 지켜보다가 줄어들 때 매도");
        Row(ride);
        var rideInputs = new List<Control>();
        void RideRow(string text, Control input, string unit)
        {
            Row(Text(text), input, unit);
            rideInputs.Add(input);
        }
        RideRow("  지켜보기 시작 (매수가 대비 상승)", Num("RideStartPct", 0, 500, 1), "%");
        RideRow("  가격 하락 (고점 대비)", Num("RidePriceDropPct", 1, 90, 1), "%");
        RideRow("  보유자 감소 (최대치 대비)", Num("RideHolderDrop", 1, 1000), "명");
        RideRow("  급락 시 바로 매도 (고점 대비)", Num("RideMaxDropPct", 1, 95, 1), "%");
        var either = Check("RideSellEither", "  가격·보유자 중 하나만 줄어도 매도");
        Row(either);
        rideInputs.Add(either);
        _rsiRows.Add((ride, rideInputs.ToArray()));
        var floor = Check("UseProfitFloor", "수익이 줄어들면 매도 (수익 지키기)");
        Row(floor);
        var arm = Num("ProfitArmPct", 0, 1000, 1);
        var keep = Num("ProfitFloorPct", -50, 1000, 1);
        Row(Text("  수익률이 여기까지 오른 뒤"), arm, "%");
        Row(Text("  이 값보다 작아지면 매도"), keep, "%");
        _rsiRows.Add((floor, new Control[] { arm, keep }));
        Row(Check("UseDupNameBlock", "같은 이름 코인이 2개 이상이면 제외 (블랙리스트)"));
        Row(Check("OpenChartInEdge", "pump.fun 을 MS Edge 로 열기"));
        var top = Check("UseTopHolderFilter", "상위 10지갑 쏠림 코인 제외");
        var topPct = Num("MaxTop10Pct", 1, 100, 1);
        Row(top, topPct, "% 초과");
        Row(Check("UseDevSellFilter", "개발자가 판 코인 제외"));
        Row(Check("UseDevSellExit", "보유 중 개발자 매도 시 팔기"));
        Row(Text("  개발자 매도로 보는 감소율"), Num("DevSoldPctLimit", 1, 100, 1), "% 이상");
        Row(Check("UseRealtime", "실시간 가격 구독 (WebSocket)"));
        var below = Check("DropBelowMin", "최소 진입 시총 미만은 감시에서 제외");
        Row(below, Num("DropBelowMinSeconds", 0, 86400), "초 기다린 뒤");
        Row(Check("UseDevZeroOnly", "개발자 보유 0% 인 코인만 매수"));
        var age = Check("UseAgeHold", "생성 후 시간 + 가격 유지 시 매수");
        Row(age);
        var ageSec = Num("MinAgeSeconds", 0, 86400);
        var holdSec = Num("HoldSeconds", 5, 3600);
        var holdRange = Num("HoldRangePct", 0.5m, 100, 1);
        Row(Text("  생성 후 지난 시간"), ageSec, "초 이상");
        Row(Text("  가격을 유지한 시간"), holdSec, "초 동안");
        Row(Text("  유지로 보는 변동 폭"), holdRange, "% 이내");
        _rsiRows.Add((age, new Control[] { ageSec, holdSec, holdRange }));
        table.RowCount = row;

        var group = new GroupBox { Text = "추가 조건", AutoSize = true, MinimumSize = new Size(600, 0) };
        group.Controls.Add(table);
        flowSettings.Controls.Add(group);
        flowSettings.Controls.SetChildIndex(group, Math.Min(3, flowSettings.Controls.Count - 1));
    }
}
