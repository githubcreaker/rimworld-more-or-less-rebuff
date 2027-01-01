using System.Collections.Generic;
using System.Linq;
using RimWorldTests;
using Verse;

namespace MLRTest
{
    public partial class MLRTestComponent
    {
        /// <summary>Whether the game runs with the test add-on, which adds events and changes one of the mod's.</summary>
        private bool AddOnLoaded => scenario == "addon" || scenario == "addon-on" || scenario == "addon-language";

        private void CheckStartupWarnings()
        {
            // RimWorld can fold consecutive warnings into one entry. Count every occurrence, including those
            // from startup before the game component ran. Keep one copy of each entry for the failure report.
            static bool Ours(LogMessage message) => message.type == LogMessageType.Warning
                && message.text?.StartsWith("[More or Less Rebuff] ", System.StringComparison.Ordinal) == true;
            TestLogMark log = TestLogMark.FromStart;
            int count = log.Count(Ours);
            string Details() => count + " warnings: " + string.Join(" | ", log.Since().Where(Ours).Select(m => m.text));

            if (AddOnLoaded)
            {
                // Each of the add-on's mistakes, by the words its warning must have; the harness also asked for the
                // events before the mod applied its settings, so a warning logged at each look would show twice. The mod
                // warns again each time the game loads its defs: in addon-language, twice.
                int loads = scenario == "addon-language" ? 2 : 1;
                string[][] expected =
                {
                    new[] { "BrokeUpWithMeMood", "BrokeUp sets its limit, strength and duration", "MLRTest_Copycat leaves it alone" },
                    new[] { "MLRTest_Copycat", "MLRTest_Missing" },
                    new[] { "MLRTest_Copycat", "defaultOpinionLimit", "-5" },
                    new[] { "MLRTest_NotMemory", "Naked", "memory" },
                    new[] { "MLRTest_NotMemory", "left out" },
                    new[] { "MLRTest_NotSocial", "MLRTest_SnubbedMood", "social" },
                    new[] { "MLRTest_NotSocial", "left out" },
                    new[] { "MLRTest_Empty", "left out" },
                    new[] { "both name MLRTest_Jilted, one as a penalty and the other as a buff", "MLRTest_Jilted sets its limit, strength and duration", "MLRTest_Admired leaves it alone" },
                    new[] { "MLRTest Bad Name", "settings file can't hold", "left out" }
                };
                var unmatched = new List<string>();
                // A combined warning must not cover two mistakes while an unrelated one fills out the total.
                foreach (LogMessage warning in log.Since().Where(Ours))
                {
                    int matches = expected.Count(words => words.All(warning.text.Contains));
                    if (matches != 1)
                        unmatched.Add(warning.text + " (matches " + matches + " mistakes)");
                }
                foreach (string[] words in expected)
                {
                    int found = log.Count(m => Ours(m) && words.All(m.text.Contains));
                    if (found != loads)
                        unmatched.Add(string.Join(" ", words) + " (found " + found + ", expected " + loads + ")");
                }
                bool correct = count == expected.Length * loads && unmatched.Count == 0;
                Check(correct,
                    "the mod warned " + (loads == 1 ? "once" : loads + " times, once a load,") + " about each of the add-on's " + expected.Length + " mistakes, and about nothing else",
                    correct ? null : Details() + (unmatched.Count == 0 ? "" : "; wrong counts: " + string.Join("; ", unmatched)));
            }
            else
            {
                Check(count == 0, "the mod logged no warnings at startup, though the harness asked for the thoughts before the game loaded them",
                    count == 0 ? null : Details());
            }
        }
    }
}
