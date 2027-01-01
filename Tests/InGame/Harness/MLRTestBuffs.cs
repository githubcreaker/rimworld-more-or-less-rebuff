using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using MoreOrLessRebuff;
using RimWorld;
using UnityEngine;
using Verse;

namespace MLRTest
{
    /// <summary>
    /// The checks of the romance buffs and their tab on the settings page. The rest of the harness names events by their
    /// index among the penalties, RomanceThoughts.Penalties; here, an index is one among the buffs, RomanceThoughts.Buffs.
    /// </summary>
    public partial class MLRTestComponent
    {
        // More or Less Rebuff's own buffs, which come first in RomanceThoughts.Buffs, with their names in English, and their
        // indexes there.
        private static readonly string[] BuiltInBuffs = { "GotMarried", "GotSomeLovin", "AttendedWedding" };
        private static readonly string[] BuiltInBuffLabels = { "Got married", "Got some lovin'", "Attended a wedding" };
        private const int GotMarried = 0, GotSomeLovin = 1, AttendedWedding = 2;

        // The game's own values for each buff, those Way Better Romance's patches give included, kept apart from both the live
        // defs and the values the mod recorded (see WayBetterRomance). A wedding gives no opinion. OpinionMood is the mood that an
        // opinion thought other than the mood one gives too, as Way Better Romance has the honeymoon phase do.
        private sealed record GameBuff(int MoodLimit, float Mood, float MoodDays, int OpinionLimit = 0, float Opinion = 0f, float OpinionDays = 0f, float OpinionMood = 0f);
        private static readonly GameBuff[] GameBuffs =
        {
            new GameBuff(1, 40f, 30f, 1, 40f, 30f, WayBetterRomance ? 15f : 0f),
            WayBetterRomance ? new GameBuff(5, 10f, 2f, -1, 10f, 2f) : new GameBuff(10, 8f, 3f, -1, 6f, 3f),
            new GameBuff(10, 20f, 10f)
        };

        // A buff's settings: its limits, then its strengths and durations. An opinion side that a buff doesn't have, or an
        // opinion duration that its mood side sets, isn't compared.
        private sealed record BuffSettings(int MoodLimit, int OpinionLimit, int MoodStrength = 100, int OpinionStrength = 100, int MoodDuration = 100, int OpinionDuration = 100);

        // Every buff as in the game, which is the default, but for the changes given.
        private static BuffSettings[] BuffsLike(params (int Buff, Func<BuffSettings, BuffSettings> Change)[] changes)
        {
            BuffSettings[] settings = GameBuffs.Select(game => new BuffSettings(game.MoodLimit, game.OpinionLimit)).ToArray();
            foreach ((int buff, Func<BuffSettings, BuffSettings> change) in changes)
            {
                settings[buff] = change(settings[buff]);
            }
            return settings;
        }

        // What main saves in the settings file, which reload and the scenarios after it start with (PersistenceChecks).
        private static BuffSettings[] SavedBuffs => BuffsLike((GotMarried, s => s with { MoodLimit = 3, OpinionStrength = 50 }),
            (GotSomeLovin, s => s with { OpinionLimit = 2, MoodDuration = 200 }), (AttendedWedding, s => s with { MoodLimit = 0 }));

        private static void SetSavedBuffs()
        {
            IReadOnlyList<RomanceThought> buffs = RomanceThoughts.Buffs;
            Settings.SetMoodLimit(buffs[GotMarried], 3);
            Settings.SetOpinionStrength(buffs[GotMarried], 50);
            Settings.SetOpinionLimit(buffs[GotSomeLovin], 2);
            Settings.SetMoodDuration(buffs[GotSomeLovin], 200);
            Settings.SetMoodLimit(buffs[AttendedWedding], 0);
        }

        private static readonly string[] SavedBuffLines =
        {
            "<mood_GotMarried>3</mood_GotMarried>", "<opinionStrength_GotMarried>50</opinionStrength_GotMarried>", "<opinion_GotSomeLovin>2</opinion_GotSomeLovin>",
            "<moodDuration_GotSomeLovin>200</moodDuration_GotSomeLovin>", "<mood_AttendedWedding>0</mood_AttendedWedding>"
        };

        /// <summary>What differs from the settings expected, in the settings given; and, for the mod's own, in the game. Empty if nothing does.</summary>
        private static string BuffsWrong(BuffSettings[] expected, MoreOrLessRebuffSettings settings = null)
        {
            bool inGame = settings == null;
            settings ??= Settings;
            List<string> wrong = new List<string>();
            for (int i = 0; i < expected.Length; i++)
            {
                RomanceThought t = RomanceThoughts.Buffs[i];
                GameBuff game = GameBuffs[i];
                BuffSettings want = expected[i];
                void Compare(string what, float value, float right)
                {
                    if (!Mathf.Approximately(value, right))
                    {
                        wrong.Add(t.key + "'s " + what + " " + value.ToString(CultureInfo.InvariantCulture) + ", not " + right.ToString(CultureInfo.InvariantCulture));
                    }
                }
                Compare("mood limit", settings.MoodLimit(t), want.MoodLimit);
                Compare("mood strength", settings.MoodStrength(t), want.MoodStrength);
                Compare("mood duration", settings.MoodDuration(t), want.MoodDuration);
                if (t.OpinionDef != null)
                {
                    Compare("opinion limit", settings.OpinionLimit(t), want.OpinionLimit);
                    Compare("opinion strength", settings.OpinionStrength(t), want.OpinionStrength);
                }
                if (t.SetsOpinionDuration)
                {
                    Compare("opinion duration", settings.OpinionDuration(t), want.OpinionDuration);
                }
                if (!inGame)
                {
                    continue;
                }
                ThoughtDef mood = DefDatabase<ThoughtDef>.GetNamed(t.moodDefName);
                Compare("mood limit in the game", mood.stackLimit, want.MoodLimit);
                Compare("mood effect in the game", mood.stages[0].baseMoodEffect, game.Mood * want.MoodStrength / 100f);
                Compare("mood days in the game", mood.durationDays, game.MoodDays * want.MoodDuration / 100f);
                if (t.OpinionDef != null)
                {
                    ThoughtDef opinion = DefDatabase<ThoughtDef>.GetNamed(t.opinionDefName);
                    Compare("opinion limit in the game", opinion.stackLimitForSameOtherPawn, want.OpinionLimit);
                    Compare("opinion offset in the game", opinion.stages[0].baseOpinionOffset, game.Opinion * want.OpinionStrength / 100f);
                    Compare("opinion days in the game", opinion.durationDays, game.OpinionDays * (t.SetsOpinionDuration ? want.OpinionDuration : want.MoodDuration) / 100f);
                    if (opinion != mood)
                    {
                        Compare("opinion thought's mood effect in the game", opinion.stages[0].baseMoodEffect, game.OpinionMood);
                    }
                }
            }
            return string.Join("; ", wrong);
        }

        /// <summary>What differs, in the thoughts the game uses now for the mod's own buffs, from the settings in effect. Empty if nothing does.</summary>
        internal static string GameBuffsWrong() => BuffsWrong(RomanceThoughts.Buffs.Take(BuiltInBuffs.Length).Select(t => new BuffSettings(Settings.MoodLimit(t), Settings.OpinionLimit(t),
            Settings.MoodStrength(t), Settings.OpinionStrength(t), Settings.MoodDuration(t), Settings.OpinionDuration(t))).ToArray());

        private void CheckBuffs(string what, BuffSettings[] expected)
        {
            string wrong = BuffsWrong(expected);
            Check(wrong.Length == 0, what + ": the buffs' limits, strengths and durations, in the settings and the game", wrong);
        }

