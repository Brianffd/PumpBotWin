namespace PumpBot;

/// <summary>같은 이름(또는 티커)의 코인이 2개 이상 나오면 블랙리스트에 올려 감시와 자동 매수에서 제외</summary>
public sealed partial class Bot
{
    private readonly Dictionary<string, string> _firstMint = new();   // 이름 키 → 처음 본 토큰 주소
    private readonly HashSet<string> _nameBlack = new();

    // "s:" = 티커, "n:" = 이름. 대소문자·띄어쓰기 차이는 같은 것으로 봄
    private static IEnumerable<string> NameKeys(string symbol, string name)
    {
        static string Norm(string s) => string.Concat(s.Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant();
        if (Norm(symbol) is { Length: > 0 } s) yield return "s:" + s;
        if (Norm(name) is { Length: > 0 } n) yield return "n:" + n;
    }

    private bool IsDupName(string symbol, string name) =>
        _cfg.UseDupNameBlock && NameKeys(symbol, name).Any(_nameBlack.Contains);

    private void LoadNameBlacklist()
    {
        lock (_lock)
        {
            try
            {
                if (!_cfg.UseDupNameBlock || !File.Exists(DataFile("name_blacklist.txt"))) return;
                foreach (var line in File.ReadAllLines(DataFile("name_blacklist.txt")))
                    if (line.Trim().Length > 0) _nameBlack.Add(line.Trim());
                Log($"[이름 블랙리스트] {_nameBlack.Count}개를 불러왔습니다.");
            }
            catch (Exception ex) { Log("[이름 블랙리스트 읽기 실패] " + ex.Message); }
        }
    }

    /// <summary>새 토큰의 이름을 기록 (호출자가 _lock 을 잡고 있어야 함)</summary>
    internal void RegisterName(string mint, string symbol, string name)
    {
        if (!_cfg.UseDupNameBlock) return;
        bool added = false;
        foreach (var key in NameKeys(symbol, name))
        {
            if (!_firstMint.TryGetValue(key, out var first)) { _firstMint[key] = mint; continue; }
            if (first == mint || !_nameBlack.Add(key)) continue;
            added = true;
            Log($"[이름 블랙리스트] '{key[2..]}' 중복 발견 — 같은 이름은 감시·자동 매수에서 제외합니다.");
            try { File.AppendAllText(DataFile("name_blacklist.txt"), key + Environment.NewLine); }
            catch (Exception ex) { Log("[이름 블랙리스트 저장 실패] " + ex.Message); }
        }
        if (!added) return;

        // 이미 감시 중인 같은 이름의 토큰을 제외 (보유·주문 중·지정 감시는 남김)
        foreach (var t in _tokens.Values.Where(t => !t.Pinned && !_pos.ContainsKey(t.Mint) && !_pending.Contains(t.Mint)
                                                    && IsDupName(t.Symbol, t.Name)).ToList())
        {
            CountReject("이름 중복");
            Drop(t);
        }
    }
}
