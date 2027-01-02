using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using RimWorld;
using UnityEngine;
using Verse;

namespace MoreOrLessRebuff
{
    /// <summary>
    /// The settings page (Options > Mod options > More or Less Rebuff): a tab for the penalties, Rebuffs, and one for the
    /// buffs. Each has its preset buttons, then a table with a block for each romance event: its name, beside a row for
    /// its mood effect and one for its opinion effect, each with how many of it a colonist can have at once, how strong
    /// it is and how long it lasts. The rows scroll if they don't all fit. A change applies to the game at once.
    /// </summary>
    public static class SettingsWindow
    {
        private const float HeaderHeight = 28f;
        private const float RowHeight = 26f;
        private const float BlockGap = 4f;
        internal const float ButtonSize = 24f;
        private const float NumberWidth = 40f;
        private const float ValueGap = 8f;
        private const float EventColumnShare = 0.37f;
        private const float SideColumnShare = 0.19f;

        // The space the page keeps from its frame's sides, top and bottom, and between its parts.
        private const float SideMargin = 10f, TopMargin = 6f, BottomMargin = 2f, PartGap = 8f;

        // The widest the page has the game draw a tab, and how much of it its slanted ends take from the label.
        private const float TabWidth = 200f, TabEnds = 40f;

        /// <summary>The columns of values, in the page's order, which <see cref="LastButtons"/> and <see cref="CellTip"/> follow.</summary>
        internal const int Limit = 0, Strength = 1, Duration = 2;

        private const int ValueColumns = 3;

        /// <summary>
        /// Whether every one-line text fitted its space in the last <see cref="Draw"/>: the tab and preset names, the column
        /// headers, the event and row names and the values. One that doesn't, as a long translation might not, is cut short
        /// with "...", and its tooltip starts with the full text. The in-game tests check this.
        /// </summary>
        public static bool LastDrawFitted { get; private set; }

        /// <summary>
        /// Whether the rows scrolled in the last <see cref="Draw"/>, as they do when they don't all fit. The in-game tests
        /// check this.
        /// </summary>
        internal static bool LastDrawScrolled { get; private set; }

        /// <summary>
        /// Where the last <see cref="Draw"/> put the page's buttons, from the top left corner of its rect, for the in-game
        /// tests, which click them: the presets', in the order of <see cref="MoreOrLessRebuffSettings.AllPresets"/>, or on the
        /// Buffs tab, its Vanilla button; then for each event on the tab, [-] and [+] for its limit, strength and duration,
        /// for mood, then for opinion. Each is empty where the page has none: where the event sets no such thought or the
        /// game has none, and for a duration another value sets.
        /// In rows that scroll, where the scrolled row is, which may be out of sight.
        /// </summary>
        internal static IReadOnlyList<Rect> LastButtons => lastButtons;

        private static readonly List<Rect> lastButtons = new List<Rect>();

        /// <summary>
        /// Whether the page shows the Buffs tab, not the Rebuffs one, which it starts with. It stays on the player's tab
        /// until the game closes.
        /// </summary>
        internal static bool BuffsTab { get; set; }

        // The page's tabs, Rebuffs, then Buffs: made when it is first drawn, by when the game has loaded the tabs' texture.
        private static List<PageTab>? tabs;

        // How far the rows of each tab, Rebuffs, then Buffs, are scrolled.
        private static readonly Vector2[] scrollPositions = new Vector2[2];

        /// <summary>
        /// Texts already cut short, by text, width, font, UI scale and language: the game's Truncate measures the text again
        /// for each character it removes, and the page is drawn several times a frame. The game measures a text a little
        /// differently at each UI scale, as it rounds each character's width to the screen's pixels, and draws Chinese and
        /// Japanese in a font that depends on its language, narrower in Korean.
        /// </summary>
        private static readonly Dictionary<(string, float, GameFont, float, string), string> shortened = new Dictionary<(string, float, GameFont, float, string), string>();

        // The percentages as the page shows them, as it draws two dozen several times a frame. They are kept with what they
        // were made from: the language's format, and its worker, which has the last word on every text the game formats.
        private static readonly Dictionary<int, string> percentTexts = new Dictionary<int, string>();
        private static string? percentFormat;
        private static LanguageWorker? percentWorker;

        /// <summary>A limit as the page shows it: the number, "off" for 0, or "no limit" for a negative limit.</summary>
        public static string LimitText(int limit) => limit switch
        {
            < 0 => "MoreOrLessRebuff_NoLimit".Translate().ToString(),
            0 => "MoreOrLessRebuff_Off".Translate().ToString(),
            _ => limit.ToString(CultureInfo.InvariantCulture)
        };

        /// <summary>A strength or duration as the page shows it, such as "50%".</summary>
        public static string PercentText(int percent)
        {
            TaggedString format = "MoreOrLessRebuff_Percent".Translate();
            LanguageWorker worker = Find.ActiveLanguageWorker;
            if (format.RawText != percentFormat || worker != percentWorker)
            {
                percentTexts.Clear();
                percentFormat = format.RawText;
                percentWorker = worker;
            }
            if (!percentTexts.TryGetValue(percent, out string? text))
            {
                text = format.Formatted(percent).Resolve();
                percentTexts[percent] = text;
            }
            return text;
        }

        /// <summary>
        /// Draws the page in <paramref name="inRect"/>, then puts back the caller's text alignment, color, font and word wrap.
        /// </summary>
        /// <returns>The height the page used, which the in-game tests compare with the window's.</returns>
        public static float Draw(Rect inRect, MoreOrLessRebuffSettings settings)
        {
            ArgumentNullException.ThrowIfNull(settings);
            // The page draws from the game's defaults, and it and the game's widgets set the text alignment, color, font
            // and word wrap as they go. Whatever the caller had set is put back afterward, also if anything throws: the game's
            // window catches the exception, but would leave the page's settings for everything it draws next.
            TextAnchor anchor = Text.Anchor;
            Color color = GUI.color;
            GameFont font = Text.Font;
            bool wrap = Text.WordWrap;
            try
            {
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = Color.white;
                Text.Font = GameFont.Small;
                Text.WordWrap = true;
                return DrawPage(inRect, settings);
            }
            finally
            {
                Text.Anchor = anchor;
                GUI.color = color;
                Text.Font = font;
                Text.WordWrap = wrap;
            }
        }

