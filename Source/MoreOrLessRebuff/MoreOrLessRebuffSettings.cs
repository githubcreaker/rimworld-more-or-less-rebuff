using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml;
using Verse;

namespace MoreOrLessRebuff
{
    /// <summary>
    /// How many of each romance penalty and buff a colonist can have at once, how strong it is and how long it lasts, by
    /// event (<see cref="RomanceThought"/>). Kept in RimWorld's Config folder, not in saves.
    /// </summary>
    public class MoreOrLessRebuffSettings : ModSettings
    {
        /// <summary>A limit that follows the game's own value, whatever the game version sets it to.</summary>
        public const int Vanilla = -1;

        /// <summary>The lowest limit the settings page offers: 0, which turns the effect off.</summary>
        public const int Lowest = 0;

        /// <summary>The highest limit the settings page offers, unless the game's own value is higher.</summary>
        public const int Highest = 10;

        /// <summary>What a preset button on the Rebuffs tab gives the penalties. None changes a buff.</summary>
        public enum Preset
        {
            /// <summary>Every limit, strength and duration as the game sets it.</summary>
            Vanilla,

            /// <summary>Less Rebuff's original behavior: mood penalties don't stack, opinion penalties stack as in the game.</summary>
            LessRebuff,

            /// <summary>Neither mood nor opinion penalties stack.</summary>
            LessRebuffOpinion
        }

        /// <summary>
        /// Every preset, in the order the Rebuffs tab shows them. A read-only wrapper, as <see cref="RomanceThoughts.All"/> is.
        /// </summary>
        public static readonly IReadOnlyList<Preset> AllPresets = Array.AsReadOnly(new[] { Preset.Vanilla, Preset.LessRebuff, Preset.LessRebuffOpinion });

        // The limits the player has set, by event key: Vanilla to follow the game's own limit, or 0 and up. A limit set to
        // the game's own value with the page's buttons is kept as Vanilla too. A preset keeps its own values (see
        // ApplyPreset). Each is kept as set, also when it is the event's default: an add-on's update, or a later version
        // of this mod, can change that, and a limit the player never set follows it. Keyed, not by the events' order, so
        // that the limits of an event that isn't in the game now, as when another mod that adds it is turned off, stay in
        // the file for when it is back.
        private readonly Dictionary<string, int> moodLimits = new Dictionary<string, int>();
        private readonly Dictionary<string, int> opinionLimits = new Dictionary<string, int>();

        /// <summary>The mood limit in effect for the event.</summary>
        public int MoodLimit(RomanceThought t)
        {
            ArgumentNullException.ThrowIfNull(t);
            int limit = moodLimits.GetValueOrDefault(t.key, t.DefaultMoodLimit);
            return limit == Vanilla ? t.VanillaMoodLimit : limit;
        }

        /// <summary>The per-person opinion limit in effect for the event.</summary>
        public int OpinionLimit(RomanceThought t)
        {
            ArgumentNullException.ThrowIfNull(t);
            int limit = opinionLimits.GetValueOrDefault(t.key, t.DefaultOpinionLimit);
            return limit == Vanilla ? t.VanillaOpinionLimit : limit;
        }

        /// <summary>
        /// Sets the event's mood limit: <see cref="Vanilla"/> (-1, not "no limit") or the game's own value is stored as
        /// <see cref="Vanilla"/>, to follow the game; 0 (off) and up is kept; and any other negative value clears it, so
        /// the event's default applies, as it does when the settings are loaded. A limit that is kept stays, also when it
        /// is the event's default, which can change later. While the game doesn't have the event's thought, it has no value
        /// of its own to follow, so any limit from 0 up is kept.
        /// </summary>
        public void SetMoodLimit(RomanceThought t, int limit)
        {
            ArgumentNullException.ThrowIfNull(t);
            Store(moodLimits, t.key, t.MoodDef != null && limit == t.VanillaMoodLimit ? Vanilla : limit);
        }

        /// <summary>Sets the event's per-person opinion limit, as <see cref="SetMoodLimit"/> does.</summary>
        public void SetOpinionLimit(RomanceThought t, int limit)
        {
            ArgumentNullException.ThrowIfNull(t);
            Store(opinionLimits, t.key, t.OpinionDef != null && limit == t.VanillaOpinionLimit ? Vanilla : limit);
        }

        // Keeps a limit the page offers, whatever the event's default; any negative value other than Vanilla clears it,
        // so the default applies.
        private static void Store(Dictionary<string, int> limits, string key, int limit)
        {
            if (!IsStored(limit))
            {
                limits.Remove(key);
            }
            else
            {
                limits[key] = limit;
            }
        }

        private static bool IsStored(int limit) => limit == Vanilla || limit >= Lowest;

        /// <summary>A strength or duration as in the game: 100% of its own value.</summary>
        public const int DefaultPercent = 100;

