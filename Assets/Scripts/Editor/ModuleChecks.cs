using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;

/// <summary>Pure-logic checks of the hypotheses, daily challenge, coach and achievements (no scene needed).</summary>
public static class ModuleChecks
{
    [MenuItem("Tools/CSE377/Checks/Modules")]
    public static string Run()
    {
        var failures = new List<string>();
        void Check(bool ok, string what) { if (!ok) failures.Add(what); }
        int savedMask = MatchModifiers.Mask;
        var savedDate = DailyChallenge.ArmedDate;
        var savedPreset = LobbyNetworkUI.SelectedPresetId;
        var savedSeed = LobbyNetworkUI.SelectedSeed;
        var savedProfile = PlayerProfile.Current;
        try
        {
            Check(GameData.Hypotheses.Count == 6, "six hypotheses in hypotheses.json");
            MatchModifiers.Set(0b11);
            Check(MatchModifiers.Production == 1.5f && Math.Abs(MatchModifiers.NodeAmount - 0.6f) < 1e-5f && MatchModifiers.StartWood == 100, "Blitz + Scarcity multipliers");
            MatchModifiers.Set(0b1111);
            Check(MatchModifiers.Count(MatchModifiers.Mask) == MatchModifiers.MaxActive, "at most two hypotheses stay active");
            MatchModifiers.Set(0);
            Check(MatchModifiers.Production == 1f && MatchModifiers.UnitHp == 1f && !MatchModifiers.Active, "mask 0 restores every multiplier");
            Check(MatchModifiers.Start(100, -150) == 0, "start stock never negative");
            for (int d = 0; d < 400; d++)
            {
                int m = MatchModifiers.DailyMask(new DateTime(2026, 10, 29).AddDays(d));
                Check(MatchModifiers.Count(m) == 2, "daily challenge picks two distinct hypotheses (day " + d + ")");
            }
            Check(MatchModifiers.DailyMask(new DateTime(2026, 10, 29)) == MatchModifiers.DailyMask(new DateTime(2026, 10, 29, 23, 59, 0)), "daily mask is stable within a day");
            var endOfMonth = new DateTime(2026, 10, 31, 23, 59, 0, DateTimeKind.Utc);
            var pairs = new HashSet<int>();
            for (int day = 0; day < 15; day++) pairs.Add(MatchModifiers.DailyMask(endOfMonth.AddDays(day)));
            Check(pairs.Count == 15, "all hypothesis pairs occur once per cycle");
            DailyChallenge.Prepare(endOfMonth);
            Check(DailyChallenge.ArmedDate == endOfMonth.Date
                && LobbyNetworkUI.SelectedSeed == MatchModifiers.DailySeed(endOfMonth)
                && MatchModifiers.Mask == MatchModifiers.DailyMask(endOfMonth), "daily seed, mask and record share the launch date");

            // coach
            var s = new MatchStats();
            for (int k = 0; k < 40; k++)
            {
                s.workerSamples.Add(6); s.workerSamples.Add(12); s.idleWorkerSamples.Add(3); s.idleWorkerSamples.Add(0);
                s.bankSamples.Add(900); s.bankSamples.Add(100); s.armySamples.Add(2); s.armySamples.Add(10);
            }
            s.popBlockedSeconds[0] = 70; s.gathered[0] = 100; s.gathered[1] = 500;
            var coach = MatchCoach.Analyze(s, 0, false);
            Check(coach.Count == 4 && coach[0].severity == MatchCoach.Severity.Major, "coach reports at most four findings, worst first");
            Check(MatchCoach.Analyze(new MatchStats(), 0, true)[0].key == "coach.clean", "an empty match gets the clean note");
            foreach (var i in coach) Check(!string.IsNullOrEmpty(i.Text) && !i.Text.StartsWith("coach."), "coach text localised: " + i.key);
            var reserve = new MatchStats();
            for (int k = 0; k < 26; k++)
            {
                reserve.workerSamples.AddRange(new[] { 10, 10 });
                reserve.idleWorkerSamples.AddRange(new[] { 0, 0 });
                reserve.bankSamples.AddRange(new[] { 1200, 0 });
            }
            Check(MatchCoach.Analyze(reserve, 0, true).Exists(i => i.key == "coach.bank" && i.severity == MatchCoach.Severity.Info),
                "sustained final reserve is a neutral observation");
            reserve.bankSamples[50] = 200;
            Check(!MatchCoach.Analyze(reserve, 0, true).Exists(i => i.key == "coach.bank"),
                "reserve spent before the final sample produces no warning");

            // achievements (pure, against an empty profile)
            PlayerProfile.UseForTest(new PlayerProfile.Data());
            var earned = Achievements.Evaluate(new Achievements.Match { stats = s, me = 1, won = true, botDifficulty = "Hard", utcNow = DateTime.UtcNow }, new List<string>());
            Check(earned.Contains("FIRST_PROOF") && earned.Contains("HARD_WIN") && !earned.Contains("LLM_WIN"), "win and difficulty achievements");
            Check(Achievements.Evaluate(new Achievements.Match { stats = s, me = 1, won = true, utcNow = DateTime.UtcNow }, new List<string> { "FIRST_PROOF" }).IndexOf("FIRST_PROOF") < 0, "unlocked ones are not granted again");
            foreach (string id in Achievements.Ids)
                Check(!Achievements.Name(id).StartsWith("ach.") && !Achievements.Description(id).StartsWith("ach."), "achievement text: " + id);

            // adaptive difficulty
            Check(AdaptiveDifficulty.Pick(new List<string>()) == "Normal", "no history starts at Normal");
            Check(AdaptiveDifficulty.Pick(new List<string> { "Normal:W", "Normal:W" }) == "Hard", "two wins move up");
            Check(AdaptiveDifficulty.Pick(new List<string> { "Hard:L", "Hard:L" }) == "Normal", "two losses move down");
            Check(AdaptiveDifficulty.Pick(new List<string> { "Normal:W", "Normal:L" }) == "Normal", "mixed results stay");
            Check(AdaptiveDifficulty.Pick(new List<string> { "Hard:W", "Hard:W" }) == "Hard", "Hard is the cap");
            Check(AdaptiveDifficulty.Pick(new List<string> { "Easy:L", "Easy:L" }) == "Easy", "Easy is the floor");
            Check(AdaptiveDifficulty.Pick(new List<string> { "Normal:W", "Normal:W", "Hard:L" }) == "Hard", "a fresh level needs its own streak");

            // daily streak
            var profile = new PlayerProfile.Data();
            PlayerProfile.UseForTest(profile);
            var today = new DateTime(2026, 10, 29);
            PlayerProfile.RecordDaily(today.AddDays(-2), true, 300); PlayerProfile.RecordDaily(today.AddDays(-1), true, 280); PlayerProfile.RecordDaily(today, false, 0);
            Check(PlayerProfile.DailyStreak(today) == 2, "streak counts back from yesterday while today is open");
            PlayerProfile.RecordDaily(today, true, 400);
            Check(PlayerProfile.DailyStreak(today) == 3, "winning today extends the streak");

            var root = Path.Combine(Path.GetTempPath(), "numerforge-profile-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            string path = Path.Combine(root, "profile.json");
            var flags = BindingFlags.NonPublic | BindingFlags.Static;
            var save = typeof(PlayerProfile).GetMethod("SaveTo", flags);
            var load = typeof(PlayerProfile).GetMethod("Load", flags);
            PlayerProfile.Data Load() => (PlayerProfile.Data)load.Invoke(null, new object[] { path });
            void Save(int matches) => save.Invoke(null, new object[] { path, new PlayerProfile.Data { matches = matches } });
            try
            {
                Save(3);
                Save(4);
                Check(Load().matches == 4, "newest valid profile wins");
                File.WriteAllText(path, "{\"matches\":");
                Check(Load().matches == 3, "truncated primary recovers the previous profile");
                Save(5);
                Check(Load().matches == 5, "saving after recovery repairs primary");
                File.WriteAllText(path, "{\"matches\":");
                Check(Load().matches == 3, "repair never replaces valid backup with corrupt primary");
            }
            finally
            {
                File.Delete(path);
                File.Delete(path + ".bak");
                Directory.Delete(root);
            }
        }
        finally
        {
            DailyChallenge.ArmedDate = savedDate;
            LobbyNetworkUI.SelectedPresetId = savedPreset;
            LobbyNetworkUI.SelectedSeed = savedSeed;
            MatchModifiers.Set(savedMask);
            PlayerProfile.UseForTest(savedProfile);
        }
        if (failures.Count > 0) throw new Exception("Module checks failed: " + string.Join("; ", failures));
        return "Module checks passed";
    }
}