        private static float DrawPage(Rect inRect, MoreOrLessRebuffSettings settings)
        {
            RomanceThoughts.FindDefs();
            LastDrawFitted = true;
            lastButtons.Clear();

            // As the game's own windows with tabs: they stand on the frame that holds the page.
            Rect frame = new Rect(inRect.x, inRect.y + TabDrawer.TabHeight, inRect.width, inRect.height - TabDrawer.TabHeight);
            Widgets.DrawMenuSection(frame);
            DrawTabs(frame);
            bool buffs = BuffsTab;
            Rect page = new Rect(frame.x + SideMargin, frame.y + TopMargin, frame.width - 2f * SideMargin, frame.height - TopMargin - BottomMargin);
            // From the page's corner to the caller's, for LastButtons.
            Vector2 toCaller = page.position - inRect.position;

            Listing_Standard listing = new Listing_Standard();
            listing.Begin(page);
            string vanilla = PresetKey(MoreOrLessRebuffSettings.Preset.Vanilla).Translate();
            listing.Label(buffs ? "MoreOrLessRebuff_Buff_Intro".Translate(vanilla) : "MoreOrLessRebuff_Intro".Translate());
            listing.Gap(6f);

            // The buffs have the one preset, in the same place as the penalties' Vanilla.
            Rect presetRow = listing.GetRect(32f);
            IReadOnlyList<MoreOrLessRebuffSettings.Preset> presets = MoreOrLessRebuffSettings.AllPresets;
            const float gap = 10f;
            float buttonWidth = (presetRow.width - gap * (presets.Count - 1)) / presets.Count;
            bool changed = false;
            string? current;
            if (buffs)
            {
                if (PresetButton(new Rect(presetRow.x, presetRow.y, buttonWidth, presetRow.height), vanilla, "MoreOrLessRebuff_Buff_Preset_Vanilla_Desc", toCaller))
                {
                    settings.ResetBuffs();
                    changed = true;
                }
                current = settings.BuffsAsInGame() ? vanilla : null;
            }
            else
            {
                for (int p = 0; p < presets.Count; p++)
                {
                    Rect button = new Rect(presetRow.x + p * (buttonWidth + gap), presetRow.y, buttonWidth, presetRow.height);
                    string key = PresetKey(presets[p]);
                    if (PresetButton(button, key.Translate(), key + "_Desc", toCaller))
                    {
                        settings.ApplyPreset(presets[p]);
                        changed = true;
                    }
                }
                MoreOrLessRebuffSettings.Preset? preset = settings.CurrentPreset();
                current = preset.HasValue ? PresetKey(preset.Value).Translate() : null;
            }
            listing.Gap(4f);
            listing.Label("MoreOrLessRebuff_Current".Translate(current ?? "MoreOrLessRebuff_Custom".Translate()));
            listing.GapLine(PartGap);

            // The rows scroll if they don't all fit between the header and the footnote, with room left for the scrollbar.
            IReadOnlyList<RomanceThought> events = buffs ? RomanceThoughts.Buffs : RomanceThoughts.Penalties;
            string footnote = (buffs ? "MoreOrLessRebuff_Buff_Footnote" : "MoreOrLessRebuff_Footnote").Translate();
            float footnoteHeight = PartGap + Text.CalcHeight(footnote, listing.ColumnWidth) + listing.verticalSpacing;
            float room = page.height - listing.CurHeight - HeaderHeight - footnoteHeight;
            float rowsHeight = RowsHeight(events);
            bool scrolls = rowsHeight > room;
            LastDrawScrolled = scrolls;
            Table table = new Table(scrolls ? listing.ColumnWidth - GenUI.ScrollBarWidth : listing.ColumnWidth);

            Rect header = listing.GetRect(HeaderHeight);
            Text.Anchor = TextAnchor.MiddleLeft;
            Rect eventHeader = table.EventCell(header);
            string eventText = "MoreOrLessRebuff_ColumnEvent".Translate();
            if (!FittedLabel(eventHeader, eventText))
            {
                TooltipHandler.TipRegion(eventHeader, eventText);
            }
            HeaderWithTip(table.ValueCell(header, Limit), "MoreOrLessRebuff_ColumnLimit",
                buffs ? "MoreOrLessRebuff_Buff_ColumnLimit_Desc" : "MoreOrLessRebuff_ColumnLimit_Desc");
            HeaderWithTip(table.ValueCell(header, Strength), "MoreOrLessRebuff_ColumnStrength",
                buffs ? "MoreOrLessRebuff_Buff_ColumnStrength_Desc" : "MoreOrLessRebuff_ColumnStrength_Desc");
            HeaderWithTip(table.ValueCell(header, Duration), "MoreOrLessRebuff_ColumnDuration",
                buffs ? "MoreOrLessRebuff_Buff_ColumnDuration_Desc" : "MoreOrLessRebuff_ColumnDuration_Desc");
            Text.Anchor = TextAnchor.UpperLeft;

            float numberWidth = NumberColumnWidth(table.ValueWidth);
            if (!scrolls)
            {
                changed |= EventBlocks(listing.GetRect(rowsHeight).position, table, events, settings, numberWidth, toCaller);
            }
            else
            {
                Rect outRect = listing.GetRect(Math.Max(RowHeight, room));
                // Kept within the rows, which may have become fewer, or the space taller, since the last draw.
                ref Vector2 scrollPosition = ref scrollPositions[buffs ? 1 : 0];
                scrollPosition.y = Mathf.Clamp(scrollPosition.y, 0f, Math.Max(0f, rowsHeight - outRect.height));
                Widgets.BeginScrollView(outRect, ref scrollPosition, new Rect(0f, 0f, table.Width, rowsHeight));
                changed |= EventBlocks(Vector2.zero, table, events, settings, numberWidth, toCaller + outRect.position - scrollPosition);
                Widgets.EndScrollView();
            }

            listing.GapLine(PartGap);
            GUI.color = Color.gray;
            listing.Label(footnote);
            GUI.color = Color.white;

            float used = toCaller.y + listing.CurHeight + BottomMargin;
            listing.End();
            if (changed)
            {
                RomanceThoughts.Apply(settings);
            }
            return used;
        }