        /// <summary>The lowest strength or duration, as a percentage of the game's own value.</summary>
        public const int LowestPercent = 10;

        /// <summary>The highest strength or duration, as a percentage of the game's own value.</summary>
        public const int HighestPercent = 200;

        /// <summary>The step of the settings page's buttons for strength and duration.</summary>
        public const int PercentStep = 10;

        // The strengths and durations that aren't 100%, by event key, as the limits are: from LowestPercent to
        // HighestPercent, between the page's steps too, as a hand-edited file can give.
        private readonly Dictionary<string, int> moodStrengths = new Dictionary<string, int>();
        private readonly Dictionary<string, int> opinionStrengths = new Dictionary<string, int>();
        private readonly Dictionary<string, int> moodDurations = new Dictionary<string, int>();
        private readonly Dictionary<string, int> opinionDurations = new Dictionary<string, int>();

        /// <summary>
        /// How strong the event's mood effect is, as a percentage of the game's own, which each stage of its thought has for
        /// itself.
        /// </summary>
        public int MoodStrength(RomanceThought t) => Percent(moodStrengths, t);

        /// <summary>How strong the event's opinion effect is, as a percentage of the game's own opinion offset.</summary>
        public int OpinionStrength(RomanceThought t) => Percent(opinionStrengths, t);

        /// <summary>
        /// The duration set for the event's mood effect, as a percentage of the game's own. It applies where the effect
        /// sets its thought's duration (<see cref="RomanceThought.SetsMoodDuration"/>); <see cref="MoodDurationInEffect"/>
        /// gives the one in effect.
        /// </summary>
        public int MoodDuration(RomanceThought t) => Percent(moodDurations, t);

        /// <summary>The duration set for the event's opinion effect, as <see cref="MoodDuration"/>.</summary>
        public int OpinionDuration(RomanceThought t) => Percent(opinionDurations, t);

        /// <summary>
        /// How long the event's mood effect lasts, as a percentage of the game's own duration: its own setting
        /// (<see cref="MoodDuration"/>) where it sets its thought's duration, or else that of the effect on the page that
        /// does, as a thought lasts as long for every effect it gives.
        /// </summary>
        public int MoodDurationInEffect(RomanceThought t)
        {
            ArgumentNullException.ThrowIfNull(t);
            return DurationOf(t.MoodDurationSetBy);
        }

        /// <summary>How long the event's opinion effect lasts, as <see cref="MoodDurationInEffect"/>.</summary>
        public int OpinionDurationInEffect(RomanceThought t)
        {
            ArgumentNullException.ThrowIfNull(t);
            return DurationOf(t.OpinionDurationSetBy);
        }

        private int DurationOf((RomanceThought Event, bool Opinion) effect) => effect.Opinion ? OpinionDuration(effect.Event) : MoodDuration(effect.Event);

        /// <summary>
        /// Sets how strong the event's mood effect is: <see cref="LowestPercent"/> to <see cref="HighestPercent"/> is kept,
        /// between the page's steps too, and any other value gives <see cref="DefaultPercent"/>, as it does when the
        /// settings are loaded.
        /// </summary>
        public void SetMoodStrength(RomanceThought t, int percent) => StorePercent(moodStrengths, t, percent);

        /// <summary>Sets how strong the event's opinion effect is, as <see cref="SetMoodStrength"/> does.</summary>
        public void SetOpinionStrength(RomanceThought t, int percent) => StorePercent(opinionStrengths, t, percent);

        /// <summary>Sets how long the event's mood effect lasts, as <see cref="SetMoodStrength"/> does.</summary>
        public void SetMoodDuration(RomanceThought t, int percent) => StorePercent(moodDurations, t, percent);

        /// <summary>Sets how long the event's opinion effect lasts, as <see cref="SetMoodStrength"/> does.</summary>
        public void SetOpinionDuration(RomanceThought t, int percent) => StorePercent(opinionDurations, t, percent);

        private static int Percent(Dictionary<string, int> percents, RomanceThought t)
        {
            ArgumentNullException.ThrowIfNull(t);
            return percents.GetValueOrDefault(t.key, DefaultPercent);
        }

        // Keeps a percentage only where it isn't 100%. One out of range gives 100% too.
        private static void StorePercent(Dictionary<string, int> percents, RomanceThought t, int percent)
        {
            ArgumentNullException.ThrowIfNull(t);
            if (IsStoredPercent(percent))
            {
                percents[t.key] = percent;
            }
            else
            {
                percents.Remove(t.key);
            }
        }

        private static bool IsStoredPercent(int percent) => percent != DefaultPercent && percent >= LowestPercent && percent <= HighestPercent;

