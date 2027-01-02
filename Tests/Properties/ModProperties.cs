using System;
using System.Collections.Generic;
using System.Linq;
using MoreOrLessRebuff;
using RimWorld;
using Settings = MoreOrLessRebuff.MoreOrLessRebuffSettings;

namespace RimWorldTests;

internal static class ModProperties
{
    internal static void Register(PropertySuite suite)
    {
        suite.Add("percentage-steps", sample =>
        {
            int current = sample.Pick("initial", int.MinValue, int.MaxValue, sample.Int("custom", -30, 240));
            int[] choices = Enumerable.Range(1, 20).Select(n => n * 10).ToArray();
            for (int step = 0; step < 12; step++)
            {
                int direction = sample.Int("direction", -2, 2);
                int expected = direction switch
                {
                    < 0 => choices.LastOrDefault(n => n < current, current),
                    > 0 => choices.FirstOrDefault(n => n > current, current),
                    _ => current
                };
                int actual = Settings.StepPercent(current, direction);
                if (actual != expected)
                    throw new Exception($"Stepping from {current} gave {actual}, expected {expected}");
                current = actual;
            }
        });

        suite.Add("missing-thought", sample =>
        {
            // The XML names one thought. While it is missing, its saved limit must still
            // apply when it comes back, even if the player chose zero.
            bool opinion = sample.Pick("opinion", false, true);
            int limit = sample.Int("limit", 0, 10);
            string? moodName = opinion ? null : "Mood";
            string? opinionName = opinion ? "Opinion" : null;
            var def = new RomanceEventDef { defName = "TestEvent", description = sample.Pick<string?>("description", null, "Event text") };
            var item = new RomanceThought(def, moodName, opinionName, 1, 1);
            var settings = new Settings();
            string expectedTip = def.description ?? "";

            if (item.moodDefName != moodName || item.opinionDefName != opinionName
                || item.MoodDef != null || item.OpinionDef != null
                || SettingsWindow.CellTip(item, settings, opinion, SettingsWindow.Limit) != null
                || SettingsWindow.EventTip(item) != expectedTip)
                throw new Exception("A missing thought must keep its name without adding a tooltip line.");

            if (opinion) settings.SetOpinionLimit(item, limit);
            else settings.SetMoodLimit(item, limit);

            var loaded = new RomanceThought(def, moodName, opinionName, 1, 1)
            {
                VanillaMoodLimit = 15, VanillaOpinionLimit = 15
            };
            var thought = new ThoughtDef { stages = new List<ThoughtStage> { null } };
            if (opinion) loaded.OpinionDef = thought;
            else loaded.MoodDef = thought;
            loaded.RecordVanillaValues();
            int actual = opinion ? settings.OpinionLimit(loaded) : settings.MoodLimit(loaded);
            if (actual != limit)
                throw new Exception($"The restored thought has limit {actual}, expected {limit}.");
            if (SettingsWindow.EventTip(loaded) != expectedTip)
                throw new Exception("A null first stage must leave the event description alone.");
        });

        suite.Add("limit-steps", sample =>
        {
            int vanilla = sample.Int("vanilla", -3, 40);
            int preset = sample.Int("default", 0, 40);
            var limits = Enumerable.Range(0, Math.Max(10, Math.Max(vanilla, preset)) + 1).ToList();
            if (vanilla < 0) limits.Add(vanilla);
            int index = sample.Pick("start", 0, limits.Count - 1, sample.Int("index", 0, limits.Count - 1));
            for (int step = 0; step < 12; step++)
            {
                int direction = sample.Int("direction", -2, 2);
                int actual = Settings.StepLimit(limits[index], vanilla, preset, direction);
                index = Math.Clamp(index + Math.Sign(direction), 0, limits.Count - 1);
                if (actual != limits[index])
                    throw new Exception($"Step {step + 1} gave {actual}, expected {limits[index]}");
            }
        });
    }
}