        // The two tabs, whose foot is the frame's top edge. A click changes the tab before the page below is drawn.
        private static void DrawTabs(Rect frame)
        {
            tabs ??= new List<PageTab> { new PageTab(false), new PageTab(true) };
            // As TabDrawer.DrawTabs makes them: narrower where the frame has no room for the widest.
            float width = Math.Min(TabWidth, (frame.width + TabDrawer.TabHoriztonalOverlap * (tabs.Count - 1)) / tabs.Count);
            foreach (PageTab tab in tabs)
            {
                string name = (tab.Buffs ? "MoreOrLessRebuff_TabBuffs" : "MoreOrLessRebuff_TabRebuffs").Translate();
                tab.label = Fitted(name, width - TabEnds, out bool fits);
                tab.Tip = fits ? null : name;
            }
            TabDrawer.DrawTabs(frame, tabs, TabWidth);
        }

        // A tab of the page. The game draws it and takes the click, and shows the tooltip, the full name if it was cut short.
        private sealed class PageTab : TabRecord
        {
            public PageTab(bool buffs) : base("", () => BuffsTab = buffs, () => BuffsTab == buffs)
            {
                Buffs = buffs;
            }

            public bool Buffs { get; }

            public string? Tip { get; set; }

            public override string? GetTip() => Tip;
        }

        /// <summary>
        /// A preset's button, with its tooltip. The game draws the page several times a frame, so a tooltip is built only when
        /// the game would take it: for the cell under the mouse, while the page is painted (see <see cref="ShowsTip"/>).
        /// Building all of them each time was most of the page's work.
        /// </summary>
        /// <returns>Whether it was clicked.</returns>
        private static bool PresetButton(Rect button, string name, string descriptionKey, Vector2 toCaller)
        {
            lastButtons.Add(new Rect(button.position + toCaller, button.size));
            bool clicked = Widgets.ButtonText(button, Fitted(name, button.width - 12f, out bool fits));
            if (ShowsTip(button))
            {
                TooltipHandler.TipRegion(button, WithFullText(name, fits, descriptionKey.Translate()));
            }
            return clicked;
        }

        // A preset's key, to which its tooltip's key adds `_Desc`. Each is written out whole, so that the release check
        // (Tests/Release) finds it among the keys the code names, and finds its English text.
        private static string PresetKey(MoreOrLessRebuffSettings.Preset preset)
        {
            switch (preset)
            {
                case MoreOrLessRebuffSettings.Preset.Vanilla:
                    return "MoreOrLessRebuff_Preset_Vanilla";
                case MoreOrLessRebuffSettings.Preset.LessRebuff:
                    return "MoreOrLessRebuff_Preset_LessRebuff";
                case MoreOrLessRebuffSettings.Preset.LessRebuffOpinion:
                    return "MoreOrLessRebuff_Preset_LessRebuffOpinion";
                default:
                    throw new ArgumentOutOfRangeException(nameof(preset), preset, null);
            }
        }

        // An event's rows: one for each thought it names, which the game may not have.
        private static int Rows(RomanceThought t) => Math.Max(1, (t.moodDefName != null ? 1 : 0) + (t.opinionDefName != null ? 1 : 0));

        // The height of the events' blocks, one under the other with a gap between.
        private static float RowsHeight(IReadOnlyList<RomanceThought> events)
        {
            float height = 0f;
            for (int i = 0; i < events.Count; i++)
            {
                height += (i > 0 ? BlockGap : 0f) + Rows(events[i]) * RowHeight;
            }
            return height;
        }

        /// <summary>Draws each event's block, from <paramref name="origin"/> down.</summary>
        /// <returns>Whether a button changed a value.</returns>
        private static bool EventBlocks(Vector2 origin, Table table, IReadOnlyList<RomanceThought> events, MoreOrLessRebuffSettings settings, float numberWidth, Vector2 toCaller)
        {
            bool changed = false;
            float y = origin.y;
            for (int i = 0; i < events.Count; i++)
            {
                Rect block = new Rect(origin.x, y, table.Width, Rows(events[i]) * RowHeight);
                changed |= EventBlock(block, i % 2 == 1, table, events[i], settings, numberWidth, toCaller);
                y = block.yMax + BlockGap;
            }
            return changed;
        }

        /// <summary>
        /// One event's block: its name, with its tooltip, beside a row for its mood effect and one for its opinion effect,
        /// each left out where the event sets no such thought. Every other block is shaded, to tell them apart.
        /// </summary>
        private static bool EventBlock(Rect block, bool shaded, Table table, RomanceThought t, MoreOrLessRebuffSettings settings, float numberWidth, Vector2 toCaller)
        {
            if (shaded)
            {
                Widgets.DrawLightHighlight(block);
            }
            Rect name = table.EventCell(block);
            Text.Anchor = TextAnchor.MiddleLeft;
            string label = t.Label;
            bool fits = FittedLabel(name, label);
            Text.Anchor = TextAnchor.UpperLeft;
            if (ShowsTip(name))
            {
                TooltipHandler.TipRegion(name, WithFullText(label, fits, EventTip(t)));
            }

            bool changed = false;
            float y = block.y;
            for (int side = 0; side < 2; side++)
            {
                bool opinion = side == 1;
                if ((opinion ? t.opinionDefName : t.moodDefName) == null)
                {
                    AddNoButtons(2 * ValueColumns);
                    continue;
                }
                changed |= EffectRow(new Rect(block.x, y, block.width, RowHeight), table, t, opinion, settings, numberWidth, toCaller);
                y += RowHeight;
            }
            return changed;
        }

