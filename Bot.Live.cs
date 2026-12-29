namespace PumpBot;

/// <summary>실거래 주문 결과 처리. 확인이 안 되면 지갑 잔고로 실제 보유 여부를 판단합니다.</summary>
public sealed partial class Bot
{
    private const int MaxBuyFails = 3;
    private int _buyFails;                       // 연속 매수 실패 횟수
    private bool _limitLogged;
    private DateTime _closeAllAt;

    private async Task LogWalletAsync(LiveTrader live)
    {
        double? sol = await live.SolBalanceAsync();
        if (sol == null) { Log("[지갑] SOL 잔액을 조회하지 못했습니다. RPC 주소를 확인하세요."); return; }
        Log($"[지갑] 잔액 {sol:0.####} SOL");
        if (sol < _cfg.BuySol + 0.01)
            Log($"[경고] 잔액이 부족합니다. 1회 매수 {_cfg.BuySol} SOL 에 수수료·계정 생성비 여유(약 0.01 SOL)가 더 필요합니다.");
    }

    /// <summary>실거래에서 더 살 수 없는 상태인지 (안내는 한 번만)</summary>
    private bool LiveBuyStopped(double sol)
    {
        if (_live == null) return false;
        string? why = _buyFails >= MaxBuyFails ? $"매수가 연속 {MaxBuyFails}번 실패해서"
            : _spentSol + sol > _cfg.MaxTotalSpendSol + 1e-9 ? $"총 지출 한도({_cfg.MaxTotalSpendSol} SOL)에 도달해서" : null;
        if (why == null) return false;
        if (!_limitLogged) { _limitLogged = true; Log($"[매수 중지] {why} 더 매수하지 않습니다. 보유분 매도는 계속합니다."); }
        return true;
    }

    private async Task BuyLiveAsync(LiveTrader live, string mint, string symbol, double sol, bool manual, bool tpsl, string copyOf)
    {
        DateTime started = DateTime.UtcNow;
        string sig;
        try { sig = await live.TradeAsync("buy", mint, sol, true); }
        catch (Exception ex)                     // 전송 전 오류
        {
            Log($"[실거래 매수 오류] {symbol}: {ex.Message}");
            decimal? b = await live.TokenBalanceAsync(mint);
            if (b == 0) { lock (_lock) BuyFailed(mint, sol); return; }
            sig = "";
        }

        var (ok, detail) = sig.Length > 0 ? await live.ConfirmAsync(sig) : (null, "전송 결과 불명");
        if (ok != true)
        {
            Log($"[매수 확인 필요] {symbol}: {detail}  https://solscan.io/tx/{sig}  — 지갑 잔고를 확인합니다.");
            decimal? balance = await live.TokenBalanceAsync(mint);
            if (balance == 0)
            {
                Log($"[실거래 매수 실패] {symbol}: 지갑에 토큰이 없습니다.");
                lock (_lock) { BuyFailed(mint, sol); }   // 재전송 90초 뒤에도 없으면 안 산 것으로 보고 지출 한도를 돌려줌
                return;
            }
            Log(balance == null
                ? $"[경고] {symbol}: 잔고 조회도 실패했습니다. 샀을 수 있으므로 보유로 등록합니다. 지갑을 확인하세요."
                : $"[잔고 확인] {symbol}: 매수돼 있습니다. 보유로 등록합니다.");
        }

        lock (_lock)
        {
            _pending.Remove(mint);
            _buyFails = 0;
            if (!_tokens.TryGetValue(mint, out var cur))
                _tokens[mint] = cur = new TokenState { Mint = mint, Symbol = symbol };
            var p = new Position { Mint = mint, Symbol = symbol, EntryMcap = cur.LastMcap, SolIn = sol, Manual = manual, TpSl = tpsl, CopyOf = copyOf };
            _pos[mint] = p;
            OnBought?.Invoke(mint, symbol);
            Log($"[실거래 보유] {symbol}  https://solscan.io/tx/{sig}");
            if (_closeAllAt > started) BeginExit(p, cur.LastMcap, "전체청산", DateTime.UtcNow);   // 주문 중에 정지·청산을 누른 경우
        }
    }

    /// <summary>호출자가 _lock 을 잡고 있어야 함</summary>
    private void BuyFailed(string mint, double refund)
    {
        _pending.Remove(mint);
        _spentSol -= refund;
        _buyFails++;
        RemoveUnlessPinned(mint);
    }

    private async Task SellLiveAsync(LiveTrader live, Position p, double mcap, double held, string reason)
    {
        for (int attempt = 1; attempt <= 3; attempt++)
        {
            string note;
            try
            {
                string sig = await live.TradeAsync("sell", p.Mint, "100%", false);
                var (ok, detail) = await live.ConfirmAsync(sig);
                note = $"{detail}  https://solscan.io/tx/{sig}";
                if (ok == true) { Done($"[실거래 매도 체결] {p.Symbol} ({reason})  https://solscan.io/tx/{sig}"); return; }
            }
            catch (Exception ex) { note = ex.Message; }

            Log($"[실거래 매도 확인 필요 {attempt}/3] {p.Symbol}: {note}");
            if (await live.TokenBalanceAsync(p.Mint) == 0) { Done($"[잔고 확인] {p.Symbol}: 지갑에 남은 토큰이 없어 매도된 것으로 처리합니다."); return; }
            await Task.Delay(1500);
        }
        Log($"[경고] {p.Symbol} 매도에 실패했습니다. 30초 뒤 다시 시도합니다. 급하면 지갑에서 직접 파세요: {p.Mint}");
        await Task.Delay(30000);
        lock (_lock) p.Closing = false;          // 보유 목록에 남겨 손절 감시를 계속

        void Done(string message) { Log(message); lock (_lock) FinishTrade(p, mcap, held, reason, "실거래(추정)"); }
    }
}
