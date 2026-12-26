using System;
using System.IO;
using System.Text;
using QuotaRefreshReminder;

public static class CodexReaderTests
{
    private static int _passed;
    private static int _failed;

    private static void Check(bool cond, string name)
    {
        if (cond) { _passed++; Console.WriteLine("PASS: " + name); }
        else { _failed++; Console.WriteLine("FAIL: " + name); }
    }

    private static DateTime EpochLocal(long sec)
    {
        return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(sec).ToLocalTime();
    }

    private static string MakeLine(string ts, string limitId, long pReset, long sReset, int pMin, int sMin)
    {
        string lid = limitId == null ? "null" : "\"" + limitId + "\"";
        return "{\"timestamp\":\"" + ts + "\",\"type\":\"event_msg\",\"payload\":{\"type\":\"token_count\",\"rate_limits\":{"
            + "\"limit_id\":" + lid + ",\"primary\":{\"used_percent\":42.5,\"window_minutes\":" + pMin + ",\"resets_at\":" + pReset + "},"
            + "\"secondary\":{\"used_percent\":15.0,\"window_minutes\":" + sMin + ",\"resets_at\":" + sReset + "}}}}\n";
    }

    public static int Main()
    {
        string root = Path.Combine(Path.GetTempPath(), "codex_reader_test_" + DateTime.Now.Ticks);
        Directory.CreateDirectory(Path.Combine(root, ".codex", "sessions", "2026", "12", "26"));
        string codexHome = Path.Combine(root, ".codex");

        Check(CodexReader.NormalizeCodexDir(root) == codexHome, "父目录自动识别下探 .codex");
        Check(CodexReader.NormalizeCodexDir(codexHome) == codexHome, ".codex 目录自身保持不变");

        // 旧记录
        string oldLine = MakeLine("2026-12-25T01:00:00.000Z", "codex", 1800000100L, 1800000200L, 300, 10080);
        // 非 codex 的干扰 limit_id（更新但应忽略）
        string otherLimit = MakeLine("2026-12-26T03:00:00.000Z", "other_model", 1999999999L, 1999998888L, 300, 10080);
        // 最新真实 codex 记录
        long pNew = 1900000123L, sNew = 1900500456L;
        string newLine = MakeLine("2026-12-26T02:30:00.000Z", "codex", pNew, sNew, 300, 10080);

        string sessDir = Path.Combine(codexHome, "sessions", "2026", "12", "26");
        string fOld = Path.Combine(sessDir, "rollout-2026-12-25T09-00-00-aaaa.jsonl");
        string fNew = Path.Combine(sessDir, "rollout-2026-12-26T10-30-00-bbbb.jsonl");
        File.WriteAllText(fOld, oldLine, Encoding.UTF8);
        File.WriteAllText(fNew, oldLine + otherLimit + newLine, Encoding.UTF8);

        // 模拟 Codex 进程持续写入句柄（共享读写）
        using (FileStream hold = new FileStream(fNew, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
        {
            CodexQuotaResult r = CodexReader.ReadLatest(codexHome);
            Check(r.Success, "存在会话限流记录时返回成功");
            Check(r.PrimaryResetLocal.HasValue && r.PrimaryResetLocal.Value == EpochLocal(pNew), "5小时重置时间取最新 codex 事件而非旧值或其它 limit_id");
            Check(r.SecondaryResetLocal.HasValue && r.SecondaryResetLocal.Value == EpochLocal(sNew), "周额度重置时间取最新 secondary 值");
            Check(r.PrimaryUsedPercent.HasValue && r.PrimaryUsedPercent.Value == 42.5, "解析 used_percent 字段正常");
        }

        // 毫秒级 resets_at 兼容
        string fMs = Path.Combine(sessDir, "rollout-2026-12-26T12-00-00-cccc.jsonl");
        long msSec = 1911111222L;
        File.WriteAllText(fMs, MakeLine("2026-12-26T04:00:00.000Z", "codex", msSec * 1000L, msSec * 1000L, 300, 10080), Encoding.UTF8);
        CodexQuotaResult rMs = CodexReader.ReadLatest(codexHome);
        Check(rMs.Success && rMs.PrimaryResetLocal.Value == EpochLocal(msSec), "毫秒时间戳自动换算为秒");

        // 空目录返回失败并给提示
        string emptyDir = Path.Combine(root, "empty_codex");
        Directory.CreateDirectory(Path.Combine(emptyDir, "sessions"));
        CodexQuotaResult rEmpty = CodexReader.ReadLatest(emptyDir);
        Check(!rEmpty.Success && rEmpty.Error.Length > 0, "无记录目录返回明确错误信息");

        // 不存在的自定义目录回退默认目录
        string fallback = CodexReader.ResolveCodexDir(Path.Combine(root, "not_exist_xyz"));
        Check(fallback == CodexReader.GetDefaultCodexDir(), "自定义目录无效时回退默认 Codex 目录");

        // Pro 及以上套餐：只有周窗口，且周窗口放在 primary 槽位（window_minutes=10080），无 5h
        string proDir = Path.Combine(root, "pro_codex");
        string proSess = Path.Combine(proDir, "sessions", "2026", "12", "26");
        Directory.CreateDirectory(proSess);
        string proLine = "{\"timestamp\":\"2026-12-26T05:00:00.000Z\",\"type\":\"event_msg\",\"payload\":{\"type\":\"token_count\",\"rate_limits\":{\"limit_id\":\"codex\",\"primary\":{\"used_percent\":12.0,\"window_minutes\":10080,\"resets_at\":1922222333},\"secondary\":null}}}\n";
        File.WriteAllText(Path.Combine(proSess, "rollout-2026-12-26T13-00-00-pro.jsonl"), proLine, Encoding.UTF8);
        CodexQuotaResult rPro = CodexReader.ReadLatest(proDir);
        Check(rPro.Success && rPro.SecondaryResetLocal.HasValue && rPro.SecondaryResetLocal.Value == EpochLocal(1922222333L), "Pro 套餐仅周窗口且位于 primary 时正确识别为周额度");
        Check(!rPro.PrimaryResetLocal.HasValue, "Pro 套餐不产出虚假的 5h 刷新时间");
        Check(rPro.SecondaryUsedPercent.HasValue && rPro.SecondaryUsedPercent.Value == 12.0 && !rPro.PrimaryUsedPercent.HasValue, "Pro 套餐额度百分比挂在周窗口上而不挂到 5h");

        // 实时接口（account/rateLimits/read）JSON 响应解析测试
        string liveJson = "{\"id\":2,\"result\":{\"rateLimits\":{\"limitId\":\"codex\",\"planType\":\"plus\",\"primary\":{\"usedPercent\":49,\"windowDurationMins\":300,\"resetsAt\":1798301259},\"secondary\":{\"usedPercent\":23,\"windowDurationMins\":10080,\"resetsAt\":1798868057}},\"rateLimitsByLimitId\":{}}} ";
        CodexQuotaResult rLive = CodexReader.ParseAppServerJson(liveJson, root);
        Check(rLive.Success && rLive.IsLive, "实时接口 JSON 解析成功并标记为实时源");
        Check(rLive.PrimaryResetLocal.HasValue && rLive.PrimaryResetLocal.Value == EpochLocal(1798301259L) && rLive.PrimaryUsedPercent == 49, "实时 5h 重置时间与已用百分比解析正确");
        Check(rLive.SecondaryResetLocal.HasValue && rLive.SecondaryResetLocal.Value == EpochLocal(1798868057L) && rLive.SecondaryUsedPercent == 23, "实时周重置时间与已用百分比解析正确");

        string proLive = "{\"id\":2,\"result\":{\"rateLimits\":{\"limitId\":\"codex\",\"primary\":{\"usedPercent\":30,\"windowDurationMins\":10080,\"resetsAt\":1798868057},\"secondary\":null}}}";
        CodexQuotaResult rProLive = CodexReader.ParseAppServerJson(proLive, root);
        Check(rProLive.Success && !rProLive.PrimaryResetLocal.HasValue && rProLive.SecondaryUsedPercent == 30, "实时 Pro 窗口（primary 槽位放周窗口）正确归类且不带出 5h");

        try { Directory.Delete(root, true); } catch { }

        Console.WriteLine("PASSED: " + _passed + " / " + (_passed + _failed));
        return _failed == 0 ? 0 : 1;
    }
}