        /// <summary>
        /// One effect's row: its name, then its limit, strength and duration, or "not in this game" where the game lacks
        /// the thought the event names. While the effect is off (see <see cref="EffectOff"/>), an opinion strength does
        /// nothing, and is dimmed, with inactive buttons; a mood strength and a duration still apply to the ones
        /// colonists have. A limit that the thought's other limit of 0 turns off is dimmed, its buttons still active.
        /// </summary>
        /// <returns>Whether a button changed a value.</returns>
        private static bool EffectRow(Rect row, Table table, RomanceThought t, bool opinion, MoreOrLessRebuffSettings settings, float numberWidth, Vector2 toCaller)
        {
            Widgets.DrawHighlightIfMouseover(table.SideAndValues(row));
            Rect side = table.SideCell(row);
            Text.Anchor = TextAnchor.MiddleLeft;
            string sideName = (opinion ? "MoreOrLessRebuff_RowOpinion" : "MoreOrLessRebuff_RowMood").Translate();
            if (!FittedLabel(side, sideName))
            {
                TooltipHandler.TipRegion(side, sideName);
            }
            Text.Anchor = TextAnchor.UpperLeft;

            if ((opinion ? t.OpinionDef : t.MoodDef) == null)
            {
                AddNoButtons(2 * ValueColumns);
                GUI.color = Color.gray;
                Text.Anchor = TextAnchor.MiddleLeft;
                Rect cells = table.ValueCells(row);
                string notInGame = "MoreOrLessRebuff_NotInGame".Translate();
                if (!FittedLabel(cells, notInGame))
                {
                    TooltipHandler.TipRegion(cells, notInGame);
                }
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = Color.white;
                return false;
            }

            bool changed = false;
            // The game's own limit may be negative (no limit), set by another mod; StepLimit says where the page offers it.
            int limit = opinion ? settings.OpinionLimit(t) : settings.MoodLimit(t);
            int vanilla = opinion ? t.VanillaOpinionLimit : t.VanillaMoodLimit;
            int fallback = opinion ? t.DefaultOpinionLimit : t.DefaultMoodLimit;
            int step = DrawValue(table.ValueCell(row, Limit), numberWidth, LimitText(limit), limit != vanilla, MoreOrLessRebuffSettings.StepLimit(limit, vanilla, fallback, -1) != limit,
                MoreOrLessRebuffSettings.StepLimit(limit, vanilla, fallback, 1) != limit, limit != 0 && EffectOff(t, settings, opinion), toCaller, t, settings, opinion, Limit);
            if (step != 0)
            {
                int newLimit = MoreOrLessRebuffSettings.StepLimit(limit, vanilla, fallback, step);
                if (opinion)
                {
                    settings.SetOpinionLimit(t, newLimit);
                }
                else
                {
                    settings.SetMoodLimit(t, newLimit);
                }
                changed = true;
            }

            int strength = opinion ? settings.OpinionStrength(t) : settings.MoodStrength(t);
            step = PercentValue(table.ValueCell(row, Strength), numberWidth, strength, ValueApplies(t, settings, opinion, Strength), toCaller, t, settings, opinion, Strength);
            if (step != 0)
            {
                if (opinion)
                {
                    settings.SetOpinionStrength(t, MoreOrLessRebuffSettings.StepPercent(strength, step));
                }
                else
                {
                    settings.SetMoodStrength(t, MoreOrLessRebuffSettings.StepPercent(strength, step));
                }
                changed = true;
            }

            Rect durationCell = table.ValueCell(row, Duration);
            if (!(opinion ? t.SetsOpinionDuration : t.SetsMoodDuration))
            {
                // Another effect on the page, given by the same thought, sets its duration.
                AddNoButtons(2);
                GUI.color = Color.gray;
                Text.Anchor = TextAnchor.MiddleCenter;
                string shared = "MoreOrLessRebuff_DurationShared".Translate();
                bool sharedFits = FittedLabel(new Rect(durationCell.x, durationCell.y, 2f * ButtonSize + numberWidth, durationCell.height), shared);
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = Color.white;
                if (ShowsTip(durationCell))
                {
                    TooltipHandler.TipRegion(durationCell, WithFullText(shared, sharedFits, CellTip(t, settings, opinion, Duration)));
                }
                return changed;
            }
            int duration = opinion ? settings.OpinionDuration(t) : settings.MoodDuration(t);
            step = PercentValue(durationCell, numberWidth, duration, ValueApplies(t, settings, opinion, Duration), toCaller, t, settings, opinion, Duration);
            if (step != 0)
            {
                if (opinion)
                {
                    settings.SetOpinionDuration(t, MoreOrLessRebuffSettings.StepPercent(duration, step));
                }
                else
                {
                    settings.SetMoodDuration(t, MoreOrLessRebuffSettings.StepPercent(duration, step));
                }
                changed = true;
            }
            return changed;
        }

        /// <summary>
        /// Whether an effect is off, so that a colonist gets no more of it: its limit is 0, or the thought's other limit is,
        /// as the game keeps a memory only while both its limits allow it. That is the limit of another effect on the page,
        /// where the thought also gives one, or else the thought's own, as the game or another mod sets it.
        /// </summary>
        internal static bool EffectOff(RomanceThought t, MoreOrLessRebuffSettings settings, bool opinion)
        {
            if ((opinion ? settings.OpinionLimit(t) : settings.MoodLimit(t)) == 0)
            {
                return true;
            }
            RomanceThought? other = opinion ? t.OpinionThoughtAlsoMoodOf : t.MoodThoughtAlsoOpinionOf;
            if (other != null)
            {
                return (opinion ? settings.MoodLimit(other) : settings.OpinionLimit(other)) == 0;
            }
            return OwnOtherLimit(opinion ? t.OpinionDef : t.MoodDef, opinion) == 0;
        }

        // The thought's other limit, which no effect on the page sets: for an opinion thought, how many of it a colonist
        // can have from anyone (`stackLimit`); for a mood thought, about the same person (`stackLimitForSameOtherPawn`).
        // Null where the game has no such thought.
        private static int? OwnOtherLimit(ThoughtDef? def, bool opinion) => def == null ? null : opinion ? def.stackLimit : def.stackLimitForSameOtherPawn;

        /// <summary>
        /// Whether the game merges a new memory of the thought into one the colonist has, as it does for an ordinary
        /// memory (<see cref="Thought_Memory"/>), but not a social one. Once the memories in its group are as many as
        /// the thought's limit, or with a negative limit always, it renews the oldest instead of adding another. Two
        /// memories of the thought group when they are about the same person or have the same label, and are of the
        /// same stage, or of any where the thought's stages stack.
        /// </summary>
        private static bool RenewsInGroup(ThoughtDef def) => def.ThoughtClass
            .GetMethod(nameof(Thought_Memory.TryMergeWithExistingMemory), new[] { typeof(bool).MakeByRefType() })?.DeclaringType == typeof(Thought_Memory);