        /// <summary>
        /// The strength or duration one step down (<paramref name="direction"/> below 0) or up (above 0) from
        /// <paramref name="percent"/> on the settings page: to the next multiple of <see cref="PercentStep"/> that way, from
        /// <see cref="LowestPercent"/> to <see cref="HighestPercent"/>; or <paramref name="percent"/> itself if there is no
        /// step that way, or <paramref name="direction"/> is 0.
        /// </summary>
        public static int StepPercent(int percent, int direction)
        {
            if (direction == 0)
            {
                return percent;
            }
            if (direction < 0)
            {
                return percent > LowestPercent ? Math.Clamp((percent - 1) / PercentStep * PercentStep, LowestPercent, HighestPercent) : percent;
            }
            return percent < HighestPercent ? Math.Clamp((percent / PercentStep + 1) * PercentStep, LowestPercent, HighestPercent) : percent;
        }

        /// <summary>
        /// Sets the limits of every penalty in the game to the preset's, and leaves the buffs as they are (see
        /// <see cref="ResetBuffs"/>). Vanilla, and Less Rebuff's opinion limits, follow the game; every 1 is kept as 1, even
        /// where the game's own limit is 1 now, so a later game version or another mod can't change it. Each limit is kept
        /// as the preset sets it, also where it is the event's default, so a later default doesn't change it. Vanilla also
        /// sets every strength and duration to 100%, and the other presets leave them as they are. A preset sets only what
        /// the page shows, which <see cref="CurrentPreset"/> checks: the penalties whose thoughts the game has, and the
        /// durations they set. The other values, and those of an event that isn't in the game now, are left as they are,
        /// for when the thought or event is back.
        /// </summary>
        public void ApplyPreset(Preset preset)
        {
            foreach (RomanceThought t in RomanceThoughts.Penalties)
            {
                if (preset == Preset.Vanilla)
                {
                    SetAsInGame(t);
                    continue;
                }
                if (t.MoodDef != null)
                {
                    Store(moodLimits, t.key, 1);
                }
                if (t.OpinionDef != null)
                {
                    Store(opinionLimits, t.key, preset == Preset.LessRebuffOpinion ? 1 : Vanilla);
                }
            }
        }

        /// <summary>
        /// Sets every buff in the game back to the game's own limits, strengths and durations, as the Vanilla preset does the
        /// penalties, which this leaves as they are.
        /// </summary>
        public void ResetBuffs()
        {
            foreach (RomanceThought t in RomanceThoughts.Buffs)
            {
                SetAsInGame(t);
            }
        }

        // Has each limit of the event that the page shows follow the game, and each such strength and duration at 100%.
        private void SetAsInGame(RomanceThought t)
        {
            if (t.MoodDef != null)
            {
                Store(moodLimits, t.key, Vanilla);
                moodStrengths.Remove(t.key);
                if (t.SetsMoodDuration)
                {
                    moodDurations.Remove(t.key);
                }
            }
            if (t.OpinionDef != null)
            {
                Store(opinionLimits, t.key, Vanilla);
                opinionStrengths.Remove(t.key);
                if (t.SetsOpinionDuration)
                {
                    opinionDurations.Remove(t.key);
                }
            }
        }

        /// <summary>
        /// The limit one step down (<paramref name="direction"/> below 0) or up (above 0) from <paramref name="limit"/> on
        /// the settings page, for an event whose game's own limit is <paramref name="vanilla"/> and whose default is
        /// <paramref name="defaultLimit"/> (<see cref="Vanilla"/> if it follows the game), or <paramref name="limit"/>
        /// itself if there is no step that way, or <paramref name="direction"/> is 0.
        /// </summary>
        /// <remarks>
        /// The page offers <see cref="Lowest"/> (0, with which the game drops the thought as soon as a colonist gains it)
        /// to <see cref="Highest"/>, or to the game's own limit or the event's default if either is higher, so each stays
        /// within reach. Another mod may have set the game's own limit to a negative value, which lifts the limit, and the
        /// page offers that value too, above the highest. (For a mood thought, a repeat from the same person then renews
        /// the one the colonist has instead of adding one.)
        /// </remarks>
        public static int StepLimit(int limit, int vanilla, int defaultLimit, int direction)
        {
            if (direction == 0)
            {
                return limit;
            }
            int highest = Math.Max(Highest, Math.Max(vanilla, defaultLimit));
            if (direction < 0)
            {
                if (limit < 0)
                {
                    return highest;
                }
                return limit > Lowest ? limit - 1 : limit;
            }
            if (limit < 0)
            {
                return limit;
            }
            if (limit < highest)
            {
                return limit + 1;
            }
            return vanilla < 0 ? vanilla : limit;
        }