        // From StartupChecks, in every scenario but remove: the buffs are there, after the mod's own penalties in the whole
        // list, with the game's own values recorded; new settings leave each as in the game.
        private void BuffStartupChecks()
        {
            string[] own = RomanceThoughts.Buffs.Take(BuiltInBuffs.Length).Select(t => t.key).ToArray();
            if (!Check(own.SequenceEqual(BuiltInBuffs), "the Buffs tab lists More or Less Rebuff's own " + BuiltInBuffs.Length + " buffs first, in their order",
                "buffs: " + string.Join(", ", RomanceThoughts.Buffs.Select(t => t.key))))
            {
                throw new Exception("the mod's own buffs aren't the ones the tests know");
            }
            if (!AddOnLoaded)
            {
                Check(RomanceThoughts.Buffs.Count == BuiltInBuffs.Length, "with no other mod's events, it lists only those", "buffs: " + string.Join(", ", RomanceThoughts.Buffs.Select(t => t.key)));
            }
            RomanceThought[] all = RomanceThoughts.All.ToArray();
            Check(all.Take(BuiltIns.Length + BuiltInBuffs.Length).Select(t => t.key).SequenceEqual(BuiltIns.Concat(BuiltInBuffs))
                && all.Where(t => t.IsBuff).SequenceEqual(RomanceThoughts.Buffs) && all.Where(t => !t.IsBuff).SequenceEqual(RomanceThoughts.Penalties),
                "RomanceThoughts.All has every penalty and buff once, the mod's own first, and each tab lists its kind in the same order",
                "all: " + string.Join(", ", all.Select(t => t.key)));
            string[] labels = RomanceThoughts.Buffs.Take(BuiltInBuffs.Length).Select(t => t.Label).ToArray();
            string[] expectedLabels = scenario == "german" ? BuiltInBuffLabels.Select((label, i) => InjectedLabel(BuiltInBuffs[i]) ?? label).ToArray() : BuiltInBuffLabels;
            Check(labels.SequenceEqual(expectedLabels) && RomanceThoughts.Buffs.Take(BuiltInBuffs.Length).All(t => !t.Description.NullOrEmpty()),
                "the buffs take their names and descriptions from their defs", "names: " + string.Join(", ", labels));

            for (int i = 0; i < BuiltInBuffs.Length; i++)
            {
                RomanceThought t = RomanceThoughts.Buffs[i];
                GameBuff game = GameBuffs[i];
                bool opinion = i != AttendedWedding;
                Check(t.MoodDef != null && t.VanillaMoodLimit == game.MoodLimit && t.VanillaMoodEffects.SequenceEqual(new[] { game.Mood }) && Mathf.Approximately(t.VanillaMoodDays, game.MoodDays)
                    && (opinion
                        ? t.OpinionDef != null && t.VanillaOpinionLimit == game.OpinionLimit && t.VanillaOpinionOffsets.SequenceEqual(new[] { game.Opinion })
                            && Mathf.Approximately(t.VanillaOpinionDays, game.OpinionDays)
                        : t.OpinionDef == null && t.opinionDefName == null)
                    && t.SetsMoodDuration && t.SetsOpinionDuration == (i == GotMarried),
                    t.key + ": the game's own limits, effects and durations recorded" + (opinion ? "" : ", for mood alone"),
                    "mood " + t.VanillaMoodLimit + ", " + string.Join(", ", t.VanillaMoodEffects) + " for " + t.VanillaMoodDays + " days; opinion " + (t.OpinionDef == null ? "none"
                        : t.VanillaOpinionLimit + ", " + string.Join(", ", t.VanillaOpinionOffsets) + " for " + t.VanillaOpinionDays + " days") + "; sets durations "
                        + t.SetsMoodDuration + "/" + t.SetsOpinionDuration);
            }
            MoreOrLessRebuffSettings settings = new MoreOrLessRebuffSettings();
            string wrong = BuffsWrong(BuffsLike(), settings);
            Check(wrong.Length == 0 && settings.BuffsAsInGame() == !AddOnLoaded,
                "new settings leave each of the mod's own buffs as in the game"
                    + (AddOnLoaded ? ", but not the add-on's, which has a default of its own, so they aren't Vanilla's" : ", as its Vanilla does"), wrong);
        }

        // From MainChecks, with the defaults, which come back after.
        private void BuffChecks()
        {
            Settings.ApplyPreset(MoreOrLessRebuffSettings.Preset.LessRebuff);
            Settings.ResetBuffs();
            RomanceThoughts.Apply(Settings);
            CheckBuffs("with the defaults", BuffsLike());
            BuffPresetChecks();
            BuffsInGame();
            // HoneymoonMoodChecks covers the mood that Way Better Romance has this thought give, which adds to every tooltip.
            ThoughtStage honeymoon = RomanceThoughts.Buffs[GotMarried].OpinionDef.stages[0];
            float honeymoonMood = honeymoon.baseMoodEffect;
            try
            {
                honeymoon.baseMoodEffect = 0f;
                BuffTipChecks();
            }
            finally
            {
                honeymoon.baseMoodEffect = honeymoonMood;
            }
            TabTextChecks();
            Settings.ApplyPreset(MoreOrLessRebuffSettings.Preset.LessRebuff);
            Settings.ResetBuffs();
            RomanceThoughts.Apply(Settings);
            ClearAll();
        }

        // Each tab's buttons set their own kind alone, and tell their own settings from others.
        private void BuffPresetChecks()
        {
            SetSavedBuffs();
            RomanceThoughts.Apply(Settings);
            CheckBuffs("changed", SavedBuffs);
            Check(!Settings.BuffsAsInGame() && Settings.CurrentPreset() == MoreOrLessRebuffSettings.Preset.LessRebuff,
                "with buffs changed, the Buffs tab's settings are custom, and the Rebuffs tab's still those of its preset", "preset " + Settings.CurrentPreset());
            List<string> wrong = new List<string>();
            foreach (MoreOrLessRebuffSettings.Preset preset in MoreOrLessRebuffSettings.AllPresets)
            {
                Settings.ApplyPreset(preset);
                RomanceThoughts.Apply(Settings);
                string changed = BuffsWrong(SavedBuffs);
                if (changed.Length > 0 || Settings.CurrentPreset() != preset)
                {
                    wrong.Add(preset + ": " + changed + ", current " + Settings.CurrentPreset());
                }
            }
            Check(wrong.Count == 0, "no preset of the penalties changes a buff, and each is recognized with buffs changed", string.Join("; ", wrong));

            Settings.ApplyPreset(MoreOrLessRebuffSettings.Preset.LessRebuffOpinion);
            Settings.SetMoodStrength(BrokeUp, 50);
            Settings.SetMoodLimit(Divorced, 4);
            Settings.ResetBuffs();
            RomanceThoughts.Apply(Settings);
            CheckBuffs("the Buffs tab's Vanilla", BuffsLike());
            Check(Settings.BuffsAsInGame(), "after it, the buffs are recognized as the game's own");
            CheckLimits("the Buffs tab's Vanilla leaves the penalties as they were", new[] { 1, 1, 1, 1, 4, 1 }, new[] { 1, 1, 1, 1, 1, 1 });
            CheckValues("the Buffs tab's Vanilla leaves the penalties as they were", Percents((BrokeUp, MoodStrengthPart, 50)));

            // Each value alone makes the settings custom, but the duration that lovin's mood side sets for both.
            Dictionary<string, int>[] asInGame = SaveStored();
            RomanceThought married = RomanceThoughts.Buffs[GotMarried], lovin = RomanceThoughts.Buffs[GotSomeLovin];
            (string What, Action Change)[] changes =
            {
                ("mood limit", () => Settings.SetMoodLimit(married, 2)), ("opinion limit", () => Settings.SetOpinionLimit(married, 0)),
                ("mood strength", () => Settings.SetMoodStrength(married, 110)), ("opinion strength", () => Settings.SetOpinionStrength(married, 90)),
                ("mood duration", () => Settings.SetMoodDuration(married, 50)), ("opinion duration", () => Settings.SetOpinionDuration(married, 150))
            };
            foreach ((string what, Action change) in changes)
            {
                change();
                if (Settings.BuffsAsInGame())
                {
                    wrong.Add(what);
                }
                RestoreStored(asInGame);
            }
            Settings.SetOpinionDuration(lovin, 150);
            bool unused = Settings.BuffsAsInGame();
            RestoreStored(asInGame);
            Check(wrong.Count == 0 && unused, "any one value changed makes the buffs' settings custom, except a duration that another value sets",
                "not noticed: " + string.Join(", ", wrong) + "; with the unused duration, as in the game " + unused);
            Settings.ApplyPreset(MoreOrLessRebuffSettings.Preset.Vanilla);
            Settings.ApplyPreset(MoreOrLessRebuffSettings.Preset.LessRebuff);
            RomanceThoughts.Apply(Settings);
        }