        /// <summary>
        /// The key of the text that says what a colonist keeps of a mood thought with no limit. Memories about different
        /// people group only when their labels match, so a colonist keeps at most one about each person where every
        /// stage's label names the person ({0}), and people with the same name can share one. They keep only one in all
        /// where no label has a placeholder and the memories that group share a label: those of one stage do, and those
        /// of different stages, which group where the stages stack, only when every stage has the same label. Where the
        /// stages don't stack, either is for each stage on its own. Any other thought, with labels that name the person
        /// and labels that don't, stacked stages with labels of their own, or another placeholder, which may name the
        /// person or not, gets the rule alone, which always holds.
        /// </summary>
        private static string NoLimitKey(ThoughtDef def)
        {
            string? first = null;
            bool allName = true, noneName = true, oneLabel = true;
            foreach (ThoughtStage stage in def.stages ?? Enumerable.Empty<ThoughtStage>())
            {
                if (stage == null)
                {
                    continue;
                }
                string label = stage.label ?? "";
                bool names = label.Contains("{0}");
                if (!names && Placeholder.IsMatch(label))
                {
                    return "MoreOrLessRebuff_NoLimitByLabel_Desc";
                }
                allName &= names;
                noneName &= !names;
                if (first == null)
                {
                    first = label;
                }
                else if (label != first)
                {
                    oneLabel = false;
                }
            }
            if (first != null && allName)
            {
                return "MoreOrLessRebuff_NoLimitPerPerson_Desc";
            }
            if (first != null && noneName && (oneLabel || CountsStagesApart(def)))
            {
                return "MoreOrLessRebuff_NoLimitOne_Desc";
            }
            return "MoreOrLessRebuff_NoLimitByLabel_Desc";
        }

        // Whether the game counts the per-person limit for each stage of the thought on its own: it does unless the stages
        // stack, and it shows only where the thought has more than one.
        private static bool CountsStagesApart(ThoughtDef def) => !def.stagesStack && def.stages != null && def.stages.Count(stage => stage != null) > 1;

        /// <summary>
        /// Whether a strength or duration changes anything: all do but the opinion strength of an effect that is off, as
        /// each social memory keeps the opinion offset it started with. The game reads a mood strength, and a duration, from
        /// the thought each time, so they still apply to the memories colonists have.
        /// </summary>
        internal static bool ValueApplies(RomanceThought t, MoreOrLessRebuffSettings settings, bool opinion, int column) =>
            !(opinion && column == Strength && EffectOff(t, settings, opinion));

        // A strength or duration, which [-] and [+] step as MoreOrLessRebuffSettings.StepPercent does, and which is dimmed, with
        // inactive buttons, where it changes nothing.
        private static int PercentValue(Rect cell, float numberWidth, int percent, bool applies, Vector2 toCaller, RomanceThought t, MoreOrLessRebuffSettings settings, bool opinion, int column) =>
            DrawValue(cell, numberWidth, PercentText(percent), percent != MoreOrLessRebuffSettings.DefaultPercent, applies && MoreOrLessRebuffSettings.StepPercent(percent, -1) != percent,
                applies && MoreOrLessRebuffSettings.StepPercent(percent, 1) != percent, !applies, toCaller, t, settings, opinion, column);

        /// <summary>
        /// Draws a value as "[-] 50% [+]": white where it differs from the game's own and gray where it doesn't, or dimmed
        /// where it doesn't apply now, with inactive buttons where they can't change it. Its tooltip (see
        /// <see cref="CellTip"/>) starts with the full value if that was cut short. <paramref name="toCaller"/> takes the cell
        /// to the page's corner, for <see cref="LastButtons"/>.
        /// </summary>
        /// <returns>-1 if [-] was clicked, 1 if [+] was, or 0.</returns>
        private static int DrawValue(Rect cell, float numberWidth, string text, bool differs, bool canDown, bool canUp, bool dimmed, Vector2 toCaller,
            RomanceThought t, MoreOrLessRebuffSettings settings, bool opinion, int column)
        {
            float buttonY = cell.y + (cell.height - ButtonSize) / 2f;
            Rect minus = new Rect(cell.x, buttonY, ButtonSize, ButtonSize);
            Rect number = new Rect(minus.xMax, cell.y, numberWidth, cell.height);
            Rect plus = new Rect(number.xMax, buttonY, ButtonSize, ButtonSize);
            lastButtons.Add(new Rect(minus.position + toCaller, minus.size));
            lastButtons.Add(new Rect(plus.position + toCaller, plus.size));

            int step = 0;
            if (StepButton(minus, "-", canDown))
            {
                step = -1;
            }
            if (StepButton(plus, "+", canUp))
            {
                step = 1;
            }

            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = dimmed ? Widgets.InactiveColor : differs ? Color.white : Color.gray;
            bool fits = FittedLabel(number, text);
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
            if (ShowsTip(cell))
            {
                string? tip = CellTip(t, settings, opinion, column);
                if (tip != null || !fits)
                {
                    TooltipHandler.TipRegion(cell, tip == null ? text : WithFullText(text, fits, tip));
                }
            }
            return step;
        }

        private static void AddNoButtons(int count)
        {
            for (int i = 0; i < count; i++)
            {
                lastButtons.Add(default);
            }
        }

        /// <summary>
        /// A value's tooltip on the page, in the words of the event's tab: for a limit, the game's own, and the note on it that
        /// the event's def has, if any (<see cref="RomanceEventDef.MoodLimitNote"/>); where another effect on the page comes
        /// from the same thought, that both limits apply to it, or else where the thought's own other limit is 0, that
        /// colonists keep none; for an opinion limit whose thought's stages don't stack, that it counts each stage on its own;
        /// and for a mood limit that is "no limit" in the game, whose thought is an ordinary memory, that the game still keeps
        /// at most one about each person, or one in all where no label names the person, and renews that one, or where its
        /// labels make that no simple count, the rule alone: a new one renews the oldest about the same person or with the
        /// same label. For a strength, the effect with the settings and in the game, from the thought's first stage, the only
        /// one the game's own romance thoughts have, saying so where the thought has more, and for an opinion effect that isn't
        /// whole, how the game rounds it; for a duration, how many days it lasts, likewise, or why the page has none where another effect
        /// sets it. While the effect is off, a strength's and a duration's say what they still apply to, also a strength's
        /// whose thought's first stage is null, which has no effect to give. Null where the event's thought is missing, or
        /// where that first stage is null and the effect isn't off. Where the event's opinion thought gives mood that the page
        /// has no row for (<see cref="UnlistedMood"/>), each value's ends with what changes that.
        /// </summary>
        internal static string? CellTip(RomanceThought t, MoreOrLessRebuffSettings settings, bool opinion, int column)
        {
            string? tip = ValueTip(t, settings, opinion, column);
            string? mood = UnlistedMood(t, out bool byStage);
            if (mood == null || (opinion ? t.OpinionDef : t.MoodDef) == null)
            {
                return tip;
            }
            string also = (byStage ? "MoreOrLessRebuff_OpinionAlsoMoodByStage_Desc" : "MoreOrLessRebuff_OpinionAlsoMood_Desc").Translate(mood);
            return tip == null ? also : tip + "\n\n" + also;
        }