        /// <summary>
        /// The preset whose limits are all in effect now for the penalties, with, for Vanilla, every strength and duration of
        /// theirs at 100%; or null if they match none. The buffs don't count (see <see cref="BuffsAsInGame"/>).
        /// </summary>
        public Preset? CurrentPreset()
        {
            IReadOnlyList<RomanceThought> events = RomanceThoughts.Penalties;
            foreach (Preset preset in AllPresets)
            {
                bool matches = true;
                foreach (RomanceThought t in events)
                {
                    if (!(preset == Preset.Vanilla ? AsInGame(t) : HasLimits(t, 1, preset == Preset.LessRebuffOpinion ? 1 : t.VanillaOpinionLimit)))
                    {
                        matches = false;
                        break;
                    }
                }
                if (matches)
                {
                    return preset;
                }
            }
            return null;
        }

        /// <summary>
        /// Whether every buff has the game's own limits, strengths and durations, as <see cref="ResetBuffs"/> gives them, and
        /// as this mod's own have by default.
        /// </summary>
        public bool BuffsAsInGame()
        {
            foreach (RomanceThought t in RomanceThoughts.Buffs)
            {
                if (!AsInGame(t))
                {
                    return false;
                }
            }
            return true;
        }

        private bool AsInGame(RomanceThought t) => HasLimits(t, t.VanillaMoodLimit, t.VanillaOpinionLimit) && ValuesAsInGame(t);

        // Whether the event has these limits in effect, each where the game has its thought.
        private bool HasLimits(RomanceThought t, int mood, int opinion) =>
            (t.MoodDef == null || MoodLimit(t) == mood) && (t.OpinionDef == null || OpinionLimit(t) == opinion);

        // Whether each of the event's strengths and durations that does something is 100%: a side's if the game has its
        // thought, and a duration if the event sets it (see RomanceThought.SetsMoodDuration).
        private bool ValuesAsInGame(RomanceThought t) =>
            (t.MoodDef == null || (MoodStrength(t) == DefaultPercent && (!t.SetsMoodDuration || MoodDuration(t) == DefaultPercent)))
            && (t.OpinionDef == null || (OpinionStrength(t) == DefaultPercent && (!t.SetsOpinionDuration || OpinionDuration(t) == DefaultPercent)));

        /// <summary>
        /// Writes each stored value as mood_{key}, moodStrength_{key}, moodDuration_{key}, then opinion_{key} and so on: the
        /// game's events' in their order, then any others'. Loads every such value in the file, whatever events the game
        /// has, as it loads the settings before its defs. Every key can be part of an XML name, as an event whose
        /// <c>defName</c> can't is left out (see <see cref="RomanceThoughts.FindDefs"/>): one that couldn't would stop the
        /// save halfway, with the player's old settings already gone from the file.
        /// </summary>
        public override void ExposeData()
        {
            base.ExposeData();
            (string prefix, Dictionary<string, int> values, Func<int, bool> stored)[] stores =
            {
                ("mood_", moodLimits, IsStored), ("moodStrength_", moodStrengths, IsStoredPercent), ("moodDuration_", moodDurations, IsStoredPercent),
                ("opinion_", opinionLimits, IsStored), ("opinionStrength_", opinionStrengths, IsStoredPercent), ("opinionDuration_", opinionDurations, IsStoredPercent)
            };
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                List<string> keys = RomanceThoughts.All.Select(t => t.key).ToList();
                keys.AddRange(stores.SelectMany(s => s.values.Keys).Except(keys).Distinct().OrderBy(k => k, StringComparer.Ordinal));
                foreach (string key in keys)
                {
                    foreach ((string prefix, Dictionary<string, int> values, _) in stores)
                    {
                        Write(values, prefix, key);
                    }
                }
            }
            else if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                foreach ((_, Dictionary<string, int> values, _) in stores)
                {
                    values.Clear();
                }
                foreach (XmlNode node in Scribe.loader.curXmlParent.ChildNodes)
                {
                    // The page stores only limits of Vanilla or 0 and up, and percentages other than 100 in range. Any other
                    // value comes from a hand-edited file and is left out, so it gives the default, as a missing one does. A
                    // negative limit there would mean no limit, which the page offers only when it is the game's own (stored
                    // as Vanilla): loaded as 0, it would turn the effect off. No name starts with two prefixes: `mood_`
                    // doesn't start `moodStrength_`, nor the other way round.
                    if (node is not XmlElement || !int.TryParse(node.InnerText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
                    {
                        continue;
                    }
                    foreach ((string prefix, Dictionary<string, int> values, Func<int, bool> stored) in stores)
                    {
                        if (node.Name.StartsWith(prefix, StringComparison.Ordinal))
                        {
                            if (stored(value))
                            {
                                values[node.Name.Substring(prefix.Length)] = value;
                            }
                            break;
                        }
                    }
                }
            }
        }

        private static void Write(Dictionary<string, int> values, string prefix, string key)
        {
            if (values.TryGetValue(key, out int value))
            {
                Scribe_Values.Look(ref value, prefix + key, forceSave: true);
            }
        }
    }
}