        // What colonists get from the buffs, and that the tooltips and the notes on the Got married limits say what the game does.
        private void BuffsInGame()
        {
            RomanceThought married = RomanceThoughts.Buffs[GotMarried], lovin = RomanceThoughts.Buffs[GotSomeLovin], wedding = RomanceThoughts.Buffs[AttendedWedding];
            GameBuff marriedGame = GameBuffs[GotMarried], lovinGame = GameBuffs[GotSomeLovin], weddingGame = GameBuffs[AttendedWedding];
            void Set(Action<MoreOrLessRebuffSettings> change)
            {
                Settings.ResetBuffs();
                change(Settings);
                RomanceThoughts.Apply(Settings);
                ClearAll();
            }

            // Marriages to several people, as Ideology allows.
            Set(_ => { });
            Gain(married.MoodDef, b, c);
            List<Thought_Memory> kept = Memories(a, married.MoodDef);
            Check(kept.Count == 1 && kept[0].otherPawn == c && Mathf.Approximately(MoodOffsetOf(a, married.MoodDef), marriedGame.Mood),
                "at the game's limit of 1, a second marriage's mood buff replaces the first's", Describe(kept) + ", mood " + MoodOffsetOf(a, married.MoodDef));
            Set(s => s.SetMoodLimit(married, 3));
            Gain(married.MoodDef, b, c, d);
            Gain(married.OpinionDef, b, c);
            Check(Memories(a, married.MoodDef).Count == 3 && Mathf.Approximately(MoodOffsetOf(a, married.MoodDef), 3f * marriedGame.Mood),
                "at a limit of 3, the mood buffs of marriages to three people each count in full",
                Describe(Memories(a, married.MoodDef)) + ", mood " + MoodOffsetOf(a, married.MoodDef));
            // As the game does for a divorce from b.
            SpouseRelationUtility.RemoveGotMarriedThoughts(a, b);
            Check(Memories(a, married.MoodDef).Count == 0 && Memories(a, married.OpinionDef, b).Count == 0 && Memories(a, married.OpinionDef, c).Count == 1,
                "a divorce takes away the mood buffs of all three marriages, and the opinion buff about that spouse alone, as the notes on the limits say",
                "mood: " + Describe(Memories(a, married.MoodDef)) + "; opinion: " + Describe(Memories(a, married.OpinionDef)));
            b.needs.mood.thoughts.memories.RemoveMemoriesOfDef(ThoughtDefOf.DivorcedMe);
            Set(s => s.SetMoodLimit(married, 3));
            SpouseLossChecks(married);
            SameNameChecks(married, marriedGame);
            HoneymoonMoodChecks(married, marriedGame);
            Set(s =>
            {
                s.SetMoodLimit(married, 0);
                s.SetOpinionLimit(married, 0);
            });
            Gain(married.MoodDef, b);
            Gain(married.OpinionDef, b);
            Check(Memories(a, married.MoodDef).Count == 0 && Memories(a, married.OpinionDef).Count == 0, "limits of 0 turn both marriage buffs off",
                Describe(Memories(a, married.MoodDef)) + "; " + Describe(Memories(a, married.OpinionDef)));

            // One thought for lovin's mood and opinion, so both limits apply to it.
            Set(_ => { });
            Gain(lovin.MoodDef, b, c);
            float twoPeople = MoodOffsetOf(a, lovin.MoodDef);
            ClearAll();
            Gain(lovin.MoodDef, b, b);
            float samePerson = MoodOffsetOf(a, lovin.MoodDef), multiplier = lovin.MoodDef.stackedEffectMultiplier;
            Check(lovin.MoodDef == lovin.OpinionDef && multiplier < 1f && Mathf.Approximately(twoPeople, 2f * lovinGame.Mood) && Mathf.Approximately(samePerson, lovinGame.Mood * (1f + multiplier)),
                "lovin' with two people counts in full for each, and twice with the same person, less the second time", "two people " + twoPeople + ", the same twice " + samePerson);
            Set(s => s.SetOpinionLimit(lovin, 2));
            Gain(lovin.MoodDef, b, b, b, c);
            Check(Memories(a, lovin.MoodDef, b).Count == 2 && Memories(a, lovin.MoodDef, c).Count == 1, "an opinion limit of 2 for lovin' leaves two about the same person",
                Describe(Memories(a, lovin.MoodDef)));
            Set(s => s.SetMoodLimit(lovin, 2));
            Gain(lovin.MoodDef, b, c, d);
            Check(Memories(a, lovin.MoodDef).Count == 2, "a mood limit of 2 for lovin' leaves two about anyone", Describe(Memories(a, lovin.MoodDef)));
            foreach (bool opinion in new[] { false, true })
            {
                Set(s =>
                {
                    if (opinion)
                    {
                        s.SetOpinionLimit(lovin, 0);
                    }
                    else
                    {
                        s.SetMoodLimit(lovin, 0);
                    }
                });
                Gain(lovin.MoodDef, b, c);
                Check(Memories(a, lovin.MoodDef).Count == 0 && SettingsWindow.EffectOff(lovin, Settings, false) && SettingsWindow.EffectOff(lovin, Settings, true),
                    "with lovin's " + (opinion ? "opinion" : "mood") + " limit at 0, both its buffs are off, and the page shows them so", Describe(Memories(a, lovin.MoodDef)));
            }
            Set(s =>
            {
                s.SetMoodStrength(lovin, 50);
                s.SetOpinionStrength(lovin, 200);
                s.SetMoodDuration(lovin, 50);
            });
            Gain(lovin.MoodDef, b);
            Thought_MemorySocial memory = (Thought_MemorySocial)Memories(a, lovin.MoodDef).First();
            Check(Mathf.Approximately(MoodOffsetOf(a, lovin.MoodDef), lovinGame.Mood / 2f) && Mathf.Approximately(memory.opinionOffset, 2f * lovinGame.Opinion)
                && Mathf.Approximately(lovin.MoodDef.durationDays, lovinGame.MoodDays / 2f),
                "lovin's mood and opinion each have a strength of their own, and share the duration",
                "mood " + MoodOffsetOf(a, lovin.MoodDef) + ", opinion " + memory.opinionOffset + ", " + lovin.MoodDef.durationDays + " days");

            // A love enhancer makes the mood half as strong again, on top of the strength set, and leaves the opinion alone.
            ClearAll();
            GainLovin(b, true);
            float enhanced = MoodOffsetOf(a, lovin.MoodDef), enhancedOpinion = ((Thought_MemorySocial)Memories(a, lovin.MoodDef).First()).opinionOffset;
            GainLovin(c, false);
            float withPlain = MoodOffsetOf(a, lovin.MoodDef);
            Check(Mathf.Approximately(enhanced, lovinGame.Mood / 2f * EnhancerFactor) && Mathf.Approximately(enhancedOpinion, 2f * lovinGame.Opinion)
                && Mathf.Approximately(withPlain, lovinGame.Mood / 2f * (EnhancerFactor + 1f)),
                "the mood strength applies to the stronger mood of lovin' with a love enhancer too, and its opinion is the same as without one",
                "mood " + enhanced + ", with another person without one " + withPlain + ", opinion " + enhancedOpinion);

            // A wedding buff is about no one, so extra ones count for less.
            void AttendWeddings(int times)
            {
                for (int i = 0; i < times; i++)
                {
                    a.needs.mood.thoughts.memories.TryGainMemory(wedding.MoodDef);
                }
            }
            Set(_ => { });
            AttendWeddings(3);
            multiplier = wedding.MoodDef.stackedEffectMultiplier;
            Check(Memories(a, wedding.MoodDef).Count == 3 && multiplier < 1f && Mathf.Approximately(MoodOffsetOf(a, wedding.MoodDef), weddingGame.Mood * (1f + multiplier + multiplier * multiplier)),
                "three weddings attended stack, each extra one counting for less", Describe(Memories(a, wedding.MoodDef)) + ", mood " + MoodOffsetOf(a, wedding.MoodDef));
            Set(s => s.SetMoodLimit(wedding, 1));
            AttendWeddings(3);
            Check(Memories(a, wedding.MoodDef).Count == 1, "at a limit of 1, one of them is left", Describe(Memories(a, wedding.MoodDef)));
            Set(_ => { });
        }

        // How much stronger the game makes the mood of lovin' where either of the two took a love enhancer (JobDriver_Lovin).
        private const float EnhancerFactor = 1.5f;

        // The colonist gains the thought of lovin' with the other pawn as the game gives it, with a love enhancer or without.
        private void GainLovin(Pawn other, bool enhancer)
        {
            Thought_Memory memory = (Thought_Memory)ThoughtMaker.MakeThought(RomanceThoughts.Buffs[GotSomeLovin].MoodDef);
            memory.moodPowerFactor = enhancer ? EnhancerFactor : 1f;
            a.needs.mood.thoughts.memories.TryGainMemory(memory, other);
        }