        /// <summary>
        /// The mood effect of the event's opinion thought, where no event on the page has that thought as its mood thought, as
        /// when another mod gives the game's thought a mood effect too. The page sets the thought's limit and duration, which
        /// hold for that mood as well, and leaves the mood effect itself alone. Where the thought's stages differ
        /// (<paramref name="byStage"/>), the effect of each in their order, such as "0 / 0 / +15", as a colonist gets that of the
        /// memory's own stage; a null stage gives none. Null if no stage has one.
        /// </summary>
        private static string? UnlistedMood(RomanceThought t, out bool byStage)
        {
            byStage = false;
            if (t.OpinionThoughtAlsoMoodOf != null || t.OpinionDef == null || t.OpinionDef.stages.NullOrEmpty())
            {
                return null;
            }
            string none = Effect(0f);
            string[] effects = t.OpinionDef.stages.Select(stage => stage == null ? none : Effect(stage.baseMoodEffect)).ToArray();
            byStage = effects.Distinct().Count() > 1;
            if (byStage)
            {
                return string.Join(" / ", effects);
            }
            return effects[0] == none ? null : effects[0];
        }

        // A value's tooltip but for the mood that the event's opinion thought gives: see CellTip.
        private static string? ValueTip(RomanceThought t, MoreOrLessRebuffSettings settings, bool opinion, int column)
        {
            ThoughtDef? def = opinion ? t.OpinionDef : t.MoodDef;
            if (def == null)
            {
                return null;
            }
            string? tip;
            switch (column)
            {
                case Limit:
                    tip = AsWritten("MoreOrLessRebuff_LimitTip", LimitText(opinion ? t.VanillaOpinionLimit : t.VanillaMoodLimit));
                    string? note = opinion ? t.Def.OpinionLimitNote : t.Def.MoodLimitNote;
                    if (!note.NullOrEmpty())
                    {
                        tip += "\n\n" + note;
                    }
                    RomanceThought? other = opinion ? t.OpinionThoughtAlsoMoodOf : t.MoodThoughtAlsoOpinionOf;
                    if (other != null)
                    {
                        tip += "\n\n" + AsWritten(opinion
                            ? TabKey(t, "MoreOrLessRebuff_LimitSharedMood_Desc", "MoreOrLessRebuff_Buff_LimitSharedMood_Desc")
                            : TabKey(t, "MoreOrLessRebuff_LimitSharedOpinion_Desc", "MoreOrLessRebuff_Buff_LimitSharedOpinion_Desc"), other.Label);
                    }
                    else if (OwnOtherLimit(def, opinion) == 0)
                    {
                        tip += "\n\n" + (opinion ? "MoreOrLessRebuff_ThoughtOffAnyone_Desc" : "MoreOrLessRebuff_ThoughtOffPerPerson_Desc").Translate();
                    }
                    if (opinion && CountsStagesApart(def))
                    {
                        tip += "\n\n" + "MoreOrLessRebuff_LimitPerStage_Desc".Translate();
                    }
                    if (!opinion && t.VanillaMoodLimit < 0 && RenewsInGroup(def))
                    {
                        tip += "\n\n" + NoLimitKey(def).Translate();
                        if (CountsStagesApart(def))
                        {
                            tip += "\n\n" + "MoreOrLessRebuff_NoLimitPerStage_Desc".Translate();
                        }
                    }
                    return tip;
                case Strength:
                    ThoughtStage? first = FirstStage(def);
                    if (first == null)
                    {
                        // No effect to give, but while the effect is off, the tooltip still says what the strength does.
                        tip = null;
                        break;
                    }
                    float game = t.VanillaValue(first, opinion);
                    int strength = opinion ? settings.OpinionStrength(t) : settings.MoodStrength(t);
                    float scaled = RomanceThoughts.Scaled(game, strength);
                    tip = (opinion ? TabKey(t, "MoreOrLessRebuff_OpinionStrengthTip", "MoreOrLessRebuff_Buff_OpinionStrengthTip") : "MoreOrLessRebuff_MoodStrengthTip")
                        .Translate(Effect(scaled), Effect(game));
                    int stages = def.stages.Count(stage => stage != null);
                    if (stages > 1)
                    {
                        tip += "\n\n" + "MoreOrLessRebuff_FirstStage_Desc".Translate(stages);
                    }
                    if (opinion && !Mathf.Approximately(scaled, Mathf.Round(scaled)))
                    {
                        tip += "\n\n" + TabKey(t, "MoreOrLessRebuff_OpinionRounded_Desc", "MoreOrLessRebuff_Buff_OpinionRounded_Desc").Translate();
                    }
                    break;
                default:
                    if (!(opinion ? t.SetsOpinionDuration : t.SetsMoodDuration))
                    {
                        return TabKey(t, "MoreOrLessRebuff_DurationShared_Desc", "MoreOrLessRebuff_Buff_DurationShared_Desc").Translate();
                    }
                    float days = opinion ? t.VanillaOpinionDays : t.VanillaMoodDays;
                    int duration = opinion ? settings.OpinionDuration(t) : settings.MoodDuration(t);
                    tip = "MoreOrLessRebuff_DurationTip".Translate(Days(RomanceThoughts.Scaled(days, duration)), Days(days));
                    break;
            }
            if (!EffectOff(t, settings, opinion))
            {
                return tip;
            }
            string off = (ValueApplies(t, settings, opinion, column)
                ? TabKey(t, "MoreOrLessRebuff_OffExisting", "MoreOrLessRebuff_Buff_OffExisting")
                : TabKey(t, "MoreOrLessRebuff_OffNothing", "MoreOrLessRebuff_Buff_OffNothing")).Translate();
            return tip == null ? off : tip + "\n\n" + off;
        }

