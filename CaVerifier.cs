using System.Globalization;
using System.Net.Http.Json;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PumpBot;

// ════════════════════════════════════════════════════════════════════
//  CA(Contract Address = 토큰 민트 주소) 검증
//
//  ● 하는 일: 주소 하나를 받아서 솔라나 RPC 로 온체인 데이터를 읽고,
//            흔한 위험 신호(추가 발행 / 동결 / 특이 확장 / 보유 집중 등)를 점검해 표로 돌려줍니다.
//  ● 안 하는 일: 개인키가 필요 없고, 어떤 거래도 보내지 않습니다 (읽기 전용 조회만 함).
//  ● 한계: "통과" 는 안전 보장이 아닙니다. 온체인에 드러나는 항목만 봅니다.
//          (예: 개발자가 여러 지갑으로 물량을 쪼개 둔 경우, 팀의 의도, 외부 사기 등은 못 잡음)
// ════════════════════════════════════════════════════════════════════

public enum CaLevel { Ok = 0, Info = 1, Warn = 2, Bad = 3 }

/// <summary>검증 항목 한 줄</summary>
public sealed record CaCheck(string Name, string Value, CaLevel Level, string Note);

/// <summary>검증 결과 전체</summary>
public sealed class CaReport
{
    public string Mint { get; }
    public DateTime CheckedAt { get; } = DateTime.Now;
    public List<CaCheck> Checks { get; } = new();

    public CaReport(string mint) => Mint = mint;

    public void Add(string name, string value, CaLevel level, string note = "") =>
        Checks.Add(new CaCheck(name, value, level, note));

    /// <summary>가장 나쁜 항목 기준 (Info 는 판정에 영향 없음)</summary>
    public CaLevel Overall
    {
        get
        {
            bool warn = false;
            foreach (var c in Checks)
            {
                if (c.Level == CaLevel.Bad) return CaLevel.Bad;
                if (c.Level == CaLevel.Warn) warn = true;
            }
            return warn ? CaLevel.Warn : CaLevel.Ok;
        }
    }

    public string Verdict => Overall switch
    {
        CaLevel.Bad => "✖ 위험 요소가 발견되었습니다",
        CaLevel.Warn => "⚠ 주의가 필요한 항목이 있습니다",
        _ => "✔ 확인한 항목에서 위험 신호 없음 (안전을 보장하지는 않습니다)"
    };
}

public sealed class CaVerifier : IDisposable
{
    public const string PumpProgram = "6EF8rrecthR5Dkzon8Nwu78hRvfCKubJ14M5uBEwF6P";
    public const string TokenProgram = "TokenkegQfeZyiNwAJbNbGKPFXCWuBvf9Ss623VQ5DA";
    public const string Token2022Program = "TokenzQdBNbLqP5VEhdkAS6EPFLC1PHnBqCXEpPxuEb";

    // ── 판정 기준 (여기 숫자를 고치면 기준이 바뀝니다) ──
    private const double TopHolderWarnPct = 20, TopHolderBadPct = 35;   // 최대 보유 지갑 1개
    private const double Top10WarnPct = 50, Top10BadPct = 70;           // 상위 10개 지갑 합계
    private const double DevWarnPct = 10, DevBadPct = 30;               // 개발자 보유
    private const double InitialRealTokens = 793_100_000;               // 본딩커브 초기 판매 물량(추정값, 진행률 계산용)

    /// <summary>RPC 호출 함수. (메서드, 인자들) → result 요소. 테스트 때 가짜로 바꿔 끼울 수 있음</summary>
    public delegate Task<JsonElement> RpcCall(string method, object[] args, CancellationToken ct);

    private readonly RpcCall _rpc;
    private readonly HttpClient? _http;
    private readonly string _rpcUrl = "";

    public CaVerifier(RpcCall rpc) => _rpc = rpc;

    private CaVerifier(string rpcUrl)
    {
        _rpcUrl = rpcUrl;
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        _rpc = HttpRpcAsync;
    }

    /// <summary>화면에서 쓰는 생성 함수. RPC 주소가 비어 있으면 공용 RPC 를 씁니다.</summary>
    public static CaVerifier Create(string? rpcUrl)
    {
        if (string.IsNullOrWhiteSpace(rpcUrl)) rpcUrl = "https://api.mainnet-beta.solana.com";
        rpcUrl = rpcUrl.Trim();
        if (!Uri.TryCreate(rpcUrl, UriKind.Absolute, out var u) || (u.Scheme != Uri.UriSchemeHttp && u.Scheme != Uri.UriSchemeHttps))
            throw new ArgumentException("RPC 주소가 올바르지 않습니다 (http:// 또는 https:// 로 시작해야 합니다).");
        return new CaVerifier(rpcUrl);
    }

