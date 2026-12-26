using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace QuotaRefreshReminder
{
    public class CodexQuotaResult
    {
        public bool Success { get; set; }
        public string Error { get; set; }
        public string DirectoryPath { get; set; }
        public DateTime? PrimaryResetLocal { get; set; }   // 5 小时窗口重置时间（本地）
        public DateTime? SecondaryResetLocal { get; set; } // 周窗口重置时间（本地）
        public double? PrimaryUsedPercent { get; set; }
        public double? SecondaryUsedPercent { get; set; }
        public DateTime EventTimeLocal { get; set; }       // 该条记录的产生时间（本地）
        public bool IsLive { get; set; }                   // 是否来自 app-server 实时接口（区别于历史会话快照）
        public string Source { get; set; }

        public CodexQuotaResult()
        {
            Error = "";
            DirectoryPath = "";
            PrimaryResetLocal = null;
            SecondaryResetLocal = null;
            PrimaryUsedPercent = null;
            SecondaryUsedPercent = null;
            EventTimeLocal = DateTime.MinValue;
            IsLive = false;
            Source = "rollout";
        }
    }

    /// <summary>
    /// 从 Codex 本地会话文件（rollout-*.jsonl）读取最近一次 rate_limits 中的 5h 与周额度重置时间。
    /// 不读取 auth.json 等凭据文件，仅提取时间戳与窗口字段。
    /// </summary>
    public static class CodexReader
    {
        private const int MaxFilesToScan = 24;
        private const int TailBytesToRead = 512 * 1024;

        private static readonly Regex RePrimary = new Regex("\"primary\"\\s*:\\s*(\\{[^{}]*\\})", RegexOptions.Compiled);
        private static readonly Regex ReSecondary = new Regex("\"secondary\"\\s*:\\s*(\\{[^{}]*\\})", RegexOptions.Compiled);
        private static readonly Regex ReResetsAt = new Regex("\"resets_at\"\\s*:\\s*(\\d+)", RegexOptions.Compiled);
        private static readonly Regex ReWindowMin = new Regex("\"window_minutes\"\\s*:\\s*(\\d+)", RegexOptions.Compiled);
        private static readonly Regex ReUsedPct = new Regex("\"used_percent\"\\s*:\\s*([0-9]+(?:\\.[0-9]+)?)", RegexOptions.Compiled);
        private static readonly Regex ReTimestamp = new Regex("\"timestamp\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.Compiled);
        private static readonly Regex ReLimitId = new Regex("\"limit_id\"\\s*:\\s*\"([^\"]*)\"", RegexOptions.Compiled);

        public static string GetDefaultCodexDir()
        {
            try
            {
                string envHome = Environment.GetEnvironmentVariable("CODEX_HOME");
                if (!string.IsNullOrWhiteSpace(envHome))
                {
                    envHome = envHome.Trim().Trim('"');
                    if (Directory.Exists(envHome)) return Path.GetFullPath(envHome);
                }
            }
            catch { }

            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string def = Path.Combine(profile, ".codex");
            return Path.GetFullPath(def);
        }

        /// <summary>
        /// 若用户选的是 .codex 的父目录，自动下探到 .codex 子目录。
        /// </summary>
        public static string NormalizeCodexDir(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir)) return GetDefaultCodexDir();
            string trimmed = dir.Trim().Trim('"').TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            try
            {
                string full = Path.GetFullPath(trimmed);
                if (LooksLikeCodexHome(full)) return full;
                string sub = Path.Combine(full, ".codex");
                if (Directory.Exists(sub) && LooksLikeCodexHome(sub)) return sub;
                return full;
            }
            catch { return trimmed; }
        }

        public static string ResolveCodexDir(string customDir)
        {
            if (!string.IsNullOrWhiteSpace(customDir))
            {
                string n = NormalizeCodexDir(customDir);
                if (Directory.Exists(n)) return n;
            }
            return GetDefaultCodexDir();
        }

        private static bool LooksLikeCodexHome(string dir)
        {
            return Directory.Exists(Path.Combine(dir, "sessions")) || File.Exists(Path.Combine(dir, "auth.json"));
        }

        private class Candidate
        {
            public DateTime EventUtc;
            public DateTime ResetUtc;
            public double? UsedPercent;
            public int WindowMinutes;
        }

        /// <summary>
        /// 优先调用 codex app-server 的 account/rateLimits/read 实时查询（不建会话、不计费、由 Codex 自身管理登录凭据），
        /// 实时接口不可用时再回退本地 rollout 会话快照。仅在有 auth.json 的 Codex 目录中尝试实时接口。
        /// </summary>
        public static CodexQuotaResult ReadLatest(string codexDirOrCustom)
        {
            string dir = ResolveCodexDir(codexDirOrCustom);
            CodexQuotaResult live = null;
            bool hasAuth = false;
            try { hasAuth = Directory.Exists(dir) && File.Exists(Path.Combine(dir, "auth.json")); } catch { }

            if (hasAuth)
            {
                try { live = ReadFromAppServer(dir); } catch (Exception ex) { live = new CodexQuotaResult { Error = "实时接口异常：" + ex.Message, DirectoryPath = dir }; }
                if (live != null && live.Success) return live;
            }

            CodexQuotaResult fallback = ReadFromRollouts(dir);
            if (fallback != null && fallback.Success)
            {
                fallback.IsLive = false;
                fallback.Source = "rollout";
                return fallback;
            }

            if (live != null && live.Error.Length > 0) return live;
            if (fallback != null) return fallback;
            CodexQuotaResult err = new CodexQuotaResult();
            err.Error = "未读取到 Codex 额度（请确认 Codex 已登录 ChatGPT 套餐，或手动选择 Codex 目录）";
            err.DirectoryPath = dir;
            return err;
        }

        private static readonly Regex ReRpcId1 = new Regex("\"id\"\\s*:\\s*1\\b", RegexOptions.Compiled);
        private static readonly Regex ReRpcId2 = new Regex("\"id\"\\s*:\\s*2\\b", RegexOptions.Compiled);

        private static bool IsRpcResponse(string line, Regex idRegex)
        {
            if (string.IsNullOrEmpty(line)) return false;
            if (line.IndexOf("\"method\"", StringComparison.Ordinal) >= 0) return false;
            return idRegex.IsMatch(line);
        }

        private class Launcher
        {
            public string FileName;
            public string Args;
            public override string ToString() { return FileName + " " + Args; }
        }

        private static List<Launcher> FindAppServerLaunchers()
        {
            List<Launcher> list = new List<Launcher>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // 1. 正在运行的桌面版 codex.exe（版本最新、启动已验证）
            try
            {
                foreach (System.Diagnostics.Process p in System.Diagnostics.Process.GetProcessesByName("codex"))
                {
                    try
                    {
                        string path = p.MainModule.FileName;
                        if (!string.IsNullOrEmpty(path) && path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && seen.Add(path))
                            list.Add(new Launcher { FileName = path, Args = "app-server" });
                    }
                    catch { }
                    finally { try { p.Dispose(); } catch { } }
                }
            }
            catch { }

            // 2. 注册表 AppModel 包根目录中的桌面版内置 codex.exe（即使桌面 App 未运行也能找到）
            try
            {
                using (Microsoft.Win32.RegistryKey key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                    @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages"))
                {
                    if (key != null)
                    {
                        foreach (string name in key.GetSubKeyNames())
                        {
                            if (!name.StartsWith("OpenAI.Codex_", StringComparison.OrdinalIgnoreCase)) continue;
                            try
                            {
                                using (Microsoft.Win32.RegistryKey sub = key.OpenSubKey(name))
                                {
                                    if (sub == null) continue;
                                    string root = sub.GetValue("PackageRootFolder") as string;
                                    if (string.IsNullOrEmpty(root)) continue;
                                    string exe = Path.Combine(root, "app", "resources", "codex.exe");
                                    if (File.Exists(exe) && seen.Add(exe))
                                        list.Add(new Launcher { FileName = exe, Args = "app-server" });
                                }
                            }
                            catch { }
                        }
                    }
                }
            }
            catch { }

            // 3. npm 全局安装的原生 codex.exe 与 codex.cmd
            try
            {
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                string npmRoot = Path.Combine(appData, "npm", "node_modules", "@openai", "codex");
                if (Directory.Exists(npmRoot))
                {
                    string[] exes = Directory.GetFiles(npmRoot, "codex.exe", SearchOption.AllDirectories);
                    foreach (string exe in exes)
                    {
                        if (seen.Add(exe)) list.Add(new Launcher { FileName = exe, Args = "app-server" });
                    }
                }
                string cmd = Path.Combine(appData, "npm", "codex.cmd");
                if (File.Exists(cmd) && seen.Add(cmd))
                    list.Add(new Launcher { FileName = "cmd.exe", Args = "/d /s /c \"\"" + cmd + "\" app-server\"" });
            }
            catch { }

            // 4. PATH 中的 codex.exe
            try
            {
                string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
                foreach (string dir in pathEnv.Split(';'))
                {
                    if (string.IsNullOrWhiteSpace(dir)) continue;
                    string exe = Path.Combine(dir.Trim().Trim('"'), "codex.exe");
                    if (File.Exists(exe) && seen.Add(exe))
                        list.Add(new Launcher { FileName = exe, Args = "app-server" });
                }
            }
            catch { }

            return list;
        }

        private static CodexQuotaResult ReadFromAppServer(string codexDir)
        {
            List<Launcher> launchers = FindAppServerLaunchers();
            string lastErr = launchers.Count == 0 ? "未找到 codex 命令行程序（可尝试安装 Codex CLI 或打开 Codex 桌面版）" : "";

            foreach (Launcher l in launchers)
            {
                string responseLine = null;
                bool gotRpcError = false;
                try
                {
                    responseLine = RunRpcQuery(l, codexDir, out lastErr);
                }
                catch (Exception ex) { lastErr = "启动失败：" + ex.Message; }

                if (responseLine != null)
                {
                    CodexQuotaResult res = ParseAppServerJson(responseLine, codexDir);
                    if (res.Success) return res;
                    // 明确的 RPC 业务错误（如未登录）对所有候选程序一致，直接返回原因
                    lastErr = res.Error;
                    gotRpcError = true;
                }
                if (gotRpcError) break;
            }

            CodexQuotaResult fail = new CodexQuotaResult();
            fail.DirectoryPath = codexDir;
            fail.Error = lastErr.Length > 0 ? ("实时接口读取失败：" + lastErr) : "实时接口无响应";
            return fail;
        }

        private static string RunRpcQuery(Launcher launcher, string codexDir, out string error)
        {
            error = "";
            System.Diagnostics.Process p = null;
            Queue<string> lines = new Queue<string>();
            object sync = new object();
            try
            {
                System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo();
                psi.FileName = launcher.FileName;
                psi.Arguments = launcher.Args;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardInput = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = Encoding.UTF8;
                psi.EnvironmentVariables["CODEX_HOME"] = codexDir;

                p = new System.Diagnostics.Process();
                p.StartInfo = psi;
                p.EnableRaisingEvents = false;
                if (!p.Start()) { error = "进程启动失败"; return null; }

                try { p.ErrorDataReceived += delegate { }; p.BeginErrorReadLine(); } catch { }

                System.Threading.Thread reader = new System.Threading.Thread(delegate()
                {
                    try
                    {
                        while (true)
                        {
                            string line = p.StandardOutput.ReadLine();
                            if (line == null) break;
                            lock (sync) { if (lines.Count < 2000) lines.Enqueue(line); }
                        }
                    }
                    catch { }
                });
                reader.IsBackground = true;
                reader.Start();

                System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();

                // 1) initialize 握手
                p.StandardInput.WriteLine("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"clientInfo\":{\"name\":\"quota-widget\",\"title\":\"Quota Widget\",\"version\":\"1.0.0\"}}}");
                p.StandardInput.Flush();

                bool initialized = false;
                while (sw.Elapsed.TotalSeconds < 7)
                {
                    if (p.HasExited) { error = "codex app-server 提前退出"; return null; }
                    string found = null;
                    lock (sync)
                    {
                        foreach (string l in lines) { if (IsRpcResponse(l, ReRpcId1)) { found = l; break; } }
                    }
                    if (found != null)
                    {
                        initialized = true;
                        p.StandardInput.WriteLine("{\"jsonrpc\":\"2.0\",\"method\":\"initialized\",\"params\":{}}");
                        p.StandardInput.WriteLine("{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"account/rateLimits/read\",\"params\":{}}");
                        p.StandardInput.Flush();
                        break;
                    }
                    System.Threading.Thread.Sleep(40);
                }

                if (!initialized) { error = "initialize 握手超时"; return null; }

                // 2) 等待 account/rateLimits/read 响应
                while (sw.Elapsed.TotalSeconds < 20)
                {
                    if (p.HasExited) { error = "codex app-server 提前退出"; return null; }
                    string found = null;
                    lock (sync)
                    {
                        foreach (string l in lines) { if (IsRpcResponse(l, ReRpcId2)) { found = l; break; } }
                    }
                    if (found != null) return found;
                    System.Threading.Thread.Sleep(40);
                }

                error = "account/rateLimits/read 响应超时";
                return null;
            }
            finally
            {
                if (p != null)
                {
                    try { if (!p.HasExited) p.Kill(); } catch { }
                    try { p.Close(); } catch { }
                }
            }
        }

        /// <summary>
        /// 解析 account/rateLimits/read 返回的单行 JSON-RPC 响应，按窗口时长（分钟）识别 5h 与周额度。
        /// </summary>
        public static CodexQuotaResult ParseAppServerJson(string line, string codexDir)
        {
            CodexQuotaResult result = new CodexQuotaResult();
            result.DirectoryPath = codexDir;
            result.IsLive = true;
            result.Source = "app-server";
            result.EventTimeLocal = DateTime.Now;

            if (string.IsNullOrEmpty(line)) { result.Error = "空响应"; return result; }

            string errObj = ExtractJsonObject(line, "error");
            if (errObj != null)
            {
                Match mm = Regex.Match(errObj, "\"message\"\\s*:\\s*\"([^\"]*)\"");
                result.Error = mm.Success ? mm.Groups[1].Value : "Codex 接口返回错误";
                return result;
            }

            string resultObj = ExtractJsonObject(line, "result");
            if (resultObj == null) resultObj = line;

            string rlObj = ExtractJsonObject(resultObj, "rateLimits");
            if (rlObj != null)
            {
                Match lim = Regex.Match(rlObj, "\"limitId\"\\s*:\\s*\"([^\"]*)\"");
                if (lim.Success && !string.Equals(lim.Groups[1].Value, "codex", StringComparison.OrdinalIgnoreCase)) rlObj = null;
            }
            if (rlObj == null)
            {
                string byId = ExtractJsonObject(resultObj, "rateLimitsByLimitId");
                if (byId != null) rlObj = ExtractJsonObject(byId, "codex");
            }

            if (rlObj == null)
            {
                result.Error = "接口未返回套餐限流窗口（若使用 API Key 计费则无套餐额度）";
                return result;
            }

            Candidate bestP = null, bestS = null;
            string pObj = ExtractJsonObject(rlObj, "primary");
            string sObj = ExtractJsonObject(rlObj, "secondary");
            ClassifyWindow(ParseAppWindow(pObj), true, ref bestP, ref bestS);
            ClassifyWindow(ParseAppWindow(sObj), false, ref bestP, ref bestS);

            if (bestP != null) { result.PrimaryResetLocal = bestP.ResetUtc.ToLocalTime(); result.PrimaryUsedPercent = bestP.UsedPercent; }
            if (bestS != null) { result.SecondaryResetLocal = bestS.ResetUtc.ToLocalTime(); result.SecondaryUsedPercent = bestS.UsedPercent; }

            result.Success = result.PrimaryResetLocal.HasValue || result.SecondaryResetLocal.HasValue;
            if (!result.Success) result.Error = "接口返回的窗口缺少有效重置时间";
            return result;
        }

        private static Candidate ParseAppWindow(string objJson)
        {
            if (string.IsNullOrEmpty(objJson)) return null;
            Match rm = Regex.Match(objJson, "\"resetsAt\"\\s*:\\s*(\\d+)");
            if (!rm.Success) return null;
            long sec;
            if (!long.TryParse(rm.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out sec)) return null;
            if (sec > 100000000000L) sec = sec / 1000;
            if (sec < 1577836800L || sec > 4102444800L) return null;

            DateTime resetUtc;
            try { resetUtc = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(sec); }
            catch { return null; }

            Candidate c = new Candidate();
            c.EventUtc = DateTime.UtcNow;
            c.ResetUtc = resetUtc;
            Match wm = Regex.Match(objJson, "\"windowDurationMins\"\\s*:\\s*(\\d+)");
            int mins;
            if (wm.Success && int.TryParse(wm.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out mins)) c.WindowMinutes = mins;

            Match up = Regex.Match(objJson, "\"usedPercent\"\\s*:\\s*(-?[0-9]+(?:\\.[0-9]+)?)");
            double pct;
            if (up.Success && double.TryParse(up.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out pct)) c.UsedPercent = pct;
            return c;
        }

        // 提取指定键对应的完整 JSON 对象（按花括号配对，忽略字符串内的括号）
        private static string ExtractJsonObject(string json, string key)
        {
            if (string.IsNullOrEmpty(json)) return null;
            string token = "\"" + key + "\"";
            int idx = json.IndexOf(token, StringComparison.Ordinal);
            if (idx < 0) return null;
            int colon = json.IndexOf(':', idx + token.Length);
            if (colon < 0) return null;
            int p = colon + 1;
            while (p < json.Length && char.IsWhiteSpace(json[p])) p++;
            if (p >= json.Length || json[p] != '{') return null;

            int depth = 0; bool inStr = false, esc = false;
            for (int i = p; i < json.Length; i++)
            {
                char c = json[i];
                if (inStr)
                {
                    if (esc) esc = false;
                    else if (c == '\\') esc = true;
                    else if (c == '"') inStr = false;
                    continue;
                }
                if (c == '"') { inStr = true; continue; }
                if (c == '{') depth++;
                else if (c == '}')
                {
                    depth--;
                    if (depth == 0) return json.Substring(p, i - p + 1);
                }
            }
            return null;
        }

        private static CodexQuotaResult ReadFromRollouts(string codexDirOrCustom)
        {
            CodexQuotaResult result = new CodexQuotaResult();
            string dir = ResolveCodexDir(codexDirOrCustom);
            result.DirectoryPath = dir;

            if (!Directory.Exists(dir))
            {
                result.Error = "未找到 Codex 目录：" + dir;
                return result;
            }

            try
            {
                List<FileInfo> files = CollectRolloutFiles(dir);
                Candidate bestPrimary = null;
                Candidate bestSecondary = null;

                foreach (FileInfo fi in files)
                {
                    List<Candidate> primaryCandidates = new List<Candidate>();
                    List<Candidate> secondaryCandidates = new List<Candidate>();
                    ScanFileTail(fi, primaryCandidates, secondaryCandidates);

                    if (primaryCandidates.Count > 0)
                    {
                        Candidate top = primaryCandidates[primaryCandidates.Count - 1];
                        if (bestPrimary == null || top.EventUtc > bestPrimary.EventUtc) bestPrimary = top;
                    }
                    if (secondaryCandidates.Count > 0)
                    {
                        Candidate top = secondaryCandidates[secondaryCandidates.Count - 1];
                        if (bestSecondary == null || top.EventUtc > bestSecondary.EventUtc) bestSecondary = top;
                    }
                }

                // 若 5h 与周来自不同记录，仍各自取最新；记录时间取两者中较新者
                if (bestPrimary == null && bestSecondary == null)
                {
                    result.Error = "在该目录的会话记录里没有找到 Codex 限流信息（请先用 Codex 官方模型对话一次后再试）";
                    return result;
                }

                if (bestPrimary != null && bestPrimary.ResetUtc != DateTime.MinValue)
                    result.PrimaryResetLocal = bestPrimary.ResetUtc.ToLocalTime();
                if (bestSecondary != null && bestSecondary.ResetUtc != DateTime.MinValue)
                    result.SecondaryResetLocal = bestSecondary.ResetUtc.ToLocalTime();

                if (bestPrimary != null) result.PrimaryUsedPercent = bestPrimary.UsedPercent;
                if (bestSecondary != null) result.SecondaryUsedPercent = bestSecondary.UsedPercent;

                DateTime latestEvent = DateTime.MinValue;
                if (bestPrimary != null) latestEvent = bestPrimary.EventUtc;
                if (bestSecondary != null && bestSecondary.EventUtc > latestEvent) latestEvent = bestSecondary.EventUtc;
                result.EventTimeLocal = latestEvent == DateTime.MinValue ? DateTime.MinValue : latestEvent.ToLocalTime();

                result.Success = result.PrimaryResetLocal.HasValue || result.SecondaryResetLocal.HasValue;
                if (!result.Success) result.Error = "未找到有效的刷新时间戳";
                return result;
            }
            catch (Exception ex)
            {
                result.Success = false;
                result.Error = "读取 Codex 数据失败：" + ex.Message;
                return result;
            }
        }

        private static List<FileInfo> CollectRolloutFiles(string dir)
        {
            List<FileInfo> all = new List<FileInfo>();
            string[] subdirs = new string[] { "sessions", "archived_sessions", "" };
            foreach (string sub in subdirs)
            {
                try
                {
                    string target = sub.Length == 0 ? dir : Path.Combine(dir, sub);
                    if (!Directory.Exists(target)) continue;
                    SearchOption opt = sub.Length == 0 ? SearchOption.TopDirectoryOnly : SearchOption.AllDirectories;
                    string pattern = sub.Length == 0 ? "rollout-*.jsonl" : "rollout-*.jsonl";
                    foreach (string f in Directory.GetFiles(target, pattern, opt))
                    {
                        all.Add(new FileInfo(f));
                    }
                    // 根目录下兼容非 rollout- 前缀 jsonl
                    if (sub.Length == 0)
                    {
                        foreach (string f in Directory.GetFiles(dir, "*.jsonl", SearchOption.TopDirectoryOnly))
                        {
                            FileInfo info = new FileInfo(f);
                            bool exists = false;
                            foreach (FileInfo x in all) { if (x.FullName == info.FullName) { exists = true; break; } }
                            if (!exists) all.Add(info);
                        }
                    }
                }
                catch { }
            }

            all.Sort(delegate(FileInfo a, FileInfo b)
            {
                int c = b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc);
                if (c != 0) return c;
                return string.CompareOrdinal(b.FullName, a.FullName);
            });

            if (all.Count > MaxFilesToScan) all.RemoveRange(MaxFilesToScan, all.Count - MaxFilesToScan);
            return all;
        }

        private static void ScanFileTail(FileInfo fi, List<Candidate> primaries, List<Candidate> secondaries)
        {
            string text;
            try
            {
                using (FileStream fs = new FileStream(fi.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    long len = Math.Min((long)TailBytesToRead, fs.Length);
                    if (len <= 0) return;
                    fs.Seek(-len, SeekOrigin.End);
                    byte[] buf = new byte[len];
                    int readTotal = 0;
                    while (readTotal < len)
                    {
                        int r = fs.Read(buf, readTotal, (int)len - readTotal);
                        if (r <= 0) break;
                        readTotal += r;
                    }
                    text = Encoding.UTF8.GetString(buf, 0, readTotal);
                }
            }
            catch { return; }

            // 分块处理避免一次性拆超大字符串：按换行分割，从后往前找最新一条 rate_limits
            string[] lines = text.Split('\n');
            Candidate bestP = null;
            Candidate bestS = null;
            for (int i = lines.Length - 1; i >= 0; i--)
            {
                string line = lines[i];
                if (line.IndexOf("\"rate_limits\"", StringComparison.Ordinal) < 0) continue;
                if (line.IndexOf("\"resets_at\"", StringComparison.Ordinal) < 0) continue;

                Match lidMatch = ReLimitId.Match(line);
                string limitId = lidMatch.Success ? lidMatch.Groups[1].Value : "";
                if (limitId.Length > 0 && !string.Equals(limitId, "codex", StringComparison.OrdinalIgnoreCase))
                    continue;

                DateTime eventUtc = fi.LastWriteTimeUtc;
                Match tsMatch = ReTimestamp.Match(line);
                if (tsMatch.Success)
                {
                    DateTimeOffset dto;
                    if (DateTimeOffset.TryParse(tsMatch.Groups[1].Value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out dto))
                        eventUtc = dto.UtcDateTime;
                }

                Match mp = RePrimary.Match(line);
                if (mp.Success)
                {
                    Candidate c = ParseWindow(mp.Groups[1].Value, eventUtc);
                    ClassifyWindow(c, true, ref bestP, ref bestS);
                }
                Match ms = ReSecondary.Match(line);
                if (ms.Success)
                {
                    Candidate c = ParseWindow(ms.Groups[1].Value, eventUtc);
                    ClassifyWindow(c, false, ref bestP, ref bestS);
                }
                if (bestP != null && bestS != null)
                {
                    primaries.Add(bestP);
                    secondaries.Add(bestS);
                    return;
                }
            }
            if (bestP != null) primaries.Add(bestP);
            if (bestS != null) secondaries.Add(bestS);
        }

        // 按窗口长度分类：0 < window_minutes <= 720 视为 5h 窗口，>= 1000 视为周窗口。
        // Pro 及以上套餐没有 5h 窗口，周窗口可能直接出现在 primary 槽位中。
        private static void ClassifyWindow(Candidate c, bool fromPrimarySlot, ref Candidate bestP, ref Candidate bestS)
        {
            if (c == null || c.WindowMinutes < 0) return;
            bool isShort;
            if (c.WindowMinutes > 0 && c.WindowMinutes <= 720) isShort = true;
            else if (c.WindowMinutes >= 1000) isShort = false;
            else isShort = fromPrimarySlot;

            if (isShort) { if (bestP == null) bestP = c; }
            else { if (bestS == null) bestS = c; }
        }

        private static Candidate ParseWindow(string objJson, DateTime eventUtc)
        {
            Match rm = ReResetsAt.Match(objJson);
            if (!rm.Success) return null;
            long sec;
            if (!long.TryParse(rm.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out sec)) return null;
            if (sec > 100000000000L) sec = sec / 1000; // 毫秒时间戳兼容
            if (sec < 1577836800L || sec > 4102444800L) return null; // 2020-01-01 ~ 2100-01-01

            DateTime resetUtc;
            try
            {
                resetUtc = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(sec);
            }
            catch { return null; }

            Candidate c = new Candidate();
            c.EventUtc = eventUtc;
            c.ResetUtc = resetUtc;
            c.WindowMinutes = 0;

            Match wm = ReWindowMin.Match(objJson);
            int mins;
            if (wm.Success && int.TryParse(wm.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out mins))
                c.WindowMinutes = mins;

            Match up = ReUsedPct.Match(objJson);
            double pct;
            if (up.Success && double.TryParse(up.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out pct))
                c.UsedPercent = pct;

            return c;
        }
    }
}