        // The key of a text with one version for penalties and one for buffs. Both are written out whole where this is
        // called, so that the release check finds them among the keys the code names (see PresetKey).
        private static string TabKey(RomanceThought t, string penaltyKey, string buffKey) => t.IsBuff ? buffKey : penaltyKey;

        /// <summary>The width of each value's column, on a page <paramref name="width"/> wide.</summary>
        internal static float ValueColumnWidth(float width) => width * (1f - EventColumnShare - SideColumnShare) / ValueColumns;

        /// <summary>
        /// The width of a value between [-] and [+]: room for the widest a value can be, "no limit", "off" or the highest
        /// percentage, but never so much that the [+] button comes closer than 8 pixels to the next column. A longer text is
        /// cut short there, like any other.
        /// </summary>
        internal static float NumberColumnWidth(float valueColumnWidth)
        {
            float widest = Math.Max(Math.Max(Text.CalcSize(LimitText(-1)).x, Text.CalcSize(LimitText(0)).x), Text.CalcSize(PercentText(MoreOrLessRebuffSettings.HighestPercent)).x);
            return Math.Min(Math.Max(NumberWidth, widest + 8f), Math.Max(0f, valueColumnWidth - 2f * ButtonSize - ValueGap));
        }

        /// <summary>
        /// Where the table's columns are across: the event's name, "Mood" or "Opinion", then its three values. A text column
        /// keeps 4 pixels from each side, so a text cut short doesn't run into the next column.
        /// </summary>
        private readonly struct Table
        {
            private readonly float eventWidth, sideWidth;

            public Table(float width)
            {
                Width = width;
                eventWidth = width * EventColumnShare;
                sideWidth = width * SideColumnShare;
                ValueWidth = ValueColumnWidth(width);
            }

            public float Width { get; }

            public float ValueWidth { get; }

            public Rect EventCell(Rect row) => new Rect(row.x + 4f, row.y, eventWidth - 8f, row.height);

            public Rect SideCell(Rect row) => new Rect(row.x + eventWidth + 4f, row.y, sideWidth - 8f, row.height);

            public Rect ValueCell(Rect row, int column) => new Rect(row.x + eventWidth + sideWidth + column * ValueWidth, row.y, ValueWidth, row.height);

            public Rect ValueCells(Rect row) => new Rect(row.x + eventWidth + sideWidth, row.y, ValueColumns * ValueWidth, row.height);

            public Rect SideAndValues(Rect row) => new Rect(row.x + eventWidth, row.y, Width - eventWidth, row.height);
        }

        /// <summary>
        /// A [-] or [+] button, which is inactive where it can't change its value. The game's own button, given
        /// active: false, only ignores the click: it still looks, lights up and sounds like an active one. So an inactive
        /// one is drawn here instead, dimmed with the color of the game's disabled checkboxes, without any response to
        /// the mouse.
        /// </summary>
        private static bool StepButton(Rect rect, string label, bool active)
        {
            if (active)
            {
                return Widgets.ButtonText(rect, label);
            }
            Color color = GUI.color;
            TextAnchor anchor = Text.Anchor;
            GUI.color = Widgets.InactiveColor;
            Widgets.DrawAtlas(rect, Widgets.ButtonBGAtlas);
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(rect, label);
            Text.Anchor = anchor;
            GUI.color = color;
            return false;
        }

        /// <summary>
        /// The text, or if it is wider than <paramref name="width"/> in the current font, as a long translation might be,
        /// the text cut short with "...". Then <see cref="LastDrawFitted"/> is false.
        /// </summary>
        private static string Fitted(string text, float width, out bool fits)
        {
            fits = Text.CalcSize(text).x <= width;
            if (fits)
            {
                return text;
            }
            LastDrawFitted = false;
            (string, float, GameFont, float, string) key = (text, width, Text.Font, Prefs.UIScale, LanguageDatabase.activeLanguage.folderName);
            if (!shortened.TryGetValue(key, out string? result))
            {
                // Only a few texts are ever cut short, but a new language brings new ones.
                if (shortened.Count >= 100)
                {
                    shortened.Clear();
                }
                result = text.Truncate(width);
                // The game's Truncate keeps "..." however little room there is; with less room than that, draw nothing.
                if (Text.CalcSize(result).x > width)
                {
                    result = "";
                }
                shortened[key] = result;
            }
            return result;
        }

        /// <summary>Draws a one-line text, cut short as <see cref="Fitted"/> does.</summary>
        /// <returns>Whether it fitted, so a caller can put the full text in the tooltip if it didn't.</returns>
        private static bool FittedLabel(Rect rect, string text)
        {
            // Without word wrap, as the game's one-line buttons draw their labels: a text that measures as fitting can't
            // then break onto a second line at the very edge of its space.
            string fitted = Fitted(text, rect.width, out bool fits);
            bool wrap = Text.WordWrap;
            Text.WordWrap = false;
            Widgets.Label(rect, fitted);
            Text.WordWrap = wrap;
            return fits;
        }

        /// <summary>
        /// A value column's header, with a tooltip of its description, which starts with the full header if that was cut
        /// short. It keeps 8 pixels from the next column, so a header cut short doesn't run into it.
        /// </summary>
        private static void HeaderWithTip(Rect rect, string key, string descriptionKey)
        {
            string header = key.Translate();
            bool fits = FittedLabel(new Rect(rect.x, rect.y, rect.width - 8f, rect.height), header);
            if (ShowsTip(rect))
            {
                TooltipHandler.TipRegion(rect, WithFullText(header, fits, descriptionKey.Translate()));
            }
        }

        /// <summary>
        /// Whether TooltipHandler.TipRegion would take a tooltip for the rect now: while the page is painted, not on a
        /// layout or input event, and with the mouse over the rect or the debug view that shows every tooltip's edges on.
        /// The page builds a tooltip's text only then.
        /// </summary>
        private static bool ShowsTip(Rect rect) =>
            Event.current.type == EventType.Repaint && (Mouse.IsOver(rect) || DebugViewSettings.drawTooltipEdges);

        /// <summary>A tooltip: the description, after the full text of its label and a blank line if that was cut short.</summary>
        private static string? WithFullText(string label, bool fits, string? description) =>
            fits ? description : description.NullOrEmpty() ? label : label + "\n\n" + description;