    public void Dispose() => _http?.Dispose();

    // ═════════════════════ 주소 입력 처리 ═════════════════════
    private static readonly Regex AddrRx = new(@"[1-9A-HJ-NP-Za-km-z]{32,44}", RegexOptions.Compiled);

    /// <summary>주소 그대로, 또는 pump.fun / solscan 같은 링크가 들어와도 그 안의 주소를 뽑아냅니다.</summary>
    public static bool TryParseAddress(string? input, out string mint)
    {
        mint = "";
        if (string.IsNullOrWhiteSpace(input)) return false;
        foreach (Match m in AddrRx.Matches(input.Trim()))
        {
            try
            {
                if (Base58.Decode(m.Value).Length == 32) { mint = m.Value; return true; }
            }
            catch (FormatException) { }
        }
        return false;
    }

    // ═════════════════════ 검증 본체 ═════════════════════
    public async Task<CaReport> VerifyAsync(string input, CancellationToken ct = default)
    {
        if (!TryParseAddress(input, out var mint))
        {
            var bad = new CaReport(input?.Trim() ?? "");
            bad.Add("주소 형식", "올바르지 않음", CaLevel.Bad, "솔라나 주소(base58, 32바이트)가 아닙니다. 한 글자라도 틀리면 다른 주소입니다.");
            return bad;
        }

        var rep = new CaReport(mint);
        rep.Add("주소 형식", "올바름", CaLevel.Ok, "솔라나 주소 형식(32바이트)이 맞습니다.");

        bool pumpSuffix = mint.EndsWith("pump", StringComparison.Ordinal);
        rep.Add("pump.fun 주소 형식", pumpSuffix ? "…pump 로 끝남" : "해당 없음", CaLevel.Info,
            pumpSuffix ? "pump.fun 에서 만든 토큰의 전형적인 주소 형식입니다."
                       : "pump.fun 토큰이 아니거나 오래된 토큰일 수 있습니다.");

        // 본딩커브 PDA 주소 계산 (RPC 없이 계산만 함)
        byte[] mintBytes = Base58.Decode(mint);
        byte[] curveBytes = SolanaPda.FindProgramAddress(
            new[] { Encoding.ASCII.GetBytes("bonding-curve"), mintBytes }, Base58.Decode(PumpProgram), out _);
        string curve = Base58.Encode(curveBytes);

        // 1) 민트 계정 + 본딩커브 계정을 동시에 조회
        JsonElement mintAcc, curveAcc = default;
        bool curveFetched = true;
        var curveTask = GetAccountAsync(curve, "base64", ct);
        try { mintAcc = await GetAccountAsync(mint, "jsonParsed", ct); }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            rep.Add("온체인 조회", "실패", CaLevel.Warn, "RPC 응답을 받지 못했습니다: " + ex.Message + " — 설정 탭의 RPC 주소를 확인하세요.");
            return rep;
        }
        try { curveAcc = await curveTask; }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            curveFetched = false;
            rep.Add("본딩커브 조회", "실패", CaLevel.Info, ex.Message);
        }

        // 2) 민트 계정 검사
        if (!CheckMint(rep, mintAcc, pumpSuffix, out ulong supplyRaw, out int decimals)) return rep;

        // 3) pump.fun 본딩커브 검사
        bool curveExists = false, graduated = false;
        string creator = "";
        if (curveFetched) CheckCurve(rep, curveAcc, pumpSuffix, supplyRaw, decimals, out curveExists, out graduated, out creator);

        // 4) 상위 보유자 집중도
        try { await CheckHoldersAsync(rep, mint, curve, creator, supplyRaw, capAtWarn: !curveExists || graduated, ct); }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            rep.Add("보유자 분포", "조회 실패", CaLevel.Info, "공용 RPC 는 이 조회를 막는 경우가 많습니다. (" + ex.Message + ")");
        }

        return rep;
    }

    // ───────── 계정 조회 ─────────
    private async Task<JsonElement> GetAccountAsync(string address, string encoding, CancellationToken ct)
    {
        var res = await _rpc("getAccountInfo", new object[] { address, new { encoding, commitment = "confirmed" } }, ct);
        return res.TryGetProperty("value", out var v) ? v : default;
    }

    // ───────── 민트 계정 ─────────
    private static bool CheckMint(CaReport rep, JsonElement acc, bool pumpSuffix, out ulong supplyRaw, out int decimals)
    {
        supplyRaw = 0; decimals = 0;
        if (acc.ValueKind != JsonValueKind.Object)
        {
            rep.Add("토큰 계정", "존재하지 않음", CaLevel.Bad, "이 주소로 만들어진 온체인 계정이 없습니다. 주소가 틀렸거나 아직 생성되지 않았습니다.");
            return false;
        }

        string owner = Str(acc, "owner") ?? "";
        bool is2022 = owner == Token2022Program;
        if (owner == TokenProgram) rep.Add("토큰 프로그램", "SPL Token", CaLevel.Ok, "표준 토큰 프로그램 소유입니다.");
        else if (is2022) rep.Add("토큰 프로그램", "Token-2022", CaLevel.Warn, "확장 기능이 붙을 수 있는 신형 프로그램입니다. 아래 확장 항목을 확인하세요.");
        else
        {
            rep.Add("토큰 프로그램", Bot.Short(owner), CaLevel.Bad, "토큰 민트 계정이 아닙니다 (소유 프로그램이 토큰 프로그램이 아님).");
            return false;
        }

        if (!acc.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object ||
            !data.TryGetProperty("parsed", out var parsed) || Str(parsed, "type") != "mint" ||
            !parsed.TryGetProperty("info", out var info))
        {
            rep.Add("민트 정보", "읽을 수 없음", CaLevel.Bad, "토큰 민트 형식의 데이터가 아닙니다.");
            return false;
        }

        // 추가 발행 권한
        string? mintAuth = Str(info, "mintAuthority");
        if (mintAuth == null) rep.Add("추가 발행 권한", "포기됨", CaLevel.Ok, "발행 권한이 없어서 물량을 더 찍어낼 수 없습니다.");
        else rep.Add("추가 발행 권한", mintAuth, CaLevel.Bad, "이 지갑이 토큰을 마음대로 더 발행할 수 있습니다.");

        // 동결 권한
        string? freezeAuth = Str(info, "freezeAuthority");
        if (freezeAuth == null) rep.Add("동결 권한", "포기됨", CaLevel.Ok, "보유자 계정을 동결할 수 없습니다.");
        else rep.Add("동결 권한", freezeAuth, CaLevel.Bad, "이 지갑이 보유자 계정을 동결해서 못 팔게 만들 수 있습니다.");

        // 공급량 / 소수점
        decimals = info.TryGetProperty("decimals", out var d) && d.ValueKind == JsonValueKind.Number ? d.GetInt32() : 0;
        ulong.TryParse(Str(info, "supply"), NumberStyles.None, CultureInfo.InvariantCulture, out supplyRaw);
        double supplyUi = supplyRaw / Math.Pow(10, decimals);
        bool pumpShape = decimals == 6 && Math.Abs(supplyUi - 1_000_000_000) < 1;
        if (pumpSuffix && !pumpShape)
            rep.Add("공급량", $"{supplyUi:N0}  (소수점 {decimals})", CaLevel.Warn, "pump.fun 토큰은 보통 10억 개 · 소수점 6자리입니다. 값이 다릅니다.");
        else
            rep.Add("공급량", $"{supplyUi:N0}  (소수점 {decimals})", CaLevel.Info, pumpShape ? "pump.fun 표준 값(10억 개 · 소수점 6)입니다." : "");

        if (is2022 && info.TryGetProperty("extensions", out var exts) && exts.ValueKind == JsonValueKind.Array)
            foreach (var e in exts.EnumerateArray()) CheckExtension(rep, e);

        return true;
    }

    private static void CheckExtension(CaReport rep, JsonElement e)
    {
        string name = Str(e, "extension") ?? "?";
        e.TryGetProperty("state", out var st);
        switch (name)
        {
            case "transferFeeConfig":
            {
                int bps = ReadFeeBps(st);
                rep.Add("확장: 전송 수수료", bps >= 0 ? $"{bps / 100.0:0.##}%" : "있음",
                    bps >= 500 ? CaLevel.Bad : CaLevel.Warn, "거래(전송)할 때마다 수수료가 떼입니다. 매도할 때 손해가 커질 수 있습니다.");
                break;
            }
            case "permanentDelegate":
                rep.Add("확장: 영구 위임자", Str(st, "delegate") ?? "있음", CaLevel.Bad, "지정된 지갑이 모든 보유자의 토큰을 마음대로 옮기거나 소각할 수 있습니다.");
                break;
            case "nonTransferable":
                rep.Add("확장: 전송 불가", "있음", CaLevel.Bad, "토큰을 다른 지갑으로 옮길 수 없습니다 (사실상 매도 불가).");
                break;
            case "transferHook":
                rep.Add("확장: 전송 훅", Str(st, "programId") ?? "있음", CaLevel.Warn, "전송 때마다 별도 프로그램이 실행됩니다. 프로그램 내용에 따라 매도가 막힐 수 있습니다.");
                break;
            case "defaultAccountState":
            {
                bool frozen = Str(st, "accountState") == "frozen";
                rep.Add("확장: 기본 계정 상태", Str(st, "accountState") ?? "?", frozen ? CaLevel.Bad : CaLevel.Info,
                    frozen ? "새 보유자 계정이 기본적으로 동결 상태로 만들어집니다." : "");
                break;
            }
            case "mintCloseAuthority":
                rep.Add("확장: 민트 폐쇄 권한", Str(st, "closeAuthority") ?? "있음", CaLevel.Warn, "지정된 지갑이 (공급량이 0일 때) 민트를 닫을 수 있습니다.");
                break;
            case "pausableConfig":
                rep.Add("확장: 일시정지", Str(st, "authority") ?? "있음", CaLevel.Warn, "지정된 지갑이 토큰 전송을 멈출 수 있습니다.");
                break;
            default:
                rep.Add("확장: " + name, "있음", CaLevel.Info, "");
                break;
        }
    }

    private static int ReadFeeBps(JsonElement st)
    {
        foreach (var key in new[] { "newerTransferFee", "olderTransferFee" })
            if (st.ValueKind == JsonValueKind.Object && st.TryGetProperty(key, out var f) &&
                f.ValueKind == JsonValueKind.Object && f.TryGetProperty("transferFeeBasisPoints", out var b) &&
                b.ValueKind == JsonValueKind.Number)
                return b.GetInt32();
        return -1;
    }

    // ───────── pump.fun 본딩커브 ─────────
    private static void CheckCurve(CaReport rep, JsonElement acc, bool pumpSuffix, ulong supplyRaw, int decimals,
                                   out bool exists, out bool graduated, out string creator)
    {
        exists = false; graduated = false; creator = "";
        if (acc.ValueKind != JsonValueKind.Object)
        {
            if (pumpSuffix) rep.Add("pump.fun 본딩커브", "없음", CaLevel.Warn, "주소는 pump.fun 형식인데 본딩커브 계정이 없습니다. 가짜 토큰일 수 있습니다.");
            else rep.Add("pump.fun 본딩커브", "해당 없음", CaLevel.Info, "pump.fun 으로 발행된 토큰이 아닙니다.");
            return;
        }

        if (Str(acc, "owner") != PumpProgram)
        {
            rep.Add("pump.fun 본딩커브", "소유자 불일치", CaLevel.Bad, "본딩커브 계정의 소유 프로그램이 공식 pump.fun 프로그램이 아닙니다.");
            return;
        }

        byte[]? raw = null;
        if (acc.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array && data.GetArrayLength() > 0)
            try { raw = Convert.FromBase64String(data[0].GetString() ?? ""); } catch (FormatException) { }
        if (raw == null || raw.Length < 49)
        {
            rep.Add("pump.fun 본딩커브", "읽을 수 없음", CaLevel.Info, "계정 데이터 형식이 예상과 다릅니다 (프로그램이 업데이트되었을 수 있음).");
            return;
        }

        // 레이아웃: [8 식별자][u64 가상토큰][u64 가상SOL][u64 실토큰][u64 실SOL][u64 총공급][u8 졸업여부][32 생성자(신형)]
        exists = true;
        ulong vTok = BitConverter.ToUInt64(raw, 8), vSol = BitConverter.ToUInt64(raw, 16);
        ulong rTok = BitConverter.ToUInt64(raw, 24), rSol = BitConverter.ToUInt64(raw, 32);
        ulong total = BitConverter.ToUInt64(raw, 40);
        graduated = raw[48] != 0;
        if (raw.Length >= 81) creator = Base58.Encode(raw[49..81]);

        rep.Add("pump.fun 본딩커브", "공식 프로그램 소유", CaLevel.Ok, "계정이 공식 pump.fun 프로그램 소유로 확인됩니다.");

        if (graduated)
            rep.Add("본딩커브 상태", "졸업 완료", CaLevel.Info, "본딩커브를 졸업해 외부 유동성 풀로 넘어간 토큰입니다. 시세는 풀 기준입니다.");
        else
        {
            double progress = Math.Clamp((1 - rTok / 1e6 / InitialRealTokens) * 100, 0, 100);
            rep.Add("본딩커브 상태", $"진행 중 (약 {progress:0.#}%)", CaLevel.Info, $"커브에 쌓인 SOL: {rSol / 1e9:0.###} SOL  (진행률은 추정치)");
            if (vTok > 0 && total > 0)
            {
                double mcap = vSol / 1e9 * total / vTok;     // SOL 단위 시가총액(추정)
                rep.Add("현재 시총(추정)", $"{mcap:0.0} SOL", CaLevel.Info, "커브 예약량으로 계산한 값입니다.");
            }
        }

        if (creator.Length > 0)
            rep.Add("개발자(생성자) 지갑", creator, CaLevel.Info, "아래 '개발자 보유' 계산에 쓰입니다.");
    }

    // ───────── 상위 보유자 ─────────
    private async Task CheckHoldersAsync(CaReport rep, string mint, string curve, string creator, ulong supplyRaw, bool capAtWarn, CancellationToken ct)
    {
        if (supplyRaw == 0) return;

        var largest = await _rpc("getTokenLargestAccounts", new object[] { mint, new { commitment = "confirmed" } }, ct);
        if (!largest.TryGetProperty("value", out var arr) || arr.ValueKind != JsonValueKind.Array || arr.GetArrayLength() == 0)
        {
            rep.Add("보유자 분포", "데이터 없음", CaLevel.Info, "아직 보유 계정이 없거나 조회할 수 없습니다.");
            return;
        }

        var addrs = new List<string>();
        var amounts = new List<ulong>();
        foreach (var it in arr.EnumerateArray())
        {
            string? a = Str(it, "address");
            if (a == null || !ulong.TryParse(Str(it, "amount"), NumberStyles.None, CultureInfo.InvariantCulture, out var amt)) continue;
            addrs.Add(a); amounts.Add(amt);
        }
        if (addrs.Count == 0) return;

        // 토큰 계정 → 실제 주인(지갑) 으로 변환
        var res = await _rpc("getMultipleAccounts", new object[] { addrs, new { encoding = "jsonParsed", commitment = "confirmed" } }, ct);
        var byOwner = new Dictionary<string, ulong>();
        ulong curveHeld = 0;
        if (res.TryGetProperty("value", out var vals) && vals.ValueKind == JsonValueKind.Array)
        {
            int i = 0;
            foreach (var v in vals.EnumerateArray())
            {
                if (i >= addrs.Count) break;
                string owner = addrs[i];                                  // 주인을 못 읽으면 토큰 계정 주소로 대신 표시
                if (v.ValueKind == JsonValueKind.Object && v.TryGetProperty("data", out var d) && d.ValueKind == JsonValueKind.Object &&
                    d.TryGetProperty("parsed", out var p) && p.TryGetProperty("info", out var inf) && Str(inf, "owner") is { } o)
                    owner = o;
                if (owner == curve) curveHeld += amounts[i];
                else byOwner[owner] = byOwner.GetValueOrDefault(owner) + amounts[i];
                i++;
            }
        }

        var sorted = byOwner.OrderByDescending(kv => kv.Value).ToList();
        if (sorted.Count == 0) return;

        double Pct(ulong x) => x * 100.0 / supplyRaw;
        CaLevel Rate(double pct, double warn, double bad) =>
            pct >= bad ? (capAtWarn ? CaLevel.Warn : CaLevel.Bad) : pct >= warn ? CaLevel.Warn : CaLevel.Ok;

        string capNote = capAtWarn ? " (졸업/외부 풀 토큰은 풀 계정이 섞여 있을 수 있어 '주의'까지만 표시)" : "";
        if (curveHeld > 0)
            rep.Add("본딩커브 보관분", $"{Pct(curveHeld):0.0}%", CaLevel.Info, "아직 팔리지 않고 커브에 남아 있는 물량입니다 (아래 계산에서 제외).");

        var top = sorted[0];
        double top1 = Pct(top.Value);
        rep.Add("최대 보유 지갑", $"{top1:0.0}%  ({Bot.Short(top.Key)})", Rate(top1, TopHolderWarnPct, TopHolderBadPct),
            "한 지갑이 많이 들고 있으면 그 지갑이 팔 때 가격이 크게 무너집니다." + capNote);

        ulong top10Amt = 0;
        foreach (var kv in sorted.Take(10)) top10Amt += kv.Value;
        double top10 = Pct(top10Amt);
        rep.Add("상위 10개 지갑 합계", $"{top10:0.0}%", Rate(top10, Top10WarnPct, Top10BadPct), "상위 지갑에 물량이 몰려 있는 정도입니다." + capNote);

        if (creator.Length > 0)
        {
            byOwner.TryGetValue(creator, out var devAmt);
            double dev = Pct(devAmt);
            rep.Add("개발자 보유", devAmt == 0 ? "상위 20위 밖 / 없음" : $"{dev:0.0}%",
                devAmt == 0 ? CaLevel.Ok : Rate(dev, DevWarnPct, DevBadPct),
                "개발자가 아직 많이 들고 있으면 언제든 던질 수 있습니다. (여러 지갑으로 쪼갠 물량은 알 수 없음)" + (devAmt == 0 ? "" : capNote));
        }
    }

    // ═════════════════════ 유틸 ═════════════════════
    /// <summary>문자열 속성 읽기. 없거나 null 이면 null</summary>
    private static string? Str(JsonElement e, string key) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private async Task<JsonElement> HttpRpcAsync(string method, object[] args, CancellationToken ct)
    {
        var req = new { jsonrpc = "2.0", id = 1, method, @params = args };
        using var resp = await _http!.PostAsJsonAsync(_rpcUrl, req, ct);
        string body = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode) throw new InvalidOperationException($"RPC 응답 {(int)resp.StatusCode}");
        using var doc = JsonDocument.Parse(body);
        if (doc.RootElement.TryGetProperty("error", out var err))
            throw new InvalidOperationException(err.TryGetProperty("message", out var m) ? m.GetString() ?? "RPC 오류" : "RPC 오류");
        return doc.RootElement.GetProperty("result").Clone();   // doc 가 닫혀도 쓸 수 있게 복사
    }
}

