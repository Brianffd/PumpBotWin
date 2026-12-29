namespace PumpBot;

/// <summary>지정가 매수·매도 창: 위는 보유 중, 아래는 매매 내역</summary>
public partial class MainForm
{
    private Form? _planHistoryForm;

    private void ShowPlanHistory()
    {
        if (_planHistoryForm is { IsDisposed: false }) { _planHistoryForm.Activate(); return; }

        var area = Screen.FromControl(this).WorkingArea;
        var form = _planHistoryForm = new Form
        {
            Text = "지정가 매수·매도", StartPosition = FormStartPosition.CenterParent,
            Size = new Size(Math.Min(1200, area.Width), Math.Min(700, area.Height))
        };

        static ListView MakeList(params (string Title, int Width)[] columns)
        {
            var list = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, GridLines = true };
            foreach (var (title, width) in columns) list.Columns.Add(title, width);
            return list;
        }
        var held = MakeList(("이름", 120), ("상태", 80), ("투입 SOL", 90), ("평균 매수 시총", 160), ("현재 시총", 160), ("매수 후 최고", 160), ("수익률(수수료 전)", 130), ("토큰 주소", 320));
        var done = MakeList(("시각", 140), ("모드", 60), ("구분", 50), ("이름", 100), ("시총", 160), ("금액 SOL", 80), ("손익 SOL", 90), ("수익률", 70), ("사유", 110), ("토큰 주소", 320));
        var summary = new Label { Dock = DockStyle.Top, AutoSize = false, Height = 30, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(6, 0, 0, 0) };

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal };
        void Section(Control panel, string title, ListView list)
        {
            panel.Controls.Add(list);
            panel.Controls.Add(new Label { Text = title, Dock = DockStyle.Top, Height = 22, TextAlign = ContentAlignment.MiddleLeft });
        }
        Section(split.Panel1, "보유 중", held);
        Section(split.Panel2, "매수·매도 내역 (최근 것부터)", done);
        form.Controls.Add(split);
        form.Controls.Add(summary);

        // 항목을 더블클릭하면 pump.fun 을 Edge 로
        foreach (var list in new[] { held, done })
            list.DoubleClick += (_, _) =>
            {
                if (list.SelectedItems.Count == 0 || list.SelectedItems[0].Tag is not string mint) return;
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("msedge.exe", "https://pump.fun/coin/" + mint) { UseShellExecute = true }); }
                catch (Exception ex) { MessageBox.Show(form, "Edge 를 열 수 없습니다: " + ex.Message, "지정가"); }
            };

        string heldKey = "", doneKey = "";
        void FillList(ListView list, ref string key, List<(string[] Cells, Color Color, string Mint)> rows)
        {
            string next = string.Join("|", rows.Select(r => string.Join(";", r.Cells)));
            if (next == key) return;                    // 바뀐 것이 없으면 다시 그리지 않음 (선택 유지)
            key = next;
            list.BeginUpdate();
            list.Items.Clear();
            foreach (var r in rows) list.Items.Add(new ListViewItem(r.Cells) { ForeColor = r.Color, Tag = r.Mint });
            list.EndUpdate();
        }
        static Color Tone(double v) => v > 0 ? Color.SeaGreen : v < 0 ? Color.Firebrick : SystemColors.WindowText;

        void Refresh()
        {
            var holdings = RunningBot?.PlanHoldings() ?? new();
            FillList(held, ref heldKey, holdings.Select(h =>
            {
                double pct = h.Entry > 0 ? (h.Now / h.Entry - 1) * 100 : 0;
                return (new[] { h.Name, h.Active ? (h.BrokeOut ? "돌파 보류" : "작동 중") : "정지", h.Sol.ToString("0.###"), McapText(h.Entry), McapText(h.Now), McapText(h.Peak), $"{pct:+0.0;-0.0;0.0}%", h.Mint }, Tone(pct), h.Mint);
            }).ToList());

            List<Bot.PlanTrade> trades;
            try { trades = Bot.LoadPlanTrades(); }
            catch (IOException) { return; }             // 저장 중이면 다음에 다시 읽음
            FillList(done, ref doneKey, trades.Select(t => (new[]
            {
                t.Time, t.Mode, t.Side, t.Name, McapText(t.Mcap), t.Sol.ToString("0.###"),
                t.Pnl?.ToString("+0.0000;-0.0000;0.0000") ?? "", t.Pct is { } p ? $"{p:+0.0;-0.0;0.0}%" : "", t.Reason, t.Mint
            }, Tone(t.Pnl ?? 0), t.Mint)).ToList());

            var sells = trades.Where(t => t.Side == "매도").ToList();
            string Total(string mode)
            {
                var x = sells.Where(t => t.Mode == mode).ToList();
                return x.Count == 0 ? "" : $"   {mode}: 매도 {x.Count}건 · 승 {x.Count(t => t.Pnl > 0)}건 · 손익 {x.Sum(t => t.Pnl ?? 0):+0.0000;-0.0000;0.0000} SOL";
            }
            summary.Text = $"보유 {holdings.Count}개 · 투입 {holdings.Sum(h => h.Sol):0.###} SOL{Total("모의")}{Total("실거래")}" + (sells.Any(t => t.Mode == "실거래") ? " (추정)" : "");
        }

        var timer = new System.Windows.Forms.Timer { Interval = 1000 };
        timer.Tick += (_, _) => Refresh();
        form.FormClosed += (_, _) => timer.Dispose();
        form.Shown += (_, _) => { split.SplitterDistance = Math.Max(120, split.Height / 3); Refresh(); };
        timer.Start();
        form.Show(this);
    }
}