        /// <summary>
        /// An event's tooltip: its description, a blank line, then its mood and opinion thoughts as the game defines them,
        /// with the game's own values, whatever the settings make of them. A thought that is missing, or whose first stage
        /// is, gets no line. An opinion thought that also gives mood, which the page has no row for, gets a second one for that
        /// (see <see cref="UnlistedMood"/>). With no description, the thoughts' lines start it.
        /// </summary>
        public static string EventTip(RomanceThought t)
        {
            ArgumentNullException.ThrowIfNull(t);
            StringBuilder tip = new StringBuilder(t.Description ?? "");
            string separator = tip.Length > 0 ? "\n\n" : "";
            if (t.MoodDef is ThoughtDef moodDef && FirstStage(moodDef) is ThoughtStage mood)
            {
                tip.Append(separator).Append(AsWritten("MoreOrLessRebuff_MoodTip", ThoughtLabel(moodDef, mood, false),
                    Effect(t.VanillaValue(mood, false)), Days(t.VanillaMoodDays)));
                separator = "\n";
            }
            ThoughtDef? opinionDef = t.OpinionDef;
            if (opinionDef != null && FirstStage(opinionDef) is ThoughtStage opinion)
            {
                tip.Append(separator).Append(AsWritten("MoreOrLessRebuff_OpinionTip", ThoughtLabel(opinionDef, opinion, true),
                    Effect(t.VanillaValue(opinion, true)), Days(t.VanillaOpinionDays)));
                separator = "\n";
            }
            string? alsoMood = UnlistedMood(t, out bool byStage);
            if (alsoMood != null && opinionDef != null)
            {
                tip.Append(separator).Append(AsWritten(byStage ? "MoreOrLessRebuff_MoodByStageTip" : "MoreOrLessRebuff_MoodTip",
                    ThoughtLabel(opinionDef, opinionDef.stages.First(stage => stage != null), false), alsoMood, Days(t.VanillaOpinionDays)));
            }
            return tip.ToString();
        }

        /// <summary>
        /// A translated text, filled in by the game without the capitals it adds. After ". ", ":" and other ends of a sentence
        /// it capitalizes the next letter, which would make "... left me" into "... Left me". It adds none after an opening
        /// brace, up to a closing one (<see cref="GenText.CapitalizeSentences"/>), so this puts one in front, written {{} in
        /// the game's format, and takes it out at the end. A closing brace in the text itself lets the capitals back in.
        /// </summary>
        private static string AsWritten(string key, params NamedArgument[] args) => ((string)("{{}" + key.Translate().RawText).Formatted(args)).Substring(1);

        /// <summary>
        /// Colonists get a memory thought's first stage unless code forces another. Returns null if the thought has
        /// no stages or its first stage is null, which the game allows.
        /// </summary>
        private static ThoughtStage? FirstStage(ThoughtDef def) => def.stages.NullOrEmpty() ? null : def.stages[0];

        /// <summary>
        /// A thought's name in a tooltip: the stage's label, or for an opinion (<paramref name="social"/>) its
        /// <c>labelSocial</c>, which the Social tab shows in its place. Where that is missing or empty, as another mod's can be,
        /// the first of these that isn't: the other of the two, the def's own label, the other stages' labels and the <c>defName</c>.
        /// </summary>
        private static string ThoughtLabel(ThoughtDef def, ThoughtStage stage, bool social)
        {
            IEnumerable<string> Labels(ThoughtStage of) => social ? new[] { of.labelSocial, of.label } : new[] { of.label, of.labelSocial };
            return StageLabel(Labels(stage).Append(def.label).Concat(def.stages.Where(other => other != null).SelectMany(Labels)).Append(def.defName)
                .FirstOrDefault(label => !label.NullOrEmpty()));
        }

        // A value in a tooltip. RimWorld runs in en-US, which writes these numbers as the invariant culture does.
        private static string Number(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);

        // A mood effect or opinion offset in a tooltip, with a plus sign where it is positive.
        private static string Effect(float value) => value.ToString("+0.##;-0.##;0", CultureInfo.InvariantCulture);

        // A number of days in a tooltip, such as "1 day" or "2.5 days", in the game's own words, which each of its languages
        // has, with the plurals it needs.
        private static string Days(float days)
        {
            string number = Number(days);
            return (number == "1" ? "Period1Day".Translate() : "PeriodDays".Translate(number)).Resolve();
        }

        /// <summary>
        /// A label's placeholders: for the people involved, <c>{0}</c> in a label and named ones such as
        /// <c>{OTHERPAWN_labelShort}</c> in a <c>labelSocial</c>, and for words that depend on a person's gender, as many of
        /// the game's translations have, <c>{1_gender ? his : hers}</c>. The game also takes one inside another, as in
        /// <c>{lookup: {0}; Case; 1}</c>, which gives a name in another form: this finds the innermost.
        /// </summary>
        private static readonly Regex Placeholder = new Regex(@"\{[^{}]*\}");

        /// <summary>
        /// A label, such as "rebuffed by ...", with "..." for each person, and every form of a word that depends on a
        /// person's gender.
        /// </summary>
        private static string StageLabel(string? label)
        {
            // From the inside out, as the game does. Each round takes out at least one pair of braces and adds none.
            string text = label ?? "";
            while (Placeholder.IsMatch(text))
            {
                text = Placeholder.Replace(text, PlaceholderText);
            }
            return text;
        }

        // What a label shows for a placeholder: "..." for a person, or for what one of the game's functions, such as lookup,
        // makes of their name; or for a word that depends on a gender, its different forms, as "his/hers", in parentheses
        // where one of them adds nothing, as an ending can. The game takes two, for a man and for a woman, or three, the last
        // for someone of no gender (GrammarResolverSimple.ResolveGenderSymbol).
        private static string PlaceholderText(Match placeholder)
        {
            string text = placeholder.Value.Substring(1, placeholder.Length - 2);
            int question = text.IndexOf('?');
            if (question < 0 || !text.Substring(0, question).TrimEnd().EndsWith("_gender", StringComparison.Ordinal))
            {
                return "...";
            }
            string[] forms = text.Substring(question + 1).Split(':');
            if (forms.Length != 2 && forms.Length != 3)
            {
                return "...";
            }
            string[] different = forms.Select(form => form.Trim()).Distinct().ToArray();
            string shown = string.Join("/", different.Where(form => form.Length > 0));
            return shown.Length > 0 && different.Contains("") ? "(" + shown + ")" : shown;
        }
    }
}
