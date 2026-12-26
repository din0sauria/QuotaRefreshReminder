using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace QuotaRefreshReminder
{
    public static class QuotaKinds
    {
        public const string FiveHour = "fiveHour";
        public const string Weekly = "weekly";
        public const string Dot = "dot";

        public static string TitleOf(string id)
        {
            if (id == Weekly) return "周额度";
            if (id == Dot) return "dot 额度";
            return "5小时额度";
        }

        public static long PeriodSeconds(string id)
        {
            if (id == Weekly) return 7L * 24L * 3600L;
            if (id == Dot) return 24L * 3600L;
            return 5L * 3600L;
        }
    }

    [DataContract]
    public class QuotaItem
    {
        [DataMember(Order = 1)]
        public string Id { get; set; }

        [DataMember(Order = 2)]
        public long TargetUtcTicks { get; set; }

        [DataMember(Order = 3)]
        public bool AutoAdvance { get; set; }

        [DataMember(Order = 4)]
        public bool NotifyEnabled { get; set; }

        [DataMember(Order = 5)]
        public long LastNotifiedTargetTicks { get; set; }

        [DataMember(Order = 6)]
        public double? QuotaRemainingPercent { get; set; }

        [DataMember(Order = 7)]
        public long QuotaPercentEventTicks { get; set; }

        public QuotaItem()
        {
            Id = QuotaKinds.FiveHour;
            NotifyEnabled = true;
        }

        public DateTime GetTargetLocal()
        {
            return new DateTime(TargetUtcTicks, DateTimeKind.Utc).ToLocalTime();
        }

        public void SetTargetLocal(DateTime localTime)
        {
            DateTime local = localTime.Kind == DateTimeKind.Local
                ? localTime
                : new DateTime(localTime.Ticks, DateTimeKind.Local);
            TargetUtcTicks = local.ToUniversalTime().Ticks;
        }

        public static QuotaItem CreateDefault(string id, DateTime nowLocal)
        {
            QuotaItem item = new QuotaItem();
            item.Id = id;
            item.AutoAdvance = true;
            item.NotifyEnabled = true;
            item.LastNotifiedTargetTicks = 0;

            if (id == QuotaKinds.Weekly)
            {
                item.SetTargetLocal(TimeInputParser.NextWeeklyOccurrence(nowLocal, DayOfWeek.Monday, new TimeSpan(8, 0, 0)));
            }
            else if (id == QuotaKinds.Dot)
            {
                item.SetTargetLocal(nowLocal.Date.AddDays(1)); // 明日 00:00
            }
            else
            {
                item.SetTargetLocal(nowLocal.AddHours(5));
            }
            return item;
        }
    }

    [DataContract]
    public class WidgetSettings
    {
        [DataMember(Order = 1)]
        public double X { get; set; }

        [DataMember(Order = 2)]
        public double Y { get; set; }

        [DataMember(Order = 3)]
        public bool Compact { get; set; }

        [DataMember(Order = 4)]
        public bool Topmost { get; set; }

        [DataMember(Order = 5)]
        public bool DarkTheme { get; set; }

        [DataMember(Order = 6)]
        public int AcrylicAlpha { get; set; }

        [DataMember(Order = 7)]
        public bool SoundEnabled { get; set; }

        [DataMember(Order = 8)]
        public List<QuotaItem> Items { get; set; }

        [DataMember(Order = 9)]
        public string CodexDir { get; set; }

        [DataMember(Order = 10)]
        public bool CodexAutoSyncOff { get; set; }

        [DataMember(Order = 11)]
        public long CodexLastEventTicks { get; set; }

        [DataMember(Order = 12)]
        public bool FiveHourHidden { get; set; }

        [DataMember(Order = 13)]
        public bool DotHidden { get; set; }

        public WidgetSettings()
        {
            X = -1;
            Y = -1;
            Compact = false;
            Topmost = true;
            DarkTheme = true;
            AcrylicAlpha = 172;
            SoundEnabled = true;
            Items = new List<QuotaItem>();
        }

        public static WidgetSettings CreateDefault(DateTime nowLocal)
        {
            WidgetSettings s = new WidgetSettings();
            s.Items.Add(QuotaItem.CreateDefault(QuotaKinds.FiveHour, nowLocal));
            s.Items.Add(QuotaItem.CreateDefault(QuotaKinds.Weekly, nowLocal));
            s.Items.Add(QuotaItem.CreateDefault(QuotaKinds.Dot, nowLocal));
            return s;
        }

        public QuotaItem GetItem(string id)
        {
            foreach (QuotaItem item in Items)
            {
                if (item.Id == id) return item;
            }
            QuotaItem created = QuotaItem.CreateDefault(id, DateTime.Now);
            Items.Add(created);
            return created;
        }

        public void EnsureComplete(DateTime nowLocal)
        {
            if (Items == null) Items = new List<QuotaItem>();
            string[] ids = new string[] { QuotaKinds.FiveHour, QuotaKinds.Weekly, QuotaKinds.Dot };
            foreach (string id in ids)
            {
                QuotaItem found = null;
                foreach (QuotaItem it in Items)
                {
                    if (it.Id == id) { found = it; break; }
                }
                if (found == null)
                {
                    Items.Add(QuotaItem.CreateDefault(id, nowLocal));
                }
            }
            if (AcrylicAlpha < 60) AcrylicAlpha = 60;
            if (AcrylicAlpha > 255) AcrylicAlpha = 255;
        }
    }

    public static class CountdownEngine
    {
        public static DateTime AdvanceOnce(QuotaItem item, DateTime baseLocal)
        {
            item.QuotaRemainingPercent = null;
            item.QuotaPercentEventTicks = 0;
            if (item.Id == QuotaKinds.FiveHour)
            {
                // 定时每 5 小时：精确按 5 小时间隔顺延
                DateTime nextUtc = new DateTime(item.TargetUtcTicks, DateTimeKind.Utc).AddHours(5);
                item.TargetUtcTicks = nextUtc.Ticks;
                return nextUtc.ToLocalTime();
            }
            // 周额度与 dot 每日额度按本地时钟顺延，保持刷新时分不变
            DateTime localTarget = item.GetTargetLocal();
            DateTime nextLocal = item.Id == QuotaKinds.Dot
                ? localTarget.AddDays(1)
                : localTarget.AddDays(7);
            item.SetTargetLocal(nextLocal);
            return nextLocal;
        }

        public static DateTime RestartFromNow(QuotaItem item, DateTime nowLocal)
        {
            DateTime newTarget;
            if (item.Id == QuotaKinds.Dot)
            {
                TimeSpan timeOfDay = item.GetTargetLocal().TimeOfDay;
                if (timeOfDay == TimeSpan.Zero) timeOfDay = TimeSpan.FromHours(8);
                newTarget = nowLocal.Date.Add(timeOfDay);
                if (newTarget <= nowLocal) newTarget = newTarget.AddDays(1);
            }
            else if (item.Id == QuotaKinds.Weekly)
            {
                newTarget = nowLocal.AddDays(7);
            }
            else
            {
                newTarget = nowLocal.AddHours(5);
            }
            item.SetTargetLocal(newTarget);
            item.QuotaRemainingPercent = null;
            item.QuotaPercentEventTicks = 0;
            return newTarget;
        }

        // 返回：0 正常倒计时中；1 本次 Tick 触发了刷新（顺延或停在已刷新状态）
        public static int Tick(QuotaItem item, DateTime nowLocal, out bool shouldNotify)
        {
            shouldNotify = false;
            DateTime targetLocal = item.GetTargetLocal();
            if (targetLocal > nowLocal) return 0;

            bool changed = false;
            if (item.LastNotifiedTargetTicks != item.TargetUtcTicks)
            {
                item.LastNotifiedTargetTicks = item.TargetUtcTicks;
                shouldNotify = item.NotifyEnabled;
            }

            if (item.AutoAdvance)
            {
                DateTime nextLocal = targetLocal;
                int guard = 0;
                while (nextLocal <= nowLocal && guard < 200000)
                {
                    nextLocal = AdvanceOnce(item, nextLocal);
                    guard++;
                }
                if (guard >= 200000)
                {
                    // 极端兜底：保证落在未来
                    item.TargetUtcTicks = nowLocal.ToUniversalTime().AddSeconds(QuotaKinds.PeriodSeconds(item.Id)).Ticks;
                }
                changed = true;
            }
            return changed ? 1 : 0;
        }
    }

    public static class SettingsStore
    {
        public static string SettingsDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "QuotaRefreshReminder"); }
        }

        public static string SettingsPath
        {
            get { return Path.Combine(SettingsDir, "settings.json"); }
        }

        private static readonly object Sync = new object();

        public static WidgetSettings Load(DateTime nowLocal)
        {
            lock (Sync)
            {
                try
                {
                    if (File.Exists(SettingsPath))
                    {
                        using (FileStream fs = File.OpenRead(SettingsPath))
                        {
                            DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(WidgetSettings));
                            WidgetSettings loaded = ser.ReadObject(fs) as WidgetSettings;
                            if (loaded != null)
                            {
                                loaded.EnsureComplete(nowLocal);
                                return loaded;
                            }
                        }
                    }
                }
                catch
                {
                    // 损坏时备份并回退默认配置
                    try { File.Copy(SettingsPath, SettingsPath + ".bak", true); }
                    catch { }
                }
                return WidgetSettings.CreateDefault(nowLocal);
            }
        }

        public static void Save(WidgetSettings settings)
        {
            lock (Sync)
            {
                Directory.CreateDirectory(SettingsDir);
                string tmp = SettingsPath + ".tmp";
                using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(WidgetSettings));
                    ser.WriteObject(fs, settings);
                    fs.Flush(true);
                }
                if (File.Exists(SettingsPath))
                {
                    File.Copy(tmp, SettingsPath, true);
                    File.Delete(tmp);
                }
                else
                {
                    File.Move(tmp, SettingsPath);
                }
            }
        }
    }

    public static class StartupHelper
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "QuotaRefreshReminder";

        public static bool IsEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue(ValueName);
                    if (val == null) return false;
                    string exe = (string)val;
                    return exe.IndexOf("QuotaWidget.exe", StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
            catch { return false; }
        }

        public static void SetEnabled(bool enabled, string exePath)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKeyPath))
            {
                if (key == null) return;
                if (enabled)
                {
                    key.SetValue(ValueName, "\"" + exePath + "\"", RegistryValueKind.String);
                }
                else
                {
                    key.DeleteValue(ValueName, false);
                }
            }
        }
    }

    public static class TimeInputParser
    {
        private static readonly CultureInfo ZhCn = CultureInfo.GetCultureInfo("zh-CN");

        public static DateTime NextWeeklyOccurrence(DateTime nowLocal, DayOfWeek weekday, TimeSpan timeOfDay)
        {
            DateTime candidate = nowLocal.Date.Add(timeOfDay);
            int diff = ((int)weekday - (int)nowLocal.DayOfWeek + 7) % 7;
            candidate = candidate.AddDays(diff);
            while (candidate <= nowLocal.AddSeconds(3))
            {
                candidate = candidate.AddDays(7);
            }
            return candidate;
        }

        public static DateTime NextFiveHourSlot(DateTime nowLocal)
        {
            int[] slots = new int[] { 0, 5, 10, 15, 20 };
            foreach (int h in slots)
            {
                DateTime t = nowLocal.Date.AddHours(h);
                if (t > nowLocal.AddSeconds(3)) return t;
            }
            return nowLocal.Date.AddDays(1);
        }

        public static string NextWeekdayLabel(int weekdayIndex)
        {
            switch (weekdayIndex % 7)
            {
                case 0: return "周日";
                case 1: return "周一";
                case 2: return "周二";
                case 3: return "周三";
                case 4: return "周四";
                case 5: return "周五";
                case 6: return "周六";
            }
            return "周一";
        }

        public static bool TryParseClock(string raw, DateTime nowLocal, out DateTime result, out string error)
        {
            result = DateTime.MinValue;
            error = null;
            if (string.IsNullOrWhiteSpace(raw))
            {
                error = "请输入刷新时间或剩余时长";
                return false;
            }

            string s = raw.Trim()
                .Replace('：', ':')
                .Replace('　', ' ')
                .Replace('，', ',')
                .Replace(" ", " ");

            // 相对剩余时间写法：如 “2小时后”、“+3小时”、“90分钟后”
            if (s.StartsWith("+") || s.EndsWith("后") || Regex.IsMatch(s, @"^\d+(\.\d+)?\s*(小时|分钟|分|h|m)后?$", RegexOptions.IgnoreCase))
            {
                string durText = s.TrimStart('+');
                if (durText.EndsWith("后")) durText = durText.Substring(0, durText.Length - 1);
                TimeSpan ts;
                if (TryParseDurationText(durText, out ts))
                {
                    result = nowLocal.Add(ts);
                    return true;
                }
            }

            // 纯时间 HH:mm[:ss]
            Match pureTime = Regex.Match(s, @"^(\d{1,2}):(\d{1,2})(?::(\d{1,2}))?$");
            if (pureTime.Success)
            {
                int h = int.Parse(pureTime.Groups[1].Value, CultureInfo.InvariantCulture);
                int m = int.Parse(pureTime.Groups[2].Value, CultureInfo.InvariantCulture);
                int sec = pureTime.Groups[3].Success ? int.Parse(pureTime.Groups[3].Value, CultureInfo.InvariantCulture) : 0;
                if (!ValidTime(h, m, sec))
                {
                    error = "时间格式不正确，请检查小时（0-23）与分钟（0-59）";
                    return false;
                }
                DateTime t = nowLocal.Date.AddHours(h).AddMinutes(m).AddSeconds(sec);
                if (t <= nowLocal.AddSeconds(3)) t = t.AddDays(1);
                result = t;
                return true;
            }

            // 关键词相对日期
            bool hasRelativeDay = false;
            bool eveningHint = raw.Contains("晚上") || raw.Contains("下午") || raw.Contains("今晚") || raw.Contains("傍晚");
            int dayOffset = 0;
            string[] relWords = new string[] { "大后天", "后天", "明天", "明日", "今晚", "今天", "今日" };
            foreach (string w in relWords)
            {
                if (s.Contains(w))
                {
                    hasRelativeDay = true;
                    if (w == "大后天") dayOffset = 3;
                    else if (w == "后天") dayOffset = 2;
                    else if (w == "明天" || w == "明日") dayOffset = 1;
                    else dayOffset = 0;
                    s = s.Replace(w, " ");
                    break;
                }
            }

            // 下午/晚上 修饰符
            string[] periodWords = new string[] { "下午", "晚上", "傍晚" };
            foreach (string pw in periodWords)
            {
                if (s.Contains(pw)) { s = s.Replace(pw, " "); break; }
            }

            // 周几关键词（支持“下周一”）
            int targetDow = -1;
            bool nextWeekKeyword = false;
            Match wk = Regex.Match(s, @"(下)?\s*(?:周|星期|礼拜)\s*([一二三四五六日天1-7])");
            if (wk.Success)
            {
                nextWeekKeyword = wk.Groups[1].Success;
                targetDow = ParseWeekdayChar(wk.Groups[2].Value[0]);
                s = s.Remove(wk.Index, wk.Length);
            }

            s = Regex.Replace(s, @"\s+", " ").Trim();

            // 仅写周几或日期 + 时间组合
            TimeSpan parsedTimeOfDay;
            bool timeSpecified = TryExtractTrailingTime(ref s, eveningHint, out parsedTimeOfDay);

            DateTime baseDate = DateTime.MinValue;
            bool hasExplicitYear = false;

            if (hasRelativeDay)
            {
                baseDate = nowLocal.Date.AddDays(dayOffset);
            }
            else if (targetDow >= 0)
            {
                DateTime probe = nowLocal.Date;
                for (int i = 0; i < 8; i++)
                {
                    if ((int)probe.DayOfWeek == targetDow) break;
                    probe = probe.AddDays(1);
                }
                baseDate = probe;
            }
            else if (s.Length > 0)
            {
                hasExplicitYear = s.Contains("年") || Regex.IsMatch(s, @"\b(20\d{2}|19\d{2})\b");
                string normalized = NormalizeDateText(s, nowLocal.Year, out hasExplicitYear);
                // NormalizeDateText 可能补全年份，因此以原始输入是否含年份为准
                bool dummyYear;
                DateTime parsed;
                if (!TryParseDateFlexible(normalized, nowLocal.Year, out parsed, out dummyYear))
                {
                    error = "无法识别日期，可尝试：20:30、明天 08:00、周一 09:30、12-29 08:00";
                    return false;
                }
                baseDate = parsed.Date;
            }
            else if (timeSpecified)
            {
                baseDate = nowLocal.Date;
            }
            else
            {
                error = "请输入刷新时间，例如 20:30 或 明天 08:00";
                return false;
            }

            if (!timeSpecified)
            {
                // 没写时间时默认 08:00
                parsedTimeOfDay = new TimeSpan(8, 0, 0);
            }

            DateTime candidate = baseDate.Add(parsedTimeOfDay);

            if (targetDow >= 0 && !hasRelativeDay)
            {
                candidate = NextWeeklyOccurrence(nowLocal, (DayOfWeek)targetDow, parsedTimeOfDay);
                if (nextWeekKeyword)
                {
                    DateTime mondayThisWeek = nowLocal.Date.AddDays(-(((int)nowLocal.DayOfWeek + 6) % 7));
                    DateTime mondayNextWeek = mondayThisWeek.AddDays(7);
                    if (candidate.Date < mondayNextWeek) candidate = candidate.AddDays(7);
                }
            }
            else if (candidate <= nowLocal.AddSeconds(3))
            {
                if (!hasRelativeDay && targetDow < 0 && !hasExplicitYear)
                {
                    // 只有月-日或时分时，自动顺延到下一次未来时间
                    if (s.Length > 0 && !pureTime.Success)
                    {
                        if (s.IndexOf('-') >= 0 || s.IndexOf('/') >= 0 || s.IndexOf('月') >= 0)
                        {
                            candidate = candidate.AddYears(1);
                        }
                        else
                        {
                            candidate = candidate.AddDays(1);
                        }
                    }
                    else
                    {
                        candidate = candidate.AddDays(1);
                    }
                }
            }

            if (candidate <= nowLocal.AddSeconds(3))
            {
                error = "这个时间已经过去了，请输入未来的刷新时间（或勾选明日/下周日期）";
                return false;
            }

            result = candidate;
            return true;
        }

        private static string NormalizeDateText(string s, int currentYear, out bool hasExplicitYear)
        {
            hasExplicitYear = s.Contains("年") || Regex.IsMatch(s, @"\b(20\d{2}|19\d{2})\b");
            string t = s.Replace("年", "-").Replace("月", "-").Replace("日", " ").Replace("/", "-").Replace(".", "-");
            t = Regex.Replace(t, @"\s+", " ").Trim();
            t = t.Replace("T", " ");
            // 形如 MM-DD HH:mm 时补上年份，避免不同区域解析差异
            Match md = Regex.Match(t, @"^(\d{1,2})-(\d{1,2})(?:\s+(.*))?$");
            if (md.Success && !hasExplicitYear)
            {
                string rest = md.Groups[3].Success ? " " + md.Groups[3].Value : "";
                t = currentYear + "-" + int.Parse(md.Groups[1].Value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture)
                    + "-" + int.Parse(md.Groups[2].Value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture) + rest;
            }
            return t;
        }

        private static bool TryParseDateFlexible(string normalized, int currentYear, out DateTime result, out bool hasExplicitYear)
        {
            hasExplicitYear = Regex.IsMatch(normalized, @"\b(20\d{2}|19\d{2})\b");
            string[] formats = new string[]
            {
                "yyyy-M-d H:mm", "yyyy-M-d H:mm:ss", "yyyy-M-d",
                "yyyy/M/d H:mm", "yyyy-M-d H:mm tt", "yyyy-M-d h:mm tt",
                "M-d H:mm", "M-d"
            };
            CultureInfo inv = CultureInfo.InvariantCulture;
            if (DateTime.TryParseExact(normalized, formats, inv, DateTimeStyles.AllowWhiteSpaces, out result))
            {
                return true;
            }
            return DateTime.TryParse(normalized, ZhCn, DateTimeStyles.AllowWhiteSpaces, out result)
                || DateTime.TryParse(normalized, inv, DateTimeStyles.AllowWhiteSpaces, out result);
        }

        private static bool TryExtractTrailingTime(ref string s, bool eveningHint, out TimeSpan timeOfDay)
        {
            timeOfDay = TimeSpan.Zero;
            Match m = Regex.Match(s, @"(\d{1,2}:\d{1,2}(?::\d{1,2})?)\s*$");
            int h = 0, min = 0, sec = 0;
            int startIndex = -1;
            if (m.Success)
            {
                string[] parts = m.Groups[1].Value.Split(':');
                h = int.Parse(parts[0], CultureInfo.InvariantCulture);
                min = int.Parse(parts[1], CultureInfo.InvariantCulture);
                sec = parts.Length > 2 ? int.Parse(parts[2], CultureInfo.InvariantCulture) : 0;
                startIndex = m.Index;
            }
            else
            {
                Match cn = Regex.Match(s, @"(\d{1,2})\s*点(?:\s*(\d{1,2})\s*分?|半)?\s*$");
                if (cn.Success)
                {
                    h = int.Parse(cn.Groups[1].Value, CultureInfo.InvariantCulture);
                    if (cn.Value.Contains("半")) min = 30;
                    else if (cn.Groups[2].Success) min = int.Parse(cn.Groups[2].Value, CultureInfo.InvariantCulture);
                    startIndex = cn.Index;
                }
            }

            if (startIndex < 0) return false;
            if (eveningHint && h < 12) h += 12;
            if (!ValidTime(h, min, sec)) return false;
            timeOfDay = new TimeSpan(h, min, sec);
            s = s.Substring(0, startIndex).Trim();
            return true;
        }

        private static bool ValidTime(int h, int m, int s)
        {
            return h >= 0 && h < 24 && m >= 0 && m < 60 && s >= 0 && s < 60;
        }

        private static int ParseWeekdayChar(char c)
        {
            switch (c)
            {
                case '一': return 1;
                case '二': return 2;
                case '三': return 3;
                case '四': return 4;
                case '五': return 5;
                case '六': return 6;
                case '日':
                case '天': return 0;
                default:
                    int n = (c - '0');
                    return n == 7 ? 0 : n;
            }
        }

        public static bool TryParseDurationText(string raw, out TimeSpan duration)
        {
            duration = TimeSpan.Zero;
            if (string.IsNullOrWhiteSpace(raw)) return false;
            string s = raw.Trim().ToLowerInvariant().Replace('：', ':');

            MatchCollection matches = Regex.Matches(s, @"(\d+(?:\.\d+)?)\s*(天|日|days?|d|小时|hrs?|h|分钟|分|mins?|m|秒|secs?|s)");
            double totalSeconds = 0;
            foreach (Match m in matches)
            {
                double val = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                string unit = m.Groups[2].Value;
                if (unit == "天" || unit == "日" || unit.StartsWith("d")) totalSeconds += val * 86400;
                else if (unit == "小时" || unit.StartsWith("h")) totalSeconds += val * 3600;
                else if (unit == "分钟" || unit == "分" || unit.StartsWith("m")) totalSeconds += val * 60;
                else totalSeconds += val;
            }

            if (matches.Count == 0)
            {
                // 支持 4:30（时:分）或 1:30:00
                Match colon = Regex.Match(s, @"^(\d+):(\d{1,2})(?::(\d{1,2}))?$");
                if (colon.Success)
                {
                    int h = int.Parse(colon.Groups[1].Value, CultureInfo.InvariantCulture);
                    int m = int.Parse(colon.Groups[2].Value, CultureInfo.InvariantCulture);
                    int sec = colon.Groups[3].Success ? int.Parse(colon.Groups[3].Value, CultureInfo.InvariantCulture) : 0;
                    totalSeconds = h * 3600 + m * 60 + sec;
                }
                else
                {
                    double mins;
                    if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out mins))
                    {
                        totalSeconds = mins * 60; // 纯数字默认分钟
                    }
                }
            }

            if (totalSeconds <= 0 || totalSeconds > 366 * 86400) return false;
            duration = TimeSpan.FromSeconds(totalSeconds);
            return true;
        }

        public static string FormatCountdown(long secondsLeft, bool compactDays)
        {
            if (secondsLeft < 0) secondsLeft = 0;
            long days = secondsLeft / 86400;
            long hours = (secondsLeft % 86400) / 3600;
            long mins = (secondsLeft % 3600) / 60;
            long secs = secondsLeft % 60;

            if (days > 0)
            {
                if (compactDays) return string.Format(CultureInfo.InvariantCulture, "{0}d {1:00}:{2:00}", days, hours, mins);
                return string.Format(CultureInfo.InvariantCulture, "{0}d {1:00}:{2:00}:{3:00}", days, hours, mins, secs);
            }
            return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}:{2:00}", hours, mins, secs);
        }

        public static string FormatDurationHuman(TimeSpan span)
        {
            long totalMins = (long)Math.Round(span.TotalMinutes);
            if (totalMins <= 0) totalMins = 1;
            long d = totalMins / 1440;
            long h = (totalMins % 1440) / 60;
            long m = totalMins % 60;
            List<string> parts = new List<string>();
            if (d > 0) parts.Add(d + "天");
            if (h > 0) parts.Add(h + "小时");
            if (m > 0 || parts.Count == 0) parts.Add(m + "分钟");
            return string.Join(" ", parts.ToArray());
        }

        public static string FormatSmartDateTime(DateTime dt, DateTime now)
        {
            string prefix;
            if (dt.Date == now.Date) prefix = "今天";
            else if (dt.Date == now.Date.AddDays(1)) prefix = "明天";
            else if (dt.Date == now.Date.AddDays(2)) prefix = "后天";
            else prefix = dt.ToString("M月d日 ") + NextWeekdayLabel((int)dt.DayOfWeek);
            return prefix + " " + dt.ToString("HH:mm", CultureInfo.InvariantCulture);
        }

        public static string FormatCardInfo(QuotaItem item, DateTime now)
        {
            DateTime target = item.GetTargetLocal();
            if (item.Id == QuotaKinds.Dot)
            {
                if (item.AutoAdvance) return "每天 " + target.ToString("HH:mm") + " 刷新";
            }
            else if (item.Id == QuotaKinds.Weekly && item.AutoAdvance)
            {
                return NextWeekdayLabel((int)target.DayOfWeek) + " " + target.ToString("HH:mm") + " 刷新";
            }

            string when = FormatSmartDateTime(target, now);
            return when + " 刷新";
        }
    }
}