/// <summary>솔라나 PDA(프로그램 파생 주소) 계산 — 외부 라이브러리 없이 BCL 만 사용</summary>
internal static class SolanaPda
{
    private static readonly BigInteger P = BigInteger.Pow(2, 255) - 19;
    private static readonly BigInteger D = Mod(-121665 * BigInteger.ModPow(121666, P - 2, P));

    private static BigInteger Mod(BigInteger a) { var r = a % P; return r < 0 ? r + P : r; }

    /// <summary>32바이트가 ed25519 곡선 위의 점인지 (PDA 는 곡선 위에 있으면 안 됨)</summary>
    public static bool IsOnCurve(byte[] key)
    {
        if (key.Length != 32) return false;
        var b = (byte[])key.Clone();
        bool signBit = (b[31] & 0x80) != 0;
        b[31] &= 0x7F;
        var y = Mod(new BigInteger(b, isUnsigned: true, isBigEndian: false));
        var y2 = y * y % P;
        var u = Mod(y2 - 1);
        var v = Mod(D * y2 + 1);
        var x2 = u * BigInteger.ModPow(v, P - 2, P) % P;       // x² = u / v
        if (x2.IsZero) return !signBit;
        return BigInteger.ModPow(x2, (P - 1) / 2, P).IsOne;    // 제곱근이 있으면(제곱수) 곡선 위의 점
    }

    public static byte[] FindProgramAddress(byte[][] seeds, byte[] programId, out byte bump)
    {
        for (int b = 255; b >= 0; b--)
        {
            using var ms = new MemoryStream();
            foreach (var s in seeds) ms.Write(s);
            ms.WriteByte((byte)b);
            ms.Write(programId);
            ms.Write(Encoding.ASCII.GetBytes("ProgramDerivedAddress"));
            byte[] hash = SHA256.HashData(ms.ToArray());
            if (!IsOnCurve(hash)) { bump = (byte)b; return hash; }
        }
        throw new InvalidOperationException("PDA 를 찾지 못했습니다.");
    }
}
