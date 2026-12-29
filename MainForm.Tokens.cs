using System.ComponentModel;

namespace PumpBot;

/// <summary>
/// 지정 토큰 기능 (MainForm 의 일부): 목록 우클릭 메뉴의 감시 고정 / 수동 매수·매도 / 하락 시 매수 예약,
/// 그리고 토큰을 클릭하면 pump.fun 페이지를 내장 창으로 보여주는 기능.
/// 메뉴·버튼·열 모양은 MainForm.Designer.cs (디자이너)에 있습니다.
/// </summary>
public sealed partial class MainForm
{
    private PumpViewerForm? _viewer;

    /// <summary>메뉴·버튼·열은 모두 MainForm.Designer.cs 에 있습니다. 여기서는 코드로만 가능한 연결만 합니다.</summary>
    private void InitTokenExtras()
    {
        FormClosed += (_, _) =>
        {
            if (_viewer is { IsDisposed: false } v) { v.AllowClose = true; v.Close(); }
        };
    }

    private void miPump_Click(object? sender, EventArgs e) => ShowPump(_ctxMint, null);

    private void miDipCancel_Click(object? sender, EventArgs e)
    {
        if (_bot != null && _ctxMint.Length > 0) _bot.CancelDip(_ctxMint);
    }

    private void UpdateTokenMenu(object? sender, CancelEventArgs e)
    {
        if (e.Cancel) return;
        bool running = _running && _bot != null;
        var info = running ? _bot!.GetTokenInfo(_ctxMint) : null;

        miPin.Text = info?.Pinned == true ? "지정 감시 해제" : "지정 감시 고정";
        miPin.Enabled = info != null;
        miBuy.Enabled = info != null && !info.HasPosition;
        miSell.Enabled = info?.HasPosition == true;
        miDip.Enabled = info != null;
        miDipCancel.Enabled = info?.HasDip == true;
    }

    // ── 클릭 → pump.fun ──
    private void lv_MouseClick(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || !_cfg.OpenOnClick || sender is not ListView lv) return;
        var item = lv.HitTest(e.Location).Item;
        if (item?.Tag is string mint && mint.Length > 0) ShowPump(mint, item.Text);
    }

    /// <summary>pump.fun 토큰 페이지를 내장 창(WebView2)으로 열기. 내장 창을 쓸 수 없으면 기본 브라우저로 엽니다.</summary>
    private async void ShowPump(string mint, string? title)
    {
        if (mint.Length == 0) return;
        string url = "https://pump.fun/coin/" + mint;
        if (_cfg.OpenChartInEdge)
        {
            try
            {
                // Edge 가 이미 켜져 있으면 새 탭으로 열림
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("msedge.exe", url) { UseShellExecute = true });
                return;
            }
            catch (Exception ex) { AddLog("Edge 를 열 수 없어 내장 창으로 엽니다: " + ex.Message); }
        }
        try
        {
            if (_viewer == null || _viewer.IsDisposed) _viewer = new PumpViewerForm();
            await _viewer.NavigateAsync(url, string.IsNullOrWhiteSpace(title) ? Bot.Short(mint) : title);
        }
        catch (Exception ex)
        {
            AddLog("내장 창을 열 수 없어 기본 브라우저로 엽니다: " + ex.Message);
            try { _viewer?.Dispose(); } catch { }
            _viewer = null;
            OpenUrl(url);
        }
    }

    // ── 지정 토큰 메뉴 동작 ──
    private void miPin_Click(object? sender, EventArgs e)
    {
        var bot = _bot;
        if (bot == null || _ctxMint.Length == 0) return;
        if (bot.GetTokenInfo(_ctxMint)?.Pinned == true) { bot.Unpin(_ctxMint); AddLog("지정 감시를 해제했습니다: " + Bot.Short(_ctxMint)); }
        else { bot.Pin(_ctxMint); AddLog("지정 감시로 고정했습니다 (자동으로 정리되지 않음): " + Bot.Short(_ctxMint)); }
    }

    private void miBuy_Click(object? sender, EventArgs e)
    {
        var bot = _bot; string mint = _ctxMint;
        if (bot == null || mint.Length == 0 || bot.GetTokenInfo(mint) is not { } info) return;
        using var f = new OrderForm(OrderForm.Kind.Buy, info.Symbol, info.Mcap, _cfg.BuySol, _cfg.DipBuyPct, bot.IsLive);
        if (f.ShowDialog(this) != DialogResult.OK) return;
        if (bot.IsLive && MessageBox.Show(this, $"실제 돈으로 {info.Symbol} 을(를) {f.Sol} SOL 어치 매수합니다. 계속할까요?",
                "수동 매수", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        if (bot.ManualBuy(mint, f.Sol, f.TpSl) is { } err) AddLog("[수동 매수 불가] " + err);
    }

    private void miSell_Click(object? sender, EventArgs e)
    {
        var bot = _bot; string mint = _ctxMint;
        if (bot == null || mint.Length == 0) return;
        if (bot.IsLive && MessageBox.Show(this, "이 토큰을 전량 시장가로 매도합니다. 계속할까요?",
                "수동 매도", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        if (bot.ManualSell(mint) is { } err) AddLog("[수동 매도 불가] " + err);
    }

    private void miDip_Click(object? sender, EventArgs e)
    {
        var bot = _bot; string mint = _ctxMint;
        if (bot == null || mint.Length == 0 || bot.GetTokenInfo(mint) is not { } info) return;
        using var f = new OrderForm(OrderForm.Kind.Dip, info.Symbol, info.Mcap, _cfg.BuySol, _cfg.DipBuyPct, bot.IsLive);
        if (f.ShowDialog(this) != DialogResult.OK) return;
        if (bot.IsLive && MessageBox.Show(this,
                $"조건이 맞으면 자동으로 실제 돈 {f.Sol} SOL 어치를 매수합니다 (-{f.DropPct:0.#}%). 예약할까요?",
                "하락 매수 예약", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        _cfg.DipBuyPct = f.DropPct;
        if (bot.SetDip(mint, f.DropPct, f.Sol, f.FromPeak, f.TpSl) is { } err) AddLog("[하락매수 예약 불가] " + err);
    }

    private void btnCaPin_Click(object? sender, EventArgs e)
    {
        if (_caMint.Length == 0) { AddLog("먼저 주소를 입력하고 [CA 검증]을 눌러 주세요."); return; }
        PinMintFromUi(_caMint);
    }
}
