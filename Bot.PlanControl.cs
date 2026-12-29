namespace PumpBot;

/// <summary>지정가 계획을 실행 중에 한 줄씩 시작·정지·매도 (화면에서 호출)</summary>
public sealed partial class Bot
{
    private readonly HashSet<string> _planSellNow = new();     // 매수 확인 중에 매도를 누른 코인

    private TradePlan? FindPlan(string mint) => _allPlans.FirstOrDefault(p => p.Mint.Trim() == mint);

    private void CopyPlan(TradePlan from, TradePlan to)
    {
        to.Name = from.Name; to.Buys = from.Buys; to.SolEach = from.SolEach;
        to.TargetPct = from.TargetPct; to.StopPct = from.StopPct; to.TrailPct = from.TrailPct; to.HoldAbove = from.HoldAbove;
        if (!from.HoldAbove && _pos.TryGetValue(to.Mint.Trim(), out var held)) held.BrokeOut = false;
    }

    public (string Status, int Filled) PlanState(string mint)
    {
        lock (_lock)
        {
            var plan = FindPlan(mint);
            bool held = _pos.TryGetValue(mint, out var p) && p.Plan;
            string status = _pending.Contains(mint) ? "매수 확인 중"
                : held && p!.Closing ? "매도 중"
                : _plans.ContainsKey(mint) ? (held ? "작동 중 · 보유" : "작동 중 · 매수 대기")
                : held ? "정지 · 보유(손절 안 함)" : "정지";
            return (status, plan?.Filled ?? 0);
        }
    }

    /// <summary>한 줄 시작. 문제가 있으면 이유를 돌려줌</summary>
    public string? StartPlan(TradePlan edited)
    {
        lock (_lock)
        {
            if (edited.Validate() is { } error) return error;
            string mint = edited.Mint = edited.Mint.Trim();
            bool held = _pos.TryGetValue(mint, out var p);
            if (held && !p!.Plan) return "이 코인은 자동매매나 수동 매수로 보유 중입니다.";
            var plan = FindPlan(mint);
            if (plan == null) _allPlans.Add(plan = edited);
            else CopyPlan(edited, plan);
            if (plan.Filled > 0 && !held && !_pending.Contains(mint)) return "이전에 산 기록이 있습니다. 지갑을 확인한 뒤 '진행 초기화'를 하세요.";
            plan.Enabled = true;
            _plans[mint] = plan;
            _planSellNow.Remove(mint);
            SavePlans();
            Log($"[지정가 시작] {PlanName(plan)}  매수 {plan.Buys} → 목표 +{plan.TargetPct}%");
            return null;
        }
    }

    /// <summary>한 줄 정지: 매수와 목표가·손절가 매도를 멈춤. 보유분은 그대로 남음</summary>
    public void StopPlan(string mint)
    {
        lock (_lock)
        {
            _plans.Remove(mint);
            if (FindPlan(mint) is not { } plan) return;
            plan.Enabled = false;
            SavePlans();
            bool held = _pos.TryGetValue(mint, out var p) && p.Plan;
            Log($"[지정가 정지] {PlanName(plan)}" + (held ? "  — 보유분은 남아 있고 손절도 하지 않습니다." : "")
                + (_pending.Contains(mint) ? "  (이미 보낸 매수 주문은 체결될 수 있습니다)" : ""));
        }
    }

    /// <summary>한 줄 즉시 매도 (보유분 전량). 결과 안내를 돌려줌</summary>
    public string? SellPlan(string mint)
    {
        lock (_lock)
        {
            if (_pending.Contains(mint))
            {
                _planSellNow.Add(mint);
                StopPlan(mint);
                return "매수 확인 중입니다. 체결이 확인되면 바로 매도합니다.";
            }
            if (!_pos.TryGetValue(mint, out var p) || !p.Plan) return "보유 중인 수량이 없습니다.";
            if (p.Closing) return "이미 매도 중입니다.";
            StopPlan(mint);                                  // 매도 뒤에 다시 사지 않도록 먼저 정지
            double mc = p.PeakMcap > 0 ? p.PeakMcap : p.EntryMcap;
            BeginExit(p, mc, "지정가즉시매도", DateTime.UtcNow);
            return null;
        }
    }

    /// <summary>실행 중에 목록 저장. 진행 단계는 봇이 가진 값을 유지</summary>
    public string? SavePlanList(List<TradePlan> edited)
    {
        lock (_lock)
        {
            var mints = edited.Select(e => e.Mint.Trim()).ToHashSet();
            foreach (var old in _allPlans)
                if (!mints.Contains(old.Mint.Trim()) && (_pos.ContainsKey(old.Mint) || _pending.Contains(old.Mint) || _plans.ContainsKey(old.Mint)))
                    return $"{PlanName(old)}: 작동·보유 중인 줄은 지우거나 주소를 바꿀 수 없습니다.";
            var result = new List<TradePlan>();
            foreach (var e in edited)
            {
                e.Mint = e.Mint.Trim();
                var plan = FindPlan(e.Mint);
                if (plan == null) { e.Enabled = false; e.Filled = 0; result.Add(e); continue; }   // 새 줄은 [시작]을 눌러야 작동
                if (_plans.ContainsKey(e.Mint) && e.Validate() is { } error) return $"{PlanName(plan)}: {error}";
                CopyPlan(e, plan);
                if (!_plans.ContainsKey(e.Mint)) plan.Enabled = e.Enabled;
                result.Add(plan);
            }
            _allPlans = result;
            SavePlans();
            return null;
        }
    }

    public string? ResetPlan(string mint)
    {
        lock (_lock)
        {
            if (_pos.ContainsKey(mint) || _pending.Contains(mint)) return "보유 중이거나 주문 중인 코인은 초기화할 수 없습니다.";
            if (FindPlan(mint) is { } plan) { plan.Filled = 0; SavePlans(); }
            return null;
        }
    }
}
