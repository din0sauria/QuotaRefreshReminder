using System;
using System.Collections.Generic;
using System.IO;
using QuotaRefreshReminder;

public static class LogicTests
{
    private static int _passed = 0;
    private static readonly List<string> Failures = new List<string>();

    private static void Assert(bool cond, string name, string detail)
    {
        if (cond) { _passed++; }
        else { Failures.Add(name + " -> " + detail); }
    }

    private static DateTime Local(long utcTicks)
    {
        return new DateTime(utcTicks, DateTimeKind.Utc).ToLocalTime();
    }

    public static int Main()
    {
        DateTime now = new DateTime(2026, 12, 26, 17, 45, 0, DateTimeKind.Local); // 周六
        DateTime r; string err;

        Assert(TimeInputParser.TryParseClock("20:30", now, out r, out err) && r == new DateTime(2026, 12, 26, 20, 30, 0), "20:30 today", r.ToString());
        Assert(TimeInputParser.TryParseClock("09:15", now, out r, out err) && r == new DateTime(2026, 12, 27, 9, 15, 0), "09:15 rolls tomorrow", r.ToString());
        Assert(TimeInputParser.TryParseClock("明天 08:00", now, out r, out err) && r == new DateTime(2026, 12, 27, 8, 0, 0), "明天 08:00", r.ToString());
        Assert(TimeInputParser.TryParseClock("周一 09:30", now, out r, out err) && r == new DateTime(2026, 12, 28, 9, 30, 0), "周一 09:30", r.ToString());
        Assert(TimeInputParser.TryParseClock("下周一 09:30", now, out r, out err) && r == new DateTime(2026, 12, 28, 9, 30, 0), "下周一 09:30 (下周周一)", r.ToString());
        Assert(TimeInputParser.TryParseClock("今晚 8点", now, out r, out err) && r == new DateTime(2026, 12, 26, 20, 0, 0), "今晚 8点", r.ToString());
        Assert(TimeInputParser.TryParseClock("下午6点半", now, out r, out err) && r == new DateTime(2026, 12, 26, 18, 30, 0), "下午6点半", r.ToString());
        Assert(TimeInputParser.TryParseClock("下午3:30", now, out r, out err) && r == new DateTime(2026, 12, 27, 15, 30, 0), "下午3:30 已过滚到明天", r.ToString());
        Assert(TimeInputParser.TryParseClock("12-29 08:00", now, out r, out err) && r == new DateTime(2026, 12, 29, 8, 0, 0), "12-29 08:00", r.ToString());
        Assert(TimeInputParser.TryParseClock("01-01 09:00", now, out r, out err) && r == new DateTime(2027, 1, 1, 9, 0, 0), "01-01 rolls next year", r.ToString());
        Assert(!TimeInputParser.TryParseClock("2026-12-20 08:00", now, out r, out err), "past explicit year rejected", r.ToString());
        Assert(TimeInputParser.TryParseClock("2小时后", now, out r, out err) && r == now.AddHours(2), "2小时后", r.ToString());
        Assert(TimeInputParser.TryParseClock("今晚20:15", now, out r, out err) && r == new DateTime(2026, 12, 26, 20, 15, 0), "今晚20:15", r.ToString());

        TimeSpan ts;
        Assert(TimeInputParser.TryParseDurationText("1天2小时30分", out ts) && ts == TimeSpan.FromHours(26.5), "duration 1天2小时30分", ts.ToString());
        Assert(TimeInputParser.TryParseDurationText("90分钟", out ts) && ts == TimeSpan.FromMinutes(90), "duration 90分钟", ts.ToString());
        Assert(TimeInputParser.TryParseDurationText("4:30", out ts) && ts == TimeSpan.FromHours(4.5), "duration 4:30", ts.ToString());
        Assert(TimeInputParser.TryParseDurationText("2h15m", out ts) && ts == TimeSpan.FromMinutes(135), "duration 2h15m", ts.ToString());
        Assert(!TimeInputParser.TryParseDurationText("0分钟", out ts), "zero duration rejected", ts.ToString());

        Assert(TimeInputParser.NextFiveHourSlot(new DateTime(2026, 12, 26, 17, 45, 0)) == new DateTime(2026, 12, 26, 20, 0, 0), "NextFiveHourSlot 17:45->20:00", "");
        Assert(TimeInputParser.NextFiveHourSlot(new DateTime(2026, 12, 26, 21, 10, 0)) == new DateTime(2026, 12, 27, 0, 0, 0), "NextFiveHourSlot 21:10->00:00", "");

        // 5小时定时顺延：锚点 10:00，当前 17:45 -> 15:00 已过 -> 下一档 20:00
        QuotaItem five = QuotaItem.CreateDefault(QuotaKinds.FiveHour, now);
        five.AutoAdvance = true;
        five.SetTargetLocal(new DateTime(2026, 12, 26, 10, 0, 0, DateTimeKind.Local));
        bool notify;
        int state = CountdownEngine.Tick(five, now, out notify);
        Assert(state == 1 && notify && five.GetTargetLocal() == new DateTime(2026, 12, 26, 20, 0, 0), "5H auto advances to 20:00", five.GetTargetLocal().ToString());
        // 再次 Tick 不应重复提醒
        CountdownEngine.Tick(five, now.AddMinutes(1), out notify);
        Assert(!notify, "5H no duplicate notification same cycle", "");
        // 到下一周期到期时再次提醒
        CountdownEngine.Tick(five, new DateTime(2026, 12, 26, 20, 0, 1), out notify);
        Assert(notify && five.GetTargetLocal() == new DateTime(2026, 12, 27, 1, 0, 0), "5H next cycle notify & advance to 01:00", five.GetTargetLocal().ToString());

        // dot 每日顺延：今日 08:00 过期，17:45 时顺延至明日 08:00
        QuotaItem dot = QuotaItem.CreateDefault(QuotaKinds.Dot, now);
        dot.AutoAdvance = true;
        dot.SetTargetLocal(new DateTime(2026, 12, 26, 8, 0, 0, DateTimeKind.Local));
        CountdownEngine.Tick(dot, now, out notify);
        Assert(dot.GetTargetLocal() == new DateTime(2026, 12, 27, 8, 0, 0) && notify, "dot daily advances to tomorrow 08:00", dot.GetTargetLocal().ToString());

        // dot 手动模式不自动顺延，停在已刷新
        QuotaItem dotManual = QuotaItem.CreateDefault(QuotaKinds.Dot, now);
        dotManual.AutoAdvance = false;
        dotManual.SetTargetLocal(new DateTime(2026, 12, 26, 8, 0, 0, DateTimeKind.Local));
        CountdownEngine.Tick(dotManual, now, out notify);
        Assert(dotManual.GetTargetLocal() == new DateTime(2026, 12, 26, 8, 0, 0) && notify, "dot manual stays expired & notifies", dotManual.GetTargetLocal().ToString());
        CountdownEngine.Tick(dotManual, now.AddMinutes(2), out notify);
        Assert(!notify, "dot manual no repeated notify", "");

        // 周顺延 7 天
        QuotaItem week = QuotaItem.CreateDefault(QuotaKinds.Weekly, now);
        week.SetTargetLocal(new DateTime(2026, 12, 28, 8, 0, 0, DateTimeKind.Local));
        CountdownEngine.AdvanceOnce(week, now);
        Assert(week.GetTargetLocal() == new DateTime(2027, 1, 4, 8, 0, 0), "weekly advances 7 days", week.GetTargetLocal().ToString());

        // 配置 JSON 往返保存测试（写入临时文件验证序列化结构）
        WidgetSettings s = WidgetSettings.CreateDefault(now);
        s.AcrylicAlpha = 190;
        s.DarkTheme = false;
        string jsonPath = Path.Combine(Path.GetTempPath(), "QuotaRefreshReminder_test_settings.json");
        try
        {
            using (FileStream fs = File.Create(jsonPath))
            {
                new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(WidgetSettings)).WriteObject(fs, s);
            }
            using (FileStream fs = File.OpenRead(jsonPath))
            {
                WidgetSettings back = new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(WidgetSettings)).ReadObject(fs) as WidgetSettings;
                Assert(back != null && back.AcrylicAlpha == 190 && !back.DarkTheme && back.Items.Count == 3, "settings JSON roundtrip", "");
            }
        }
        finally { if (File.Exists(jsonPath)) File.Delete(jsonPath); }

        Console.WriteLine("PASSED: " + _passed);
        foreach (string f in Failures) Console.WriteLine("FAIL: " + f);
        return Failures.Count == 0 ? 0 : 1;
    }
}
