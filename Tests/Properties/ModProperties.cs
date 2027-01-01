using System;
using System.Linq;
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
