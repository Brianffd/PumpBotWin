namespace PumpBot;

/// <summary>
/// 지정 토큰 주문 입력 창 (코드로 만든 작은 대화상자).
///  - Kind.Buy : 수동 매수 (금액, 자동 익절/손절 여부)
///  - Kind.Dip : 하락 시 매수 예약 (하락률, 기준, 금액, 자동 익절/손절 여부)
/// </summary>
public sealed class OrderForm : Form
{
    public enum Kind { Buy, Dip }

    private readonly NumericUpDown _nudSol = new() { DecimalPlaces = 4, Increment = 0.01m, Minimum = 0.0001m, Maximum = 1000m, Width = 140 };
    private readonly NumericUpDown _nudDrop = new() { DecimalPlaces = 1, Increment = 1m, Minimum = 0.1m, Maximum = 99m, Width = 140 };
    private readonly ComboBox _cmbRef = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
    private readonly CheckBox _chkTpSl = new() { AutoSize = true };

    public double Sol => (double)_nudSol.Value;
    public double DropPct => (double)_nudDrop.Value;
    public bool FromPeak => _cmbRef.SelectedIndex == 0;
    public bool TpSl => _chkTpSl.Checked;

    public OrderForm(Kind kind, string symbol, double mcap, double defaultSol, double defaultDropPct, bool live)
    {
        Text = kind == Kind.Buy ? "수동 매수" : "하락 시 매수 예약";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        ShowInTaskbar = false;

        _nudSol.Value = Math.Clamp((decimal)defaultSol, _nudSol.Minimum, _nudSol.Maximum);
        _nudDrop.Value = Math.Clamp((decimal)defaultDropPct, _nudDrop.Minimum, _nudDrop.Maximum);
        _cmbRef.Items.AddRange(new object[] { "고점 대비 하락 (예약 이후 최고 시총 기준)", "지금 시총 대비 하락" });
        _cmbRef.SelectedIndex = 0;
        _chkTpSl.Text = "체결 후 익절/손절 자동 적용 (설정 탭의 익절·손절 % 사용)";
        _chkTpSl.Checked = kind == Kind.Dip;

        var grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Top, Padding = new Padding(12, 12, 12, 4) };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var head = new Label
        {
            AutoSize = true, MaximumSize = new Size(460, 0), Margin = new Padding(3, 0, 3, 10),
            Text = $"{symbol}   현재 시총 {(mcap > 0 ? mcap.ToString("0.0") + " SOL" : "(시세 수신 전)")}\n" +
                   (live ? "※ 실거래 모드: 실제 돈이 오갑니다." : "※ 모의매매 모드: 가상 거래입니다.")
        };
        grid.Controls.Add(head, 0, 0); grid.SetColumnSpan(head, 2);

        int row = 1;
        void Row(string label, Control c)
        {
            grid.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 12, 6) }, 0, row);
            grid.Controls.Add(c, 1, row);
            row++;
        }
        if (kind == Kind.Dip) { Row("하락률 (%)", _nudDrop); Row("기준", _cmbRef); }
        Row("매수 금액 (SOL)", _nudSol);
        grid.Controls.Add(_chkTpSl, 0, row); grid.SetColumnSpan(_chkTpSl, 2); row++;

        var note = new Label
        {
            AutoSize = true, MaximumSize = new Size(460, 0), ForeColor = Color.DimGray, Margin = new Padding(3, 8, 3, 0),
            Text = kind == Kind.Dip
                ? "조건이 맞으면 1회만 매수하고 예약은 사라집니다. 급락 토큰은 계속 떨어지거나 휴지조각이 될 수 있습니다 (칼날 잡기 위험)."
                : "체크하지 않으면 직접 [수동 매도] 하거나 [전부 청산] 할 때까지 보유합니다 (시간초과 자동 청산 없음)."
        };
        grid.Controls.Add(note, 0, row); grid.SetColumnSpan(note, 2);

        var ok = new Button { Text = kind == Kind.Buy ? "매수" : "예약", DialogResult = DialogResult.OK, AutoSize = true, Padding = new Padding(10, 2, 10, 2) };
        var cancel = new Button { Text = "취소", DialogResult = DialogResult.Cancel, AutoSize = true, Padding = new Padding(10, 2, 10, 2) };
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(8) };
        buttons.Controls.Add(cancel); buttons.Controls.Add(ok);

        Controls.Add(grid);
        Controls.Add(buttons);
        AcceptButton = ok; CancelButton = cancel;
        ClientSize = new Size(520, kind == Kind.Dip ? 350 : 300);
    }
}