        // With a mood limit of 3, the colonist is married to b and to someone else, whom they lose: the game's own code for a
        // sale, a kidnapping and a death each takes away the mood and opinion buffs of both marriages, as the notes on the limits
        // say. The lost spouse has no faction and was never on the map, so the game shows the player nothing of it. The marriages
        // end after, and every memory the colonists gained goes.
        private void SpouseLossChecks(RomanceThought married)
        {
            Pawn lost = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, forceGenerateNewPawn: true, canGeneratePawnRelations: false, allowPregnant: false,
                allowAddictions: false, fixedBiologicalAge: 30f, fixedChronologicalAge: 30f));
            MemoryThoughtHandler[] colonists = new[] { a, b, c, d }.Select(p => p.needs.mood.thoughts.memories).ToArray();
            HashSet<Thought_Memory> before = colonists.SelectMany(memories => memories.Memories).ToHashSet();
            try
            {
                a.relations.AddDirectRelation(PawnRelationDefOf.Spouse, b);
                a.relations.AddDirectRelation(PawnRelationDefOf.Spouse, lost);
                foreach ((string how, Action lose) in new (string, Action)[]
                    {
                        ("sale", () => lost.relations.Notify_PawnSold(c)), ("kidnapping", lost.relations.Notify_PawnKidnapped), ("death", () => lost.Kill(null))
                    })
                {
                    ClearAll();
                    Gain(married.MoodDef, b, lost);
                    Gain(married.OpinionDef, b, lost);
                    int mood = Memories(a, married.MoodDef).Count, opinion = Memories(a, married.OpinionDef).Count;
                    lose();
                    List<Thought_Memory> moodLeft = Memories(a, married.MoodDef), opinionLeft = Memories(a, married.OpinionDef);
                    Check(mood == 2 && opinion == 2 && moodLeft.Count == 0 && opinionLeft.Count == 0 && lost.Dead == (how == "death"),
                        "a spouse's " + how + " takes away the mood and opinion buffs of every marriage, as the notes on the limits say",
                        "before, " + mood + " mood and " + opinion + " opinion; after, mood: " + Describe(moodLeft) + "; opinion: " + Describe(opinionLeft) + "; dead " + lost.Dead);
                }
            }
            finally
            {
                a.relations.TryRemoveDirectRelation(PawnRelationDefOf.Spouse, b);
                a.relations.TryRemoveDirectRelation(PawnRelationDefOf.Spouse, lost);
                foreach (MemoryThoughtHandler memories in colonists)
                {
                    foreach (Thought_Memory gained in memories.Memories.Where(memory => !before.Contains(memory)).ToArray())
                    {
                        memories.RemoveMemory(gained);
                    }
                }
            }
        }

        // Two people who go by the same name: the game counts an ordinary mood memory with the same label as one about the same
        // person, so the second marriage's buff counts for less, or at a limit of 1, renews the first's. A penalty's does too.
        private void SameNameChecks(RomanceThought married, GameBuff game)
        {
            RomanceThought rebuffed = RomanceThoughts.Penalties[Rebuffed];
            Name dName = d.Name;
            Dictionary<string, int>[] saved = SaveStored();
            try
            {
                NameTriple name = (NameTriple)dName;
                d.Name = new NameTriple(name.First, b.LabelShort, name.Last);
                Settings.SetMoodLimit(married, 3);
                Settings.SetMoodLimit(rebuffed, 3);
                RomanceThoughts.Apply(Settings);
                ClearAll();
                Gain(married.MoodDef, b, d);
                Gain(rebuffed.MoodDef, b, d);
                float buffs = MoodOffsetOf(a, married.MoodDef), buffShare = 1f + married.MoodDef.stackedEffectMultiplier;
                float penalties = MoodOffsetOf(a, rebuffed.MoodDef), penaltyShare = 1f + rebuffed.MoodDef.stackedEffectMultiplier;
                Check(Memories(a, married.MoodDef).Count == 2 && buffShare < 2f && Mathf.Approximately(buffs, game.Mood * buffShare)
                    && Memories(a, rebuffed.MoodDef).Count == 2 && penaltyShare < 2f && Mathf.Approximately(penalties, VanillaMoodEffect[Rebuffed] * penaltyShare),
                    "with two people who go by the same name, the second's mood buff or penalty counts for less, as the tooltips say", "marriages " + buffs + ", rebuffs " + penalties);

                Settings.SetMoodLimit(married, 1);
                RomanceThoughts.Apply(Settings);
                ClearAll();
                Gain(married.MoodDef, b);
                Memories(a, married.MoodDef)[0].age = 60000;
                Gain(married.MoodDef, d);
                List<Thought_Memory> kept = Memories(a, married.MoodDef);
                Check(kept.Count == 1 && kept[0].otherPawn == b && kept[0].age == 0 && Mathf.Approximately(MoodOffsetOf(a, married.MoodDef), game.Mood),
                    "at a limit of 1, a marriage to someone who goes by the same name renews the first's buff", Describe(kept) + ", age " + string.Join(", ", kept.Select(m => m.age)));
            }
            finally
            {
                d.Name = dName;
                RestoreStored(saved);
                RomanceThoughts.Apply(Settings);
                ClearAll();
            }
        }

        // An opinion thought that gives mood too, as Way Better Romance has the honeymoon phase do, here with or without that
        // mod: the opinion row's limit and duration apply to that mood, nothing else on the page changes it, and the tooltips
        // say so. Lovin's thought, whose mood has a row, has no such note.
        private void HoneymoonMoodChecks(RomanceThought married, GameBuff game)
        {
            const float extra = 15f;
            ThoughtStage stage = married.OpinionDef.stages[0];
            float original = stage.baseMoodEffect;
            Dictionary<string, int>[] saved = SaveStored();
            string note = "MoreOrLessRebuff_OpinionAlsoMood_Desc".Translate("+15").Resolve();
            int[] columns = { SettingsWindow.Limit, SettingsWindow.Strength, SettingsWindow.Duration };
            string[] Tips(RomanceThought t) => new[] { false, true }.SelectMany(opinion => columns.Select(column => SettingsWindow.CellTip(t, Settings, opinion, column) ?? "")).ToArray();
            float Mood(int moodLimit, int opinionLimit)
            {
                Settings.SetMoodLimit(married, moodLimit);
                Settings.SetOpinionLimit(married, opinionLimit);
                RomanceThoughts.Apply(Settings);
                ClearAll();
                Gain(married.MoodDef, b);
                Gain(married.OpinionDef, b);
                return MoodOffsetOf(a, married.MoodDef) + MoodOffsetOf(a, married.OpinionDef);
            }
            try
            {
                Settings.ResetBuffs();
                stage.baseMoodEffect = 0f;
                string plainEvent = SettingsWindow.EventTip(married);
                string[] plain = Tips(married);
                stage.baseMoodEffect = extra;
                string line = SettingsWindow.EventTip(married);
                string[] tips = Tips(married);
                Check(line.StartsWith(plainEvent + "\n", StringComparison.Ordinal) && line.Substring(plainEvent.Length + 1).Quotes(stage.label)
                    && line.Substring(plainEvent.Length).Contains("+15 mood", StringComparison.Ordinal) && tips.SequenceEqual(plain.Select(tip => tip + "\n\n" + note)) && !Tips(RomanceThoughts.Buffs[GotSomeLovin]).Any(tip => tip.Contains("Of the settings here", StringComparison.Ordinal)),
                    "where the honeymoon phase gives mood too, the event's tooltip lists that, and each value's says what changes it", line + " | " + string.Join(" | ", tips));

                float both = Mood(1, 1), moodOff = Mood(0, 1), opinionOff = Mood(1, 0);
                Settings.SetMoodStrength(married, 50);
                Settings.SetOpinionStrength(married, 50);
                Settings.SetMoodDuration(married, 50);
                float half = Mood(1, 1);
                Check(Mathf.Approximately(both, game.Mood + extra) && Mathf.Approximately(moodOff, extra) && Mathf.Approximately(opinionOff, game.Mood) && Mathf.Approximately(half, game.Mood / 2f + extra)
                    && Mathf.Approximately(stage.baseMoodEffect, extra) && Mathf.Approximately(married.OpinionDef.durationDays, game.OpinionDays),
                    "that mood goes with the opinion limit, not the mood one, and no strength changes it, as the note says",
                    "both on " + both + ", mood limit 0 " + moodOff + ", opinion limit 0 " + opinionOff + ", both strengths at 50% " + half);
                HoneymoonStageChecks(married, columns);
                MissingLabelChecks(married);
            }
            finally
            {
                stage.baseMoodEffect = original;
                RestoreStored(saved);
                RomanceThoughts.Apply(Settings);
                ClearAll();
            }
        }

        // The same with a second stage, as another mod's thought can have: a colonist gets the mood of the memory's own stage, so
        // the tooltips give one number only where every stage gives the same.
        private void HoneymoonStageChecks(RomanceThought married, int[] columns)
        {
            List<ThoughtStage> stages = married.OpinionDef.stages;
            ThoughtStage[] saved = stages.ToArray();
            ThoughtStage first = stages[0], second = new ThoughtStage { label = "second honeymoon", baseOpinionOffset = first.baseOpinionOffset };
            float original = first.baseMoodEffect;
            // What the tooltips say about the mood: the event's last line, and the end of each value's.
            string Said() => string.Join(" | ", new[] { false, true }
                .SelectMany(opinion => columns.Select(column => SettingsWindow.CellTip(married, Settings, opinion, column) ?? ""))
                .Select(tip => tip.Split("\n\n").Last()).Distinct().Prepend(SettingsWindow.EventTip(married).Split('\n').Last()));
            // Not Resolve for the event's line: it colors the number of days, which the event's tooltip doesn't.
            string Line(string key, string label, string effects) => key.Translate(label, effects, "PeriodDays".Translate("30"));
            string Expected(string line, string note, string effects) => Line(line, first.label, effects) + " | " + note.Translate(effects).Resolve();
            const string byStageLine = "MoreOrLessRebuff_MoodByStageTip", byStageNote = "MoreOrLessRebuff_OpinionAlsoMoodByStage_Desc";
            try
            {
                Settings.ResetBuffs();
                RomanceThoughts.Apply(Settings);
                first.baseMoodEffect = 0f;
                string opinionLine = SettingsWindow.EventTip(married).Split('\n').Last();
                stages.Add(second);
                List<string> wrong = new List<string>();
                void Tell(string what, float firstMood, float secondMood, string expected)
                {
                    first.baseMoodEffect = firstMood;
                    second.baseMoodEffect = secondMood;
                    string said = Said();
                    if (expected != null ? said != expected : said.Contains("Of the settings here", StringComparison.Ordinal) || !said.StartsWith(opinionLine, StringComparison.Ordinal))
                    {
                        wrong.Add(what + ": " + said);
                    }
                }
                Tell("neither", 0f, 0f, null);
                Tell("both alike", 15f, 15f, Expected("MoreOrLessRebuff_MoodTip", "MoreOrLessRebuff_OpinionAlsoMood_Desc", "+15"));
                Tell("both, not alike", 15f, -5f, Expected(byStageLine, byStageNote, "+15 / -5"));
                Tell("the second alone", 0f, 15f, Expected(byStageLine, byStageNote, "0 / +15"));
                List<float> moods = new List<float>();
                for (int i = 0; i < stages.Count; i++)
                {
                    ClearAll();
                    a.needs.mood.thoughts.memories.TryGainMemory(ThoughtMaker.MakeThought(married.OpinionDef, i), b);
                    moods.Add(MoodOffsetOf(a, married.OpinionDef));
                }
                Check(wrong.Count == 0 && moods.SequenceEqual(new[] { 0f, 15f }), "where its stages give different mood, the tooltips give each stage's, as a colonist gets that of the memory's own stage",
                    string.Join("; ", wrong) + "; in the game, " + string.Join(" and ", moods));

                stages[0] = null;
                string eventLine = SettingsWindow.EventTip(married).Split('\n').Last();
                string limitNote = SettingsWindow.CellTip(married, Settings, true, SettingsWindow.Limit).Split("\n\n").Last();
                Check(eventLine == Line(byStageLine, second.label, "0 / +15") && limitNote == byStageNote.Translate("0 / +15").Resolve(),
                    "with its first stage null, which gives none, they say so too", eventLine + " | " + limitNote);

                // Stages that give the same as another are listed too, wherever they come.
                stages[0] = first;
                stages.Add(new ThoughtStage { label = "third honeymoon", baseOpinionOffset = first.baseOpinionOffset, baseMoodEffect = 15f });
                wrong.Clear();
                Tell("the third alone", 0f, 0f, Expected(byStageLine, byStageNote, "0 / 0 / +15"));
                Tell("all but the second", 15f, 0f, Expected(byStageLine, byStageNote, "+15 / 0 / +15"));
                Tell("all three alike", 15f, 15f, Expected("MoreOrLessRebuff_MoodTip", "MoreOrLessRebuff_OpinionAlsoMood_Desc", "+15"));
                Check(wrong.Count == 0, "of three stages, two of which give the same, the tooltips give all three", string.Join("; ", wrong));
            }
            finally
            {
                stages.Clear();
                stages.AddRange(saved);
                first.baseMoodEffect = original;
                ClearAll();
            }
        }

        // Another mod's thought can lack a label, or have an empty one: each line of the event's tooltip then names it by the
        // next text it has, down to the `defName`, never by nothing.
        private void MissingLabelChecks(RomanceThought married)
        {
            ThoughtDef def = married.OpinionDef;
            ThoughtStage first = def.stages[0], second = new ThoughtStage { baseMoodEffect = 15f }, wedding = married.MoodDef.stages[0];
            float mood = first.baseMoodEffect;
            string label = first.label, social = first.labelSocial, defLabel = def.label, weddingLabel = wedding.label, weddingSocial = wedding.labelSocial;
            List<string> wrong = new List<string>();
            void Named(string firstLabel, string firstSocial, string ofDef, string secondLabel, string opinionName, string moodName)
            {
                (first.label, first.labelSocial, def.label, second.label) = (firstLabel, firstSocial, ofDef, secondLabel);
                string[] lines = SettingsWindow.EventTip(married).Split('\n');
                if (!lines[^2].Quotes(opinionName) || !lines[^1].Quotes(moodName))
                {
                    wrong.Add(lines[^2] + " / " + lines[^1] + ", not " + opinionName + " and " + moodName);
                }
            }
            try
            {
                first.baseMoodEffect = 0f;
                def.stages.Add(second);
                Named("own", "social", "def", "second", "social", "own");
                Named(null, "social", "def", "second", "social", "social");
                Named("", "social", "def", "second", "social", "social");
                Named("own", "", "def", "second", "own", "own");
                Named(null, null, "def", "second", "def", "def");
                Named(null, null, null, "second", "second", "second");
                Named(null, "", "", null, def.defName, def.defName);
                (wedding.label, wedding.labelSocial) = (null, "wed");
                string weddingLine = SettingsWindow.EventTip(married).Split('\n')[^3];
                Check(wrong.Count == 0 && weddingLine.Quotes("wed"), "where a thought's label is missing or empty, the event's tooltip names it by the next text it has, down to its defName",
                    string.Join("; ", wrong.Append(weddingLine)));
            }
            finally
            {
                def.stages.Remove(second);
                first.baseMoodEffect = mood;
                (first.label, first.labelSocial, def.label) = (label, social, defLabel);
                (wedding.label, wedding.labelSocial) = (weddingLabel, weddingSocial);
            }
        }

        // The buffs' tooltips: positive effects with a plus sign, the notes on the Got married limits, and the reasons lovin's
        // limits and duration go together.
        private void BuffTipChecks()
        {
            RomanceThought married = RomanceThoughts.Buffs[GotMarried], lovin = RomanceThoughts.Buffs[GotSomeLovin];
            string Tip(RomanceThought t, bool opinion, int column) => SettingsWindow.CellTip(t, Settings, opinion, column) ?? "";
            Settings.SetMoodStrength(married, 50);
            string strength = Tip(married, false, SettingsWindow.Strength), opinionStrength = Tip(married, true, SettingsWindow.Strength), eventTip = SettingsWindow.EventTip(married);
            Check(strength == "MoreOrLessRebuff_MoodStrengthTip".Translate("+20", "+40").Resolve() && opinionStrength == "MoreOrLessRebuff_Buff_OpinionStrengthTip".Translate("+40", "+40").Resolve()
                && eventTip.Split('\n').Count(line => line.Contains("+40", StringComparison.Ordinal)) == 2,
                "the tooltips give a buff's effect with a plus sign", strength + " | " + opinionStrength + " | " + eventTip);
            string penalty = Tip(RomanceThoughts.Penalties[Rebuffed], false, SettingsWindow.Strength), effect = Number(VanillaMoodEffect[Rebuffed]);
            Check(penalty == "MoreOrLessRebuff_MoodStrengthTip".Translate(effect, effect).Resolve() && !penalty.Contains('+'), "and a penalty's with a minus sign", penalty);

            string moodNote = married.Def.MoodLimitNote, opinionNote = married.Def.OpinionLimitNote;
            string[] moodTip = Tip(married, false, SettingsWindow.Limit).Split("\n\n"), opinionTip = Tip(married, true, SettingsWindow.Limit).Split("\n\n");
            Check(!moodNote.NullOrEmpty() && !opinionNote.NullOrEmpty() && moodTip.Length == 2 && moodTip[1] == moodNote && opinionTip.Length == 2 && opinionTip[1] == opinionNote,
                "the tooltips of the Got married limits give the game's own, then the def's note on each", string.Join(" / ", moodTip) + " | " + string.Join(" / ", opinionTip));
            Check(RomanceThoughts.All.Where(t => t != married).All(t => t.Def.MoodLimitNote == null && t.Def.OpinionLimitNote == null), "no other event has such a note");

            string moodShared = "MoreOrLessRebuff_Buff_LimitSharedOpinion_Desc".Translate(lovin.Label).Resolve();
            string opinionShared = "MoreOrLessRebuff_Buff_LimitSharedMood_Desc".Translate(lovin.Label).Resolve();
            Check(Tip(lovin, false, SettingsWindow.Limit).Split("\n\n").Contains(moodShared) && Tip(lovin, true, SettingsWindow.Limit).Split("\n\n").Contains(opinionShared)
                && Tip(lovin, true, SettingsWindow.Duration) == "MoreOrLessRebuff_Buff_DurationShared_Desc".Translate().Resolve(),
                "the tooltips of lovin's limits say that both apply to the one thought, and that of its opinion duration that the mood one sets it",
                Tip(lovin, false, SettingsWindow.Limit) + " | " + Tip(lovin, true, SettingsWindow.Limit) + " | " + Tip(lovin, true, SettingsWindow.Duration));

            Settings.SetMoodLimit(married, 0);
            Settings.SetOpinionLimit(married, 0);
            Settings.SetOpinionStrength(married, 33);
            string existing = "MoreOrLessRebuff_Buff_OffExisting".Translate().Resolve(), nothing = "MoreOrLessRebuff_Buff_OffNothing".Translate().Resolve();
            Check(Tip(married, false, SettingsWindow.Strength).EndsWith(existing, StringComparison.Ordinal) && Tip(married, false, SettingsWindow.Duration).EndsWith(existing, StringComparison.Ordinal)
                && Tip(married, true, SettingsWindow.Strength).EndsWith(nothing, StringComparison.Ordinal) && Tip(married, true, SettingsWindow.Duration).EndsWith(existing, StringComparison.Ordinal)
                && Tip(married, true, SettingsWindow.Strength).Contains("MoreOrLessRebuff_Buff_OpinionRounded_Desc".Translate().Resolve(), StringComparison.Ordinal),
                "with a buff off, or an opinion buff that isn't whole, the tooltips say so in the buffs' own words", Tip(married, true, SettingsWindow.Strength));
            Settings.ResetBuffs();
        }

        // In English, no text of one tab names the other's kind, but for the Vanilla buttons', which each say what they leave
        // alone. The texts both tabs show name neither.
        private void TabTextChecks()
        {
            const string buffPrefix = "MoreOrLessRebuff_Buff_", prefix = "MoreOrLessRebuff_";
            string[] vanilla = { "MoreOrLessRebuff_Preset_Vanilla_Desc", buffPrefix + "Preset_Vanilla_Desc" };
            List<string> wrong = new List<string>();
            foreach (string key in TranslationKeys.All.Except(vanilla))
            {
                bool forBuffs = key.StartsWith(buffPrefix, StringComparison.Ordinal);
                bool forPenalties = !forBuffs && (TranslationKeys.All.Contains(string.Concat(buffPrefix, key.AsSpan(prefix.Length))) || key.StartsWith(prefix + "Preset_", StringComparison.Ordinal));
                string text = key.Translate().RawText;
                if ((!forPenalties && NamesPenalty(text)) || (!forBuffs && NamesBuff(text) && key != prefix + "TabBuffs"))
                {
                    wrong.Add(key + ": " + text);
                }
            }
            Check(wrong.Count == 0, "the texts of the Buffs tab name no penalty, those of the Rebuffs tab no buff, and those of both neither", string.Join(" | ", wrong));
            Check(vanilla.All(key => NamesPenalty(key.Translate()) && NamesBuff(key.Translate())), "each tab's Vanilla button says that it leaves the other tab's alone");
        }

        private static bool NamesPenalty(string text) => text.Contains("penalt", StringComparison.OrdinalIgnoreCase);

        // "Rebuff", as in the mod's name, isn't one.
        private static bool NamesBuff(string text) => text.Replace("rebuff", "", StringComparison.OrdinalIgnoreCase).Contains("buff", StringComparison.OrdinalIgnoreCase);

        // The page's tabs, from the page's corner, as the game lays them out: TabDrawer.DrawTabs draws each 200 wide, or less
        // where the page has no room for that, and 32 high, 10 of its width under the one before.
        private static Rect TabRect(bool buffs) => TabRect(buffs, SettingsRect.width);
        private static Rect TabRect(bool buffs, float pageWidth)
        {
            float width = Math.Min(200f, (pageWidth + 10f) / 2f);
            return new Rect(buffs ? width - 10f : 0f, 1f, width, 32f);
        }

        // A button's index in SettingsWindow.LastButtons on the Buffs tab, where the one Vanilla button comes first.
        private const int VanillaBuffButton = 0;
        private static int BuffButton(int row, bool opinion, int column, bool plus) => 1 + ButtonsPerEvent * row + (opinion ? ButtonsPerEvent / 2 : 0) + 2 * column + (plus ? 1 : 0);

        // The buttons the Buffs tab leaves out: all of a wedding's opinion, which there is none of, and lovin's opinion duration,
        // which its mood sets.
        private static readonly int[] NoBuffButtons = Enumerable.Range(0, 2).Select(i => BuffButton(GotSomeLovin, true, SettingsWindow.Duration, false) + i)
            .Concat(Enumerable.Range(0, ButtonsPerEvent / 2).Select(i => BuffButton(AttendedWedding, true, SettingsWindow.Limit, false) + i)).ToArray();

        // What is wrong with the buttons drawn on the Buffs tab in the settings window's space: it has a Vanilla button, and [-]
        // and [+] for each value of each buff but the ones to leave out, all of them in the page. Empty if nothing is.
        private static string BuffButtonsWrong(List<Rect> buttons, int[] none)
        {
            if (buttons == null)
            {
                return "not drawn";
            }
            int count = 1 + ButtonsPerEvent * RomanceThoughts.Buffs.Count;
            int[] empty = Enumerable.Range(0, buttons.Count).Where(i => buttons[i] == default).ToArray();
            Rect[] outside = buttons.Where(r => r != default && !(r.xMin >= 0f && r.yMin >= 32f && r.xMax <= SettingsRect.width && r.yMax <= SettingsRect.height)).ToArray();
            return buttons.Count == count && empty.SequenceEqual(none) && outside.Length == 0 ? ""
                : buttons.Count + " buttons, not " + count + "; empty: " + string.Join(", ", empty) + ", not " + string.Join(", ", none) + "; outside the page: " + string.Join(", ", outside);
        }

        /// <summary>How many buttons the page has on the tab it shows.</summary>
        private static int ButtonCount() =>
            SettingsWindow.BuffsTab ? 1 + ButtonsPerEvent * RomanceThoughts.Buffs.Count : MoreOrLessRebuffSettings.AllPresets.Count + ButtonsPerEvent * RomanceThoughts.Penalties.Count;

        // The buffs as the screenshot shows them: a value above the game's and one below it, one off, and one longer.
        private static BuffSettings[] ShotBuffs => BuffsLike((GotMarried, s => s with { MoodLimit = 2, OpinionLimit = 0 }), (GotSomeLovin, s => s with { MoodStrength = 50 }),
            (AttendedWedding, s => s with { MoodDuration = 150 }));

        private static void SetShotBuffs()
        {
            IReadOnlyList<RomanceThought> buffs = RomanceThoughts.Buffs;
            Settings.ResetBuffs();
            Settings.SetMoodLimit(buffs[GotMarried], 2);
            Settings.SetOpinionLimit(buffs[GotMarried], 0);
            Settings.SetMoodStrength(buffs[GotSomeLovin], 50);
            Settings.SetMoodDuration(buffs[AttendedWedding], 150);
        }

        // After Clicks, which end with the penalties at the defaults, on the Rebuffs tab: a click on the Buffs tab, which must
        // show the buffs as they were set before those clicks, so that no penalty button changed them; then buttons of each kind
        // there, its Vanilla, which must leave the penalties at the defaults, and the Rebuffs tab.
        private static Click[] BuffClicks()
        {
            BuffSettings[] buffs = ShotBuffs;
            Click OnBuffs(Func<Rect> target, string what, params (int Buff, Func<BuffSettings, BuffSettings> Change)[] changes)
            {
                BuffSettings[] expected = buffs = buffs.Select((s, i) => changes.Where(c => c.Buff == i).Aggregate(s, (settings, c) => c.Change(settings))).ToArray();
                return new Click(target, what, () => TabValues(true, expected));
            }
            Click Button(int row, bool opinion, int column, bool plus, string what, params (int, Func<BuffSettings, BuffSettings>)[] changes) =>
                OnBuffs(() => SettingsWindow.LastButtons[BuffButton(row, opinion, column, plus)], what, changes);
            Click[] clicks =
            {
                OnBuffs(() => TabRect(true), "the Buffs tab"),
                Button(GotMarried, false, SettingsWindow.Limit, true, "Got married's mood [+]", (GotMarried, s => s with { MoodLimit = 3 })),
                Button(GotMarried, true, SettingsWindow.Strength, true, "Got married's opinion strength [+], which does nothing while its limit is off"),
                Button(GotMarried, true, SettingsWindow.Limit, true, "Got married's opinion [+], from off", (GotMarried, s => s with { OpinionLimit = 1 })),
                Button(GotMarried, true, SettingsWindow.Duration, false, "Got married's opinion duration [-]", (GotMarried, s => s with { OpinionDuration = 90 })),
                Button(GotSomeLovin, true, SettingsWindow.Limit, false, "lovin's opinion [-], from no limit", (GotSomeLovin, s => s with { OpinionLimit = MoreOrLessRebuffSettings.Highest })),
                Button(GotSomeLovin, false, SettingsWindow.Duration, true, "lovin's mood duration [+]", (GotSomeLovin, s => s with { MoodDuration = 110 })),
                Button(AttendedWedding, false, SettingsWindow.Strength, true, "Attended a wedding's mood strength [+]", (AttendedWedding, s => s with { MoodStrength = 110 })),
                new Click(() => SettingsWindow.LastButtons[VanillaBuffButton], "the Buffs tab's Vanilla", () => TabValues(true, BuffsLike())),
                new Click(() => TabRect(false), "the Rebuffs tab", () => TabValues(false, BuffsLike()))
            };
            return clicks;
        }

        // Whether the page shows this tab, with the buffs as given and the penalties at the defaults, in the settings and the game.
        private static (bool Right, string Detail) TabValues(bool buffsTab, BuffSettings[] buffs)
        {
            string wrong = BuffsWrong(buffs);
            (bool penaltiesRight, string penalties) = OwnValues(Enumerable.Repeat(1, BuiltIns.Length).ToArray(), VanillaOpinion, Percents());
            return (SettingsWindow.BuffsTab == buffsTab && wrong.Length == 0 && penaltiesRight,
                "on the " + (SettingsWindow.BuffsTab ? "Buffs" : "Rebuffs") + " tab" + (wrong.Length > 0 ? "; " + wrong : "") + (penaltiesRight ? "" : "; penalties: " + penalties));
        }

        private string buffsShotPath;
        private float buffsHeight = -1f, longBuffsHeight = -2f;
        private bool buffsFitted, buffsScrolled = true, longBuffsShortened;
        private List<Rect> buffsButtons;
        private string buffsTips = "not drawn", penaltiesTips = "not drawn", tabTips = "not drawn", narrowTabTips = "not drawn", tabScrolls = "not drawn";

        // From GameComponentOnGUI, in main with a window: the page on its Buffs tab. It goes back to the Rebuffs tab after.
        private void BuffPageDraws()
        {
            Dictionary<string, int>[] saved = SaveStored();
            bool edges = DebugViewSettings.drawTooltipEdges;
            string[] tabKeys = { "MoreOrLessRebuff_TabRebuffs", "MoreOrLessRebuff_TabBuffs" };
            string[] originals = null, labels = null;
            // But the Vanilla button's name, which the tab's introduction, a paragraph that rightly grows, gives too.
            string[] keys = LongTextKeys().Where(key => key != "MoreOrLessRebuff_Preset_Vanilla").Concat(tabKeys).ToArray();
            try
            {
                penaltiesTips = WrongTips(false);
                SettingsWindow.BuffsTab = true;
                buffsHeight = SettingsWindow.Draw(SettingsRect, Settings);
                buffsFitted = SettingsWindow.LastDrawFitted;
                buffsScrolled = SettingsWindow.LastDrawScrolled;
                buffsButtons = SettingsWindow.LastButtons.ToList();
                buffsTips = WrongTips(true);
                narrowTabTips = NarrowTabTips(tabKeys);

                // Each tab's rows scroll on their own.
                Rect shortPage = new Rect(SettingsRect.x, SettingsRect.y, SettingsRect.width, ShortPageHeight);
                PageScroll = new Vector2(0f, 30f);
                SettingsWindow.Draw(shortPage, Settings);
                bool scrolls = SettingsWindow.LastDrawScrolled;
                float buffs = PageScroll.y;
                SettingsWindow.BuffsTab = false;
                PageScroll = Vector2.zero;
                SettingsWindow.Draw(shortPage, Settings);
                float penalties = PageScroll.y;
                SettingsWindow.BuffsTab = true;
                float buffsAfter = PageScroll.y;
                PageScroll = Vector2.zero;
                tabScrolls = scrolls && buffs == 30f && penalties == 0f && buffsAfter == 30f ? ""
                    : "the Buffs tab scrolls " + scrolls + ", to " + buffs + ", then " + buffsAfter + "; the Rebuffs tab at " + penalties;

                // With texts too long, as in LongTextChecks. The game offers a tab's tooltip only with the mouse over the tab.
                Settings.SetMoodLimit(RomanceThoughts.Buffs[GotMarried], 3);
                longBuffsHeight = SettingsWindow.Draw(SettingsRect, Settings);
                originals = MakeTextsLong(keys);
                labels = MakeLabelsLong();
                float longHeight = SettingsWindow.Draw(SettingsRect, Settings);
                longBuffsShortened = !SettingsWindow.LastDrawFitted && longHeight == longBuffsHeight;
                IDictionary activeTips = ActiveTips();
                List<string> wrong = new List<string>();
                foreach (bool tab in new[] { false, true })
                {
                    int id = new TipSignal(tabKeys[tab ? 1 : 0].Translate().Resolve()).uniqueId;
                    activeTips.Remove(id);
                    DrawWithMouseAt(SettingsRect, TabRect(tab).center);
                    if (!activeTips.Contains(id))
                    {
                        wrong.Add(tabKeys[tab ? 1 : 0]);
                    }
                }
                tabTips = string.Join(", ", wrong);
            }
            finally
            {
                if (originals != null)
                {
                    RestoreTexts(keys, originals);
                }
                if (labels != null)
                {
                    RestoreLabels(labels);
                }
                DebugViewSettings.drawTooltipEdges = edges;
                RestoreStored(saved);
                SettingsWindow.BuffsTab = false;
            }
        }

        // In a page too narrow for two tabs 200 wide, the game draws them narrower. There, a name that fits such a tab but not
        // a narrower one must be cut short, with the full name as the tab's tooltip, and in the settings window's space, not.
        // Returns the tabs that got it wrong. The language's own names come back after.
        private static string NarrowTabTips(string[] tabKeys)
        {
            Dictionary<string, LoadedLanguage.KeyedReplacement> keyed = LanguageDatabase.activeLanguage.keyedReplacements;
            string[] originals = tabKeys.Select(key => keyed[key].value).ToArray();
            GameFont font = Text.Font;
            List<string> wrong = new List<string>();
            try
            {
                // A tab's slanted ends take 40 of its width: a tab 200 wide has 160 for its name, and one 155 wide, 115.
                Text.Font = GameFont.Small;
                foreach (string key in tabKeys)
                {
                    while (Text.CalcSize(keyed[key].value).x < 130f)
                    {
                        keyed[key].value += "n";
                    }
                }
                Text.Font = font;
                IDictionary activeTips = ActiveTips();
                foreach (float width in new[] { 300f, SettingsRect.width })
                {
                    foreach (bool tab in new[] { false, true })
                    {
                        string name = tabKeys[tab ? 1 : 0].Translate().Resolve();
                        int id = new TipSignal(name).uniqueId;
                        activeTips.Remove(id);
                        DrawWithMouseAt(new Rect(SettingsRect.x, SettingsRect.y, width, SettingsRect.height), TabRect(tab, width).center);
                        if (activeTips.Contains(id) != (width < SettingsRect.width))
                        {
                            wrong.Add(name + " in a page " + width + " wide, tooltip " + activeTips.Contains(id));
                        }
                        activeTips.Remove(id);
                    }
                }
            }
            finally
            {
                Text.Font = font;
                RestoreTexts(tabKeys, originals);
            }
            return string.Join(", ", wrong);
        }

        // What is wrong with the tooltips the page offers on a tab, all of them shown as in TooltipChecks: each event's, each
        // value's and each header's in the tab's own words must be there, and none may name the other tab's kind, but Vanilla's.
        private static string WrongTips(bool buffs)
        {
            DebugViewSettings.drawTooltipEdges = true;
            SettingsWindow.BuffsTab = buffs;
            IDictionary activeTips = ActiveTips();
            activeTips.Clear();
            SettingsWindow.Draw(SettingsRect, Settings);
            HashSet<string> shown = activeTips.Values.Cast<ActiveTip>().Select(tip => tip.signal.text ?? tip.signal.textGetter()).ToHashSet();
            activeTips.Clear();
            string prefix = buffs ? "MoreOrLessRebuff_Buff_" : "MoreOrLessRebuff_";
            string vanilla = (prefix + "Preset_Vanilla_Desc").Translate().Resolve();
            List<string> expected = new[] { "ColumnLimit_Desc", "ColumnStrength_Desc", "ColumnDuration_Desc" }.Select(key => (prefix + key).Translate().Resolve()).Append(vanilla).ToList();
            foreach (RomanceThought t in buffs ? RomanceThoughts.Buffs : RomanceThoughts.Penalties)
            {
                expected.Add(SettingsWindow.EventTip(t));
                foreach (bool opinion in new[] { false, true })
                {
                    expected.AddRange(new[] { SettingsWindow.Limit, SettingsWindow.Strength, SettingsWindow.Duration }
                        .Select(column => SettingsWindow.CellTip(t, Settings, opinion, column)).Where(tip => tip != null));
                }
            }
            string[] missing = expected.Where(tip => !shown.Contains(tip)).ToArray();
            string[] other = shown.Where(tip => tip != vanilla && (buffs ? NamesPenalty(tip) : NamesBuff(tip))).ToArray();
            return string.Join("; ", missing.Select(tip => "missing: " + tip).Concat(other.Select(tip => "names the other kind: " + tip)));
        }

        private void BuffPageChecks()
        {
            if (buffsShotPath != null)
            {
                Check(File.Exists(buffsShotPath), "the screenshot of the Buffs tab was saved", buffsShotPath);
            }
            Check(buffsHeight > 0f && buffsHeight <= SettingsRect.height && buffsFitted && !buffsScrolled,
                "the Buffs tab fits the settings window, with every text in its space, and shows every row without scrolling",
                "used " + buffsHeight + " of " + SettingsRect.height + ", fitted " + buffsFitted + ", scrolled " + buffsScrolled);
            string buttonsWrong = BuffButtonsWrong(buffsButtons, NoBuffButtons);
            Check(buttonsWrong.Length == 0,
                "it has a Vanilla button, and [-] and [+] for each value of each buff, but for a wedding's opinion, which there is none of, and lovin's opinion duration, which its mood sets", buttonsWrong);
            Check(buffsTips.Length == 0, "the Buffs tab offers every tooltip, and none names a penalty but its Vanilla button's", buffsTips);
            Check(penaltiesTips.Length == 0, "the Rebuffs tab offers every tooltip, and none names a buff but its Vanilla button's", penaltiesTips);
            Check(tabScrolls.Length == 0, "each tab keeps a scroll position of its own", tabScrolls);
            Check(longBuffsHeight > 0f && longBuffsShortened, "with texts too long for their space, the Buffs tab keeps its height and shortens them",
                "height as usual " + longBuffsHeight + ", shortened at that height " + longBuffsShortened);
            Check(tabTips.Length == 0, "a tab's name cut short has a tooltip with the full name, with the mouse over the tab", "missing: " + tabTips);
            Check(narrowTabTips.Length == 0, "so does one cut short only because the page is narrow, where the game draws narrower tabs", narrowTabTips);
        }

        // addon: the add-on's buff with the limit, strength and duration that addon saves, in the settings and the game.
        private const int AdmiredLimit = 3, AdmiredStrength = 150, AdmiredDuration = 50;
        private static readonly string[] AdmiredLines =
        {
            "<opinion_MLRTest_Admired>3</opinion_MLRTest_Admired>", "<opinionStrength_MLRTest_Admired>150</opinionStrength_MLRTest_Admired>",
            "<opinionDuration_MLRTest_Admired>50</opinionDuration_MLRTest_Admired>"
        };

        private void CheckAdmired(RomanceThought admired, string what)
        {
            ThoughtDef def = DefDatabase<ThoughtDef>.GetNamed("MLRTest_Admired");
            float offset = def.stages[0].baseOpinionOffset;
            Check(Settings.OpinionLimit(admired) == AdmiredLimit && Settings.OpinionStrength(admired) == AdmiredStrength && Settings.OpinionDuration(admired) == AdmiredDuration
                && def.stackLimitForSameOtherPawn == AdmiredLimit && Mathf.Approximately(offset, 18f) && Mathf.Approximately(def.durationDays, 3.5f),
                what, "settings " + Settings.OpinionLimit(admired) + ", " + Settings.OpinionStrength(admired) + "% and " + Settings.OpinionDuration(admired) + "%, game "
                    + def.stackLimitForSameOtherPawn + ", " + offset + " and " + def.durationDays + " days");
        }

        // From AddOnPageDraws, in addon with a window: the Buffs tab with the add-on's buff, after addon changed its settings.
        // The game's language worker, which sees each text the game fills in, tells whether the line with the current settings
        // says "Custom". The worker and the Rebuffs tab come back after.
        private float addOnBuffsHeight = -1f;
        private bool addOnBuffsFitted, addOnBuffsScrolled = true, addOnBuffsCustom;
        private List<Rect> addOnBuffsButtons;
        private void AddOnBuffPageDraw()
        {
            LoadedLanguage language = LanguageDatabase.activeLanguage;
            FieldInfo workerField = typeof(LoadedLanguage).GetField("workerInt", BindingFlags.NonPublic | BindingFlags.Instance);
            LanguageWorker worker = language.Worker;
            TextsSeenWorker seen = new TextsSeenWorker();
            try
            {
                workerField.SetValue(language, seen);
                _ = "MoreOrLessRebuff_Current".Translate("MoreOrLessRebuff_Custom".Translate()).Resolve();
                string custom = seen.Texts.LastOrDefault();
                seen.Texts.Clear();
                SettingsWindow.BuffsTab = true;
                addOnBuffsHeight = SettingsWindow.Draw(SettingsRect, Settings);
                addOnBuffsFitted = SettingsWindow.LastDrawFitted;
                addOnBuffsScrolled = SettingsWindow.LastDrawScrolled;
                addOnBuffsButtons = SettingsWindow.LastButtons.ToList();
                addOnBuffsCustom = custom != null && seen.Texts.Contains(custom);
            }
            finally
            {
                workerField.SetValue(language, worker);
                SettingsWindow.BuffsTab = false;
            }
        }

        // The texts the game fills in, as they come out.
        private sealed class TextsSeenWorker : LanguageWorker_English
        {
            public List<string> Texts { get; } = new List<string>();

            public override string PostProcessed(string str)
            {
                string text = base.PostProcessed(str);
                Texts.Add(text);
                return text;
            }
        }

        private void AddOnBuffPageChecks()
        {
            Check(addOnBuffsHeight > 0f && addOnBuffsHeight <= SettingsRect.height && addOnBuffsFitted && !addOnBuffsScrolled && addOnBuffsCustom,
                "with the add-on's buff, the Buffs tab still fits the settings window, with every text in its space, and shows every row without scrolling and the current settings as Custom",
                "used " + addOnBuffsHeight + " of " + SettingsRect.height + ", fitted " + addOnBuffsFitted + ", scrolled " + addOnBuffsScrolled + ", custom " + addOnBuffsCustom);
            int admired = RomanceThoughts.Buffs.ToList().FindIndex(t => t.key == "MLRTest_Admired");
            int[] none = NoBuffButtons.Concat(Enumerable.Range(0, ButtonsPerEvent / 2).Select(i => BuffButton(admired, false, SettingsWindow.Limit, false) + i)).OrderBy(i => i).ToArray();
            string wrong = BuffButtonsWrong(addOnBuffsButtons, none);
            Check(wrong.Length == 0, "it has [-] and [+] for each value of the add-on's buff's opinion, and none for a mood it doesn't have", wrong);
        }
    }
}
