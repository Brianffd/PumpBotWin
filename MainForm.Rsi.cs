namespace PumpBot;

/// <summary>
/// RSI 설정 칸. 디자이너 파일은 건드리지 않고 코드로 만들어 [설정] 탭에 넣습니다.
/// Tag 에 BotConfig 속성 이름을 적어 두어서 저장·불러오기는 자동으로 됩니다.
/// </summary>
public partial class MainForm
{
    private readonly List<(CheckBox Use, Control[] Inputs)> _rsiRows = new();

    private void InitRsiPanel()
    {
        var table = new TableLayoutPanel { AutoSize = true, ColumnCount = 4, Dock = DockStyle.Fill, Padding = new Padding(8) };

        CheckBox Check(string tag, string text)
        {
            var c = new CheckBox { Tag = tag, Text = text, AutoSize = true, Margin = new Padding(3, 6, 12, 3) };
            c.CheckedChanged += (_, _) => ApplyRsiEnabled();
            return c;
        }
        NumericUpDown Num(string tag, decimal min, decimal max) =>
            new() { Tag = tag, Minimum = min, Maximum = max, Value = min, Width = 90 };
        Label Text(string text) => new() { Text = text, AutoSize = true, Anchor = AnchorStyles.Left };

        void Row(Control first, params Control[] rest)
        {
            int row = table.RowCount++;
            table.Controls.Add(first, 0, row);
            for (int i = 0; i < rest.Length; i++) table.Controls.Add(rest[i], i + 1, row);
        }
        table.RowCount = 0;

        var buy = Check("UseRsiBuy", "RSI 매수 범위 사용");
        var min = Num("RsiBuyMin", 0, 100);
        var max = Num("RsiBuyMax", 0, 100);
        Row(buy, min, Text("이상 ~"), max);

        var rebound = Check("UseRsiRebound", "과매도 반등 매수 (상승 돌파 대신)");
        var low = Num("RsiOversold", 1, 99);
        Row(rebound, low);

        var sell = Check("UseRsiSell", "RSI 매도 사용");
        var high = Num("RsiSellLevel", 1, 100);
        Row(sell, high, Text("아래로 꺾이면"));

        Row(Text("RSI 기간 (봉 개수)"), Num("RsiPeriod", 2, 50));
        Row(Text("봉 길이 (초)"), Num("RsiCandleSeconds", 1, 60));

        _rsiRows.Add((buy, new Control[] { min, max }));
        _rsiRows.Add((rebound, new Control[] { low }));
        _rsiRows.Add((sell, new Control[] { high }));

        var group = new GroupBox { Text = "RSI 조건 (상승 돌파 방식)", AutoSize = true, MinimumSize = new Size(600, 0) };
        group.Controls.Add(table);
        flowSettings.Controls.Add(group);
        flowSettings.Controls.SetChildIndex(group, Math.Min(3, flowSettings.Controls.Count - 1));
    }

    private void InitRebuyPanel()
    {
        var table = new TableLayoutPanel { AutoSize = true, ColumnCount = 3, RowCount = 4, Dock = DockStyle.Fill, Padding = new Padding(8) };
        CheckBox Check(string tag, string text)
        {
            var c = new CheckBox { Tag = tag, Text = text, AutoSize = true, Margin = new Padding(3, 6, 12, 3) };
            c.CheckedChanged += (_, _) => ApplyRsiEnabled();
            return c;
        }
        var loss = Check("BlockLossRebuy", "손실 난 코인 재매수 금지");
        var win = Check("BlockWinRebuy", "수익 난 코인 재매수 금지");
        var below = Check("RebuyWinBelow", "수익 코인: 진입가보다 아래면 재매수");
        var pct = new NumericUpDown { Tag = "RebuyWinBelowPct", Minimum = 0, Maximum = 90, DecimalPlaces = 1, Width = 90 };
        var wait = new NumericUpDown { Tag = "RebuyWaitSeconds", Minimum = 30, Maximum = 86400, Width = 90 };

        table.Controls.Add(loss, 0, 0);
        table.Controls.Add(win, 0, 1);
        table.Controls.Add(below, 0, 2);
        table.Controls.Add(pct, 1, 2);
        table.Controls.Add(new Label { Text = "% 아래", AutoSize = true, Anchor = AnchorStyles.Left }, 2, 2);
        table.Controls.Add(new Label { Text = "재매수 대기 시간 (초)", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 3);
        table.Controls.Add(wait, 1, 3);
        _rsiRows.Add((below, new Control[] { pct, wait }));

        var group = new GroupBox { Text = "재매수 조건", AutoSize = true, MinimumSize = new Size(600, 0) };
        group.Controls.Add(table);
        flowSettings.Controls.Add(group);
        flowSettings.Controls.SetChildIndex(group, Math.Min(4, flowSettings.Controls.Count - 1));
    }

    /// <summary>체크를 끈 조건의 입력 칸은 회색으로</summary>
    private void ApplyRsiEnabled()
    {
        foreach (var (use, inputs) in _rsiRows)
            foreach (var c in inputs) c.Enabled = !_running && use.Checked;
    }
}
