using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Xml;
using MoreOrLessRebuff;
using RimWorld;
using RimWorldTests;
using UnityEngine;
using UnityStubs.Gui;
using Verse;
using EngineInput = UnityEngine.InputSystem.InputSystem;
using EngineMouse = UnityEngine.InputSystem.Mouse;

namespace MLRTest
{
    /// <summary>
    /// In-game tests for More or Less Rebuff. Inert unless the game is started with -mlrtest and one of the names in
    /// Scenarios. main starts with no settings file and leaves one for reload, which checks that the game applied it at
    /// startup. language and german check the same after a change of language, which makes the game load all its defs
    /// again (see <see cref="MLRLanguageSwitch"/>). The add-on scenarios run with the test add-on (Tests/InGame/AddOn),
    /// which declares events of its own and changes one of the mod's, then without it, then with it again, and last with
    /// it after a change of language: the add-on's settings must come back (see <see cref="AddOnChecks"/>). remove runs
    /// with a mod that takes one of the mod's events out, and restore without it again. save saves a colony, which load
    /// loads after a restart. Tests/InGame/README.md lists what each scenario checks.
    /// Each check is logged as "[MLRTEST] PASS ..." or, as a warning, "[MLRTEST] FAIL ...", then one "[MLRTEST] RESULT"
    /// line, and the game quits. Started with -Headless, the game draws no UI, so main skips the settings window
    /// checks, and addon the page checks with the add-on's events and dev mode's hot reload, which waits for its
    /// loading screen.
    /// </summary>
    public partial class MLRTestComponent : GameComponent
    {
        private const string P = "[MLRTEST] ";

        // More or Less Rebuff's own penalties, which come first in RomanceThoughts.Penalties, with their names in English. The
        // checks of the buffs are in MLRTestBuffs.cs.
        private static readonly string[] BuiltIns = { "Rebuffed", "HadToRebuff", "BrokeUp", "CheatedOn", "Divorced", "ProposalRejected" };
        private static readonly string[] BuiltInLabels =
        {
            "Failed to romance someone", "Someone failed to romance me", "Someone broke up with me", "Someone cheated on me",
            "Someone divorced me", "Someone rejected my marriage proposal"
        };
        // "Vanilla" follows the thoughts as loaded, including Way Better Romance's XML patches (Workshop 2877731755).
        // Keep these expectations independent of both the live defs and the values More or Less Rebuff recorded.
        // The test add-on redirects ProposalRejected to its own mood thought, leaving the original in the game.
        // A property, as the static fields of a class in two files are set in no certain order, and MLRTestBuffs.cs uses it too.
        private static bool WayBetterRomance => ModLister.GetActiveModWithIdentifier("divinederivative.romance", ignorePostfix: true) != null;
        private static readonly bool TestAddOnActive = ModsConfig.IsActive("mlrtest.addon");
        private static readonly float GameProposalEffect = WayBetterRomance ? -20f : -18f;
        private static readonly int[] VanillaMood = WayBetterRomance ? new[] { 1, 1, 1, 6, 1, 5 } : new[] { 5, 5, 2, 2, 2, 5 };
        private static readonly int[] VanillaOpinion = { 5, 5, 1, 1, 1, 1 };
        private static readonly float[] VanillaMoodEffect = WayBetterRomance
            ? new[] { -1f, -2f, -10f, -10f, -20f, TestAddOnActive ? -18f : GameProposalEffect }
            : new[] { -5f, -3f, -15f, -20f, -20f, -18f };
        private static readonly float[] VanillaMoodDays = WayBetterRomance
            ? new[] { 5f, 1f, 5f, 10f, 20f, TestAddOnActive ? 25f : 10f }
            : new[] { 3f, 3f, 25f, 25f, 30f, 25f };
        private static readonly float[] VanillaOpinionOffset = WayBetterRomance
            ? new[] { -10f, -5f, -30f, -30f, -50f, -30f }
            : new[] { -10f, -15f, -50f, -70f, -70f, -30f };
        private static readonly float[] VanillaOpinionDays = WayBetterRomance
            ? new[] { 10f, 10f, 30f, 70f, 80f, 30f }
            : new[] { 10f, 10f, 60f, 120f, 180f, 60f };
        // main saves Rebuffed as -1 (follow the game). addon-off changes only BrokeUp's mood limit.
        private static readonly int[] MainMoodLimits = { VanillaMood[Rebuffed], 1, 3, 1, 0, 1 }, MainOpinionLimits = { 2, 5, 0, 1, 1, 1 };
        private static readonly int[] AddOnMoodLimits = { VanillaMood[Rebuffed], 1, 4, 1, 0, 1 };
        // The events the tests pick out, by their index in RomanceThoughts.Penalties; StartupChecks checks they still match.
        internal const int Rebuffed = 0, HadToRebuff = 1, BrokeUp = 2, CheatedOn = 3, Divorced = 4, ProposalRejected = 5;
        // An event's strengths and durations, in the order Percents lists them.
        private const int MoodStrengthPart = 0, MoodDurationPart = 1, OpinionStrengthPart = 2, OpinionDurationPart = 3;
        private static readonly string[] PartNames = { "mood strength", "mood duration", "opinion strength", "opinion duration" };
        // The settings page's buttons for each event: [-] and [+] for its limit, strength and duration, for mood, then for
        // opinion.
        private const int ButtonsPerEvent = 12;

        // Dialog_ModSettings: a 900 x 700 window with an 18 margin gives the mod 864 x 584 below its title, inside the
        // margin. The settings window checks that the open window does.
        private static readonly Rect SettingsRect = new Rect(0f, 40f, 864f, 584f);

        private readonly string scenario;
        private readonly bool active;
        private readonly bool headless;
        // Whether the runner loaded the test add-on after More or Less Rebuff (-mlrtestaddon=last), not before it.
        private readonly bool addOnLast;
        private int step, frames;
        private readonly TestChecks testChecks = new(P);
        private TestLogMark runLog = TestLogMark.FromStart;
        private Dialog_ModSettings dialog;
        private bool drawPending;
        private float drawnHeight = -1f;
        private string drawException;
        private bool drawFitted, belowOneShown, belowOneFitted;
        private string nullStageDraw = "not drawn";
        private long tipsAwayBytes = -1, oneTipBytes = -1;
        private string tipsAwayDetail = "not drawn";
        private bool rowTipInSight, rowTipOutOfSight = true, headerTipOverRow;
        private string scrolledTipsDetail = "not drawn";
        private int tipsShown = -1;
        private string tipsDetail = "not drawn";
        private bool stateKept;
        private string shotPath, longShotPath;
        private string[] shotKeys, shotOriginals, shotLabels;
        private float longHeight = -1f, longBaseHeight = -2f;
        private bool longShortened, longRestored;
        private int longTips = -1, longTexts;
        private string longDetail = "not drawn";
        private string stateDetail = "not drawn";
        private bool longNumberFits, offFits;
        private string longNumberDetail = "not drawn", offDetail = "not drawn";
        private bool longValueCut;
        private string longValueDetail = "not drawn";
        private bool scaledCuts;
        private string scaledCutsDetail = "not drawn";
        private bool languageCuts;
        private string languageCutsDetail = "not drawn";
        private Click[] clicks;
        private int clickIndex, clickPhase;
        private Vector2 clickAt;
        private SynchronizationContext mainThread;
        private float addOnHeight = -1f, shortHeight = -1f;
        private bool addOnFitted, shortFitted;
        private List<Rect> addOnButtons, shortButtons;
        // german, with a window: each tab of the page drawn in German, with all the texts there are, then with the harness's
        // translation alone, and the screenshot of the settings window.
        private readonly List<GermanPage> germanPages = new List<GermanPage>();
        private sealed record GermanPage(bool Buffs, bool TestAlone, float Height, bool Fitted, List<Rect> Buttons);
        private string germanShot;
        private string addOnShot;
        private bool mainScrolled = true, addOnScrolled, shortScrolled;
        private int sharedTipShown = -1;
        private bool bareNameTipShown;
        private string bareNameTip = "not drawn";
        // addon: the Rebuffed event before the last hot reload, which the mod replaces once it has found the thoughts
        // again, and how many hot reloads the harness has started.
        private RomanceThought beforeHotReload;
        private bool hotReloaded;
        private float hotReloadDeadline;
        private int hotReloads;
        private Pawn a, b, c, d;

        private static readonly string[] Scenarios = { "main", "reload", "language", "german", "addon", "addon-off", "addon-on", "addon-language", "remove", "restore", "save", "load" };

        // german: the name and description that the harness's German translation gives More or Less Rebuff's first event, and
        // the title and two values it translates, beside two tooltip lines (Tests/InGame/Languages/German, which the runner
        // copies into the harness).
        private const string GermanLabel = "Beim Werben abgewiesen (Test)", GermanDescription = "Test: Der Kolonist hat jemanden umworben und wurde abgewiesen.";
        private const string GermanTitle = "Mehr oder weniger Abweisung (Test)";
        private const string GermanNoLimit = "keine Grenze (Test)", GermanOff = "aus (Test)";

        // save: the colony it saves, which load loads after a restart.
        internal const string SaveName = "MLRTest_Colony";
        // save: the Rebuffed event's limits; its strengths as the colonist gains its penalties, and as the colony is
        // saved, which load starts with; and the age each penalty is given before saving, in ticks: the mood ones about
        // b, c and d, then the two opinion ones about b.
        private const int SaveMoodLimit = 3, SaveOpinionLimit = 2, GainStrength = 50, SavedMoodStrength = 200, SavedOpinionStrength = 150;
        private static readonly int[] SavedMoodAges = { 1000, 2000, 3000 }, SavedOpinionAges = { 4000, 5000 };
        // save: the buff of lovin' with b, whom a love enhancer helped, and with c, without one, at the same strengths: how many
        // about one person the page's limit lets a colonist have, and the age each is given before saving.
        private const int SaveLovinLimit = 1;
        private static readonly int[] SavedLovinAges = { 6000, 7000 };
        // load: how many ticks the game may run between loading the colony and the checks.
        private const int LoadTicksAllowed = 2500;

        private static MoreOrLessRebuffSettings Settings => MoreOrLessRebuffMod.Settings;

        public MLRTestComponent(Game game)
        {
            active = TestBatch.Scenario("mlrtest", out scenario) && Scenarios.Contains(scenario);
            headless = GenCommandLine.CommandLineArgPassed("headless");
            addOnLast = GenCommandLine.TryGetCommandLineArg("mlrtestaddon", out string order) && order == "last";
        }

        public override void StartedNewGame()
        {
            if (active)
            {
                TestWorldIdeos.CheckRemovalQueue(P);
            }
        }

        public override void GameComponentUpdate()
        {
            if (!active)
            {
                return;
            }
            try
            {
                switch (step)
                {
                    case 0:
                        if (Current.ProgramState != ProgramState.Playing || Find.CurrentMap == null || LongEventHandler.ShouldWaitForEvent)
                        {
                            return;
                        }
                        Log.Message(P + "colony ready for scenario=" + scenario + (headless ? " headless" : "") + (AddOnLoaded ? addOnLast ? " add-on last" : " add-on first" : ""));
                        // Errors from here on are the tests'. The runner also counts those the game logged as it started.
                        runLog = TestLogMark.ForErrors();
                        StartupChecks();
                        if (scenario == "load")
                        {
                            FindPawns();
                            LoadChecks();
                            step = 9;
                            return;
                        }
                        MakePawns();
                        if (scenario == "remove")
                        {
                            RemovedEventChecks();
                            step = 9;
                            return;
                        }
                        if (scenario == "save")
                        {
                            SaveChecks();
                            step = 9;
                            return;
                        }
                        if (scenario == "main")
                        {
                            MainChecks();
                            step = 1;
                            if (headless)
                            {
                                testChecks.Skip("the settings window checks", "a headless game draws no UI");
                                PersistenceChecks();
                                step = 9;
                            }
                        }
                        else if (scenario.StartsWith("addon", StringComparison.Ordinal))
                        {
                            if (scenario == "addon-language")
                            {
                                AddOnLanguageChecks();
                            }
                            if (scenario == "addon-off")
                            {
                                ConstructorApplyChecks();
                            }
                            AddOnChecks();
                            step = 9;
                            if (scenario == "addon")
                            {
                                SharedThoughtChecks();
                                SharedThoughtNameChecks();
                                TwoEventsOneThoughtChecks();
                                StageLimitChecks();
                                StackedStageChecks();
                                OwnLimitChecks();
                                DurationInEffectChecks();
                                StrengthTipChecks();
                                PresetSideChecks();
                                if (headless)
                                {
                                    testChecks.Skip("the settings page checks with the add-on's events", "a headless game draws no UI");
                                }
                                else
                                {
                                    step = 20;
                                }
                            }
                        }
                        else
                        {
                            if (scenario == "language")
                            {
                                LanguageChecks();
                            }
                            if (scenario == "german")
                            {
                                GermanChecks();
                            }
                            ReloadChecks();
                            if (scenario == "german")
                            {
                                if (headless)
                                {
                                    testChecks.Skip("the settings page checks in German", "a headless game draws no UI");
                                }
                                else
                                {
                                    step = 40;
                                    return;
                                }
                            }
                            if (scenario == "reload")
                            {
                                StartupApplyChecks();
                            }
                            step = 9;
                        }
                        return;
                    case 1:
                        // The default settings, but with the first event's mood and opinion limits at 0 ("off"), which
                        // dims its opinion strength, while its mood strength and both durations, which still apply to the
                        // penalties colonists have, stay as they are; the third's mood limit at the highest; and a
                        // strength and a duration changed. So the screenshots below show the same page each run, with
                        // buttons that can't change their value and values that differ from the game's. The clicks after
                        // them start from these settings.
                        Settings.ApplyPreset(MoreOrLessRebuffSettings.Preset.Vanilla);
                        Settings.ApplyPreset(MoreOrLessRebuffSettings.Preset.LessRebuff);
                        Settings.SetMoodLimit(Rebuffed, 0);
                        Settings.SetOpinionLimit(Rebuffed, 0);
                        Settings.SetMoodLimit(BrokeUp, MoreOrLessRebuffSettings.Highest);
                        Settings.SetMoodStrength(BrokeUp, 50);
                        Settings.SetOpinionDuration(Divorced, 150);
                        SetShotBuffs();
                        RomanceThoughts.Apply(Settings);
                        dialog = new Dialog_ModSettings(LoadedModManager.GetMod<MoreOrLessRebuffMod>());
                        Find.WindowStack.Add(dialog);
                        frames = 0;
                        step = 2;
                        return;
                    case 2:
                        // A screenshot of the window for a person to look at, such as how buttons that can't change a
                        // limit look, which no check here can see. The runner asks for it with -mlrtestshots=<folder>.
                        // A second one shows it with the texts made too long, as in LongTextChecks, for a few frames, and a
                        // third the Buffs tab.
                        if (++frames == 20 && GenCommandLine.TryGetCommandLineArg("mlrtestshots", out string shots))
                        {
                            shotPath = Path.Combine(shots, "settings-window.png");
                            longShotPath = Path.Combine(shots, "settings-window-long-texts.png");
                            ScreenCapture.CaptureScreenshot(shotPath);
                            Log.Message(P + "screenshot of the settings window: " + shotPath);
                        }
                        else if (frames == 22 && longShotPath != null)
                        {
                            shotKeys = LongTextKeys().Concat(new[] { NoLimitKey, OffKey, "MoreOrLessRebuff_TabRebuffs", "MoreOrLessRebuff_TabBuffs" }).ToArray();
                            shotOriginals = MakeTextsLong(shotKeys);
                            shotLabels = MakeLabelsLong();
                        }
                        else if (frames == 24 && longShotPath != null)
                        {
                            ScreenCapture.CaptureScreenshot(longShotPath);
                            Log.Message(P + "screenshot of the settings window with texts too long for their space: " + longShotPath);
                        }
                        else if (frames == 26 && shotKeys != null)
                        {
                            RestoreTexts(shotKeys, shotOriginals);
                            RestoreLabels(shotLabels);
                            SettingsWindow.BuffsTab = true;
                        }
                        else if (frames == 28 && shotPath != null)
                        {
                            buffsShotPath = Path.Combine(Path.GetDirectoryName(shotPath), "settings-window-buffs.png");
                            ScreenCapture.CaptureScreenshot(buffsShotPath);
                            Log.Message(P + "screenshot of the settings window's Buffs tab: " + buffsShotPath);
                        }
                        else if (frames == 30)
                        {
                            SettingsWindow.BuffsTab = false;
                        }
                        if (frames < 32)
                        {
                            return;
                        }
                        Check(Find.WindowStack.IsOpen(dialog), "the settings window opened and stayed open for 32 frames");
                        WindowFitChecks();
                        if (shotKeys != null)
                        {
                            Check(shotKeys.Select((k, i) => k.Translate() == shotOriginals[i]).All(x => x) && LabelsRestored(shotLabels),
                                "after the second screenshot, the page's texts are the language's own again");
                        }
                        clicks = Clicks().Concat(BuffClicks()).ToArray();
                        clickIndex = clickPhase = 0;
                        mainThread = SynchronizationContext.Current;
                        step = 5;
                        return;
                    case 5:
                        if (!ClickStep())
                        {
                            return;
                        }
                        // main and addon: the mouse leaves the game's window, as the engine has it when the real one does,
                        // so the page checks that follow don't have it over a cell.
                        mainThread?.Post(_ => EngineInput.QueueMouseMove(new Vector2(-1f, -1f)), null);
                        frames = 0;
                        step = 6;
                        return;
                    case 6:
                        if (++frames < 3)
                        {
                            return;
                        }
                        dialog.Close(doCloseSound: false);
                        PageScroll = Vector2.zero;
                        drawPending = true;
                        step = scenario == "addon" ? 22 : 3;
                        return;
                    case 3:
                        if (drawPending)
                        {
                            return;
                        }
                        if (shotPath != null)
                        {
                            Check(File.Exists(shotPath) && File.Exists(longShotPath), "both screenshots of the settings window were saved", shotPath + ", " + longShotPath);
                        }
                        Check(drawException == null, "the settings page draws without an exception", drawException);
                        Check(drawnHeight > 0f && drawnHeight <= SettingsRect.height, "the settings page fits the settings window",
                            "used " + drawnHeight + " of " + SettingsRect.height);
                        Check(!mainScrolled, "with More or Less Rebuff's own six penalties, the Rebuffs tab shows every row without scrolling");
                        Check(drawFitted, "every one-line text on the settings page fits its space: tab and preset names, column headers, event and row names, and values");
                        Check(belowOneShown && belowOneFitted, "with game limits below 1, the settings give \"" + SettingsWindow.LimitText(-1) + "\" and \"" + SettingsWindow.LimitText(0) + "\", and the page still fits every text",
                            "given " + belowOneShown + ", fitted " + belowOneFitted);
                        Check(nullStageDraw == "drawn", "with a null first stage, the settings page still draws, and builds that event's tooltip", nullStageDraw);
                        Check(tipsAwayBytes >= 0 && tipsAwayBytes < oneTipBytes,
                            "with the mouse off the page, drawing it builds none of the event tooltips: with their descriptions made very long, it allocates less than building one does",
                            tipsAwayDetail);
                        Check(longBaseHeight > 0f && longHeight == longBaseHeight && longShortened,
                            "with texts too long for their space, as a translation might have, the page keeps its height and shortens them",
                            "height " + longHeight + " (" + longBaseHeight + " as usual), shortened " + longShortened);
                        Check(longTexts > 0 && longTips == longTexts, "each of the " + longTexts + " shortened texts has a tooltip that starts with its full text", longDetail);
                        Check(longRestored, "after that, the page's texts are the language's own again");
                        Check(scaledCuts, "when the UI scale changes, at which the game measures text a little differently, the page cuts a long text short again", scaledCutsDetail);
                        Check(languageCuts, "when the language changes, and with it the font the game draws Chinese and Japanese in, the page cuts a long text short again", languageCutsDetail);
                        Check(longNumberFits, "with \"no limit\" far too long, the [-] and [+] buttons and the number between them stay within their column", longNumberDetail);
                        Check(offFits, "a limit of 0 shows \"" + SettingsWindow.LimitText(0) + "\", which fits also when a translation makes it wider than \"" + SettingsWindow.LimitText(-1) + "\"", offDetail);
                        Check(longValueCut, "a value far too long for its column is cut short there, with its [+] clear of the next column, and its tooltip starts with the full text", longValueDetail);
                        Check(stateKept, "drawn with another text alignment, color and font, and word wrap off, the page draws with the game's defaults, at the same height, and puts all four back", stateDetail);
                        Check(tipsShown == RomanceThoughts.Penalties.Count + 3, "the page still offers each event's tooltip, with its text, the first preset's, and two values'", tipsDetail);
                        Check(rowTipInSight, "in a page too short for every row, the first row's mood strength offers its tooltip with the mouse over it", scrolledTipsDetail);
                        Check(!rowTipOutOfSight && headerTipOverRow,
                            "with that row scrolled out of sight, under the column headers, the mouse over its strength there gets the Strength header's tooltip, not the hidden row's",
                            scrolledTipsDetail);
                        RomanceThought first = RomanceThoughts.Penalties[Rebuffed];
                        Check(first.VanillaMoodLimit == VanillaMood[Rebuffed] && first.VanillaOpinionLimit == VanillaOpinion[Rebuffed]
                            && first.MoodDef.stackLimit == Settings.MoodLimit(Rebuffed) && first.OpinionDef.stackLimitForSameOtherPawn == Settings.OpinionLimit(Rebuffed)
                            && first.MoodDef.stages[0] != null,
                            "after that, the real game limits and stages are back and the game still has the settings' limits");
                        BuffPageChecks();
                        PersistenceChecks();
                        step = 9;
                        return;
                    case 20:
                        // addon, with a window: the settings window with the add-on's events, for a person to look at, its
                        // rows scrolled to the end, where the add-on's are. The page keeps the position within its rows.
                        PageScroll = new Vector2(0f, 100000f);
                        dialog = new Dialog_ModSettings(LoadedModManager.GetMod<MoreOrLessRebuffMod>());
                        Find.WindowStack.Add(dialog);
                        frames = 0;
                        step = 21;
                        return;
                    case 21:
                        if (++frames == 20 && GenCommandLine.TryGetCommandLineArg("mlrtestshots", out string addOnShots))
                        {
                            addOnShot = Path.Combine(addOnShots, "settings-window-addon.png");
                            ScreenCapture.CaptureScreenshot(addOnShot);
                            Log.Message(P + "screenshot of the settings window with the add-on's events: " + addOnShot);
                        }
                        if (frames < 30)
                        {
                            return;
                        }
                        Check(Find.WindowStack.IsOpen(dialog), "with the add-on's events, the settings window opened and stayed open for 30 frames");
                        // The page itself keeps the position within its rows, so one that didn't scroll would leave it as set.
                        Check(PageScroll.y > 0f && PageScroll.y < 100000f, "with the add-on's events, the settings window's rows scrolled to their end", "scrolled to " + PageScroll);
                        clicks = AddOnClicks();
                        clickIndex = clickPhase = 0;
                        mainThread = SynchronizationContext.Current;
                        step = 5;
                        return;
                    case 22:
                        if (drawPending)
                        {
                            return;
                        }
                        AddOnPageChecks();
                        step = 9;
                        return;
                    case 40:
                        // german, with a window: the settings window in German, for a person to look at.
                        dialog = new Dialog_ModSettings(LoadedModManager.GetMod<MoreOrLessRebuffMod>());
                        Find.WindowStack.Add(dialog);
                        frames = 0;
                        step = 41;
                        return;
                    case 41:
                        if (++frames == 20 && GenCommandLine.TryGetCommandLineArg("mlrtestshots", out string germanShots))
                        {
                            germanShot = Path.Combine(germanShots, "settings-window-german.png");
                            ScreenCapture.CaptureScreenshot(germanShot);
                            Log.Message(P + "screenshot of the settings window in German: " + germanShot);
                        }
                        if (frames < 30)
                        {
                            return;
                        }
                        Check(Find.WindowStack.IsOpen(dialog), "in German, the settings window opened and stayed open for 30 frames");
                        dialog.Close(doCloseSound: false);
                        drawPending = true;
                        step = 42;
                        return;
                    case 42:
                        if (drawPending)
                        {
                            return;
                        }
                        GermanPageChecks();
                        step = 9;
                        return;
                    case 9:
                        if (scenario == "addon" && !hotReloaded)
                        {
                            hotReloaded = true;
                            if (headless)
                            {
                                testChecks.Skip("the hot reload checks", "the game's hot reload waits until its loading screen is drawn, which a headless game never does");
                            }
                            else
                            {
                                StartHotReload();
                                step = 30;
                                return;
                            }
                        }
                        Finish(null);
                        return;
                    case 30:
                        if (Time.realtimeSinceStartup > hotReloadDeadline)
                        {
                            Finish("60 seconds after the hot reload began, it hadn't ended, or the mod hadn't found the thoughts again");
                            return;
                        }
                        // The hot reload is a long event, and the mod's own work after it another.
                        if (LongEventHandler.AnyEventNowOrWaiting || RomanceThoughts.Penalties[Rebuffed] == beforeHotReload)
                        {
                            return;
                        }
                        if (hotReloads == 1)
                        {
                            HotReloadChecks();
                        }
                        // Each hot reload is followed by these checks, which start the next until there are three.
                        if (CodeMadeChecks())
                        {
                            return;
                        }
                        step = 9;
                        return;
                    case 10:
                        if (++frames == 30)
                        {
                            TestBatch.ExitOrContinue("mlrtest", "language", "german", MLRLanguageSwitch.BeginGerman);
                        }
                        return;
                }
            }
            catch (Exception e)
            {
                Finish("exception: " + e);
            }
        }

        public override void GameComponentOnGUI()
        {
            if (!active || !drawPending || Event.current.type != EventType.Repaint)
            {
                return;
            }
            try
            {
                if (scenario == "addon")
                {
                    AddOnPageDraws();
                    drawPending = false;
                    return;
                }
                if (scenario == "german")
                {
                    DrawGermanPages(false);
                    foreach (GermanPage page in germanPages.Where(page => !page.Fitted))
                    {
                        Log.Message(P + "the mod's own German translation has a text too long for its space on the " + (page.Buffs ? "Buffs" : "Rebuffs") + " tab, which the page cuts short");
                    }
                    WithTestGermanOnly(() => DrawGermanPages(true));
                    drawPending = false;
                    return;
                }
                drawnHeight = SettingsWindow.Draw(SettingsRect, Settings);
                drawFitted = SettingsWindow.LastDrawFitted;
                mainScrolled = SettingsWindow.LastDrawScrolled;

                // Again, with game limits below 1 on the first row, as another mod might set them: none for mood, 0 for
                // opinion. Nothing is clicked, so the page doesn't apply them to the game. Everything is put back after.
                RomanceThought t = RomanceThoughts.Penalties[Rebuffed];
                Dictionary<string, int>[] savedLimits = SaveStored();
                int vanillaMood = t.VanillaMoodLimit, vanillaOpinion = t.VanillaOpinionLimit;
                try
                {
                    t.VanillaMoodLimit = -1;
                    t.VanillaOpinionLimit = 0;
                    Settings.SetMoodLimit(Rebuffed, -1);
                    Settings.SetOpinionLimit(Rebuffed, 0);
                    belowOneShown = Settings.MoodLimit(Rebuffed) == -1 && Settings.OpinionLimit(Rebuffed) == 0;
                    SettingsWindow.Draw(SettingsRect, Settings);
                    belowOneFitted = SettingsWindow.LastDrawFitted;
                }
                finally
                {
                    t.VanillaMoodLimit = vanillaMood;
                    t.VanillaOpinionLimit = vanillaOpinion;
                    RestoreStored(savedLimits);
                }

                // And with a null first stage, which the game allows: the whole page must still draw, and build that
                // event's tooltip, the one thing on it that reads the stage. The page builds a tooltip only for the cell
                // under the mouse, so this draw uses the game's debug view "draw tooltip edges", as TooltipChecks does,
                // with which it builds them all. The stage and the debug view are put back after.
                ThoughtStage moodStage = t.MoodDef.stages[0];
                bool edges = DebugViewSettings.drawTooltipEdges;
                try
                {
                    t.MoodDef.stages[0] = null;
                    int id = new TipSignal(SettingsWindow.EventTip(t)).uniqueId;
                    IDictionary activeTips = ActiveTips();
                    activeTips.Remove(id);
                    DebugViewSettings.drawTooltipEdges = true;
                    SettingsWindow.Draw(SettingsRect, Settings);
                    nullStageDraw = activeTips.Contains(id) ? "drawn" : "drawn, but without that event's tooltip";
                }
                catch (Exception e)
                {
                    nullStageDraw = "threw " + e.GetType().Name + ": " + e.Message;
                }
                finally
                {
                    t.MoodDef.stages[0] = moodStage;
                    DebugViewSettings.drawTooltipEdges = edges;
                }

                TooltipChecks();
                ScrolledRowTipChecks();
                GuiStateChecks();
                LongTextChecks();
                UIScaleChecks();
                LanguageFontChecks();
                BuffPageDraws();
            }
            catch (Exception e)
            {
                drawException = e.ToString();
            }
            drawPending = false;
        }

        // The settings window, open, must fit the game's window whole, as the screenshots show it, and give the page the
        // rect the checks draw it in: Dialog_ModSettings puts it inside the window's margin, below the title and above
        // the close button.
        private void WindowFitChecks()
        {
            Rect window = dialog.windowRect;
            Rect page = new Rect(0f, 40f, window.width - 2f * Window.StandardMargin, window.height - 2f * Window.StandardMargin - 40f - Window.CloseButSize.y);
            Check(window.xMin >= 0f && window.yMin >= 0f && window.xMax <= UI.screenWidth && window.yMax <= UI.screenHeight && page == SettingsRect,
                "the settings window fits the game's window whole, and gives the page the space the checks draw it in",
                "window " + window + " in " + UI.screenWidth + " x " + UI.screenHeight + " at a UI scale of " + Prefs.UIScale + "; page " + page + ", checks " + SettingsRect);
        }

        /// <summary>
        /// A click on the open settings window, on the button or tab that its target then gives, from the page's corner; and
        /// what tells whether the settings and the game then have what it should give them, with what they have.
        /// </summary>
        private sealed record Click(Func<Rect> Target, string What, Func<(bool Right, string Detail)> Result);

        // A click after which the mod's own events should have these limits, and these strengths and durations (see
        // Percents), in the settings and the game.
        private static Click OwnClick(int button, string what, int[] mood, int[] opinion, int[][] values) =>
            new Click(() => SettingsWindow.LastButtons[button], what, () => OwnValues(mood, opinion, values));

        // [-] and [+] buttons of each kind of value, for mood and for opinion, a button that can't change its value, and every
        // preset, from the screenshots' settings: the defaults, but the mood and opinion limits of Rebuffed at 0 (off), the
        // mood limit of BrokeUp at 10, BrokeUp's mood strength at 50% and the opinion duration of Divorced at 150%. The last
        // click gives the defaults again.
        private static Click[] Clicks()
        {
            int[] ones = Enumerable.Repeat(1, RomanceThoughts.Penalties.Count).ToArray();
            int[] offMood = { 0, 1, 10, 1, 1, 1 }, offOpinion = { 0, 5, 1, 1, 1, 1 };
            int[] mood = { 1, 1, 9, 1, 1, 1 }, opinion = { 0, 4, 1, 1, 2, 1 };
            int[][] start = Percents((BrokeUp, MoodStrengthPart, 50), (Divorced, OpinionDurationPart, 150));
            return new[]
            {
                OwnClick(ValueButton(Rebuffed, true, SettingsWindow.Strength, true), "Rebuffed's opinion strength [+], which does nothing while its limit is off",
                    offMood, offOpinion, start),
                OwnClick(ValueButton(Rebuffed, false, SettingsWindow.Strength, true),
                    "Rebuffed's mood strength [+], which still applies to the penalties colonists have while its limit is off", offMood, offOpinion,
                    Percents((Rebuffed, MoodStrengthPart, 110), (BrokeUp, MoodStrengthPart, 50), (Divorced, OpinionDurationPart, 150))),
                OwnClick(ValueButton(Rebuffed, false, SettingsWindow.Strength, false), "Rebuffed's mood strength [-], back to 100%", offMood, offOpinion, start),
                OwnClick(ValueButton(Rebuffed, false, SettingsWindow.Duration, true),
                    "Rebuffed's mood duration [+], which still applies to the penalties colonists have while its limit is off", offMood, offOpinion,
                    Percents((Rebuffed, MoodDurationPart, 110), (BrokeUp, MoodStrengthPart, 50), (Divorced, OpinionDurationPart, 150))),
                OwnClick(ValueButton(Rebuffed, true, SettingsWindow.Duration, true),
                    "Rebuffed's opinion duration [+], which still applies to the penalties colonists have while its limit is off", offMood, offOpinion,
                    Percents((Rebuffed, MoodDurationPart, 110), (Rebuffed, OpinionDurationPart, 110), (BrokeUp, MoodStrengthPart, 50), (Divorced, OpinionDurationPart, 150))),
                OwnClick(ValueButton(Rebuffed, false, SettingsWindow.Duration, false), "Rebuffed's mood duration [-], back to 100%", offMood, offOpinion,
                    Percents((Rebuffed, OpinionDurationPart, 110), (BrokeUp, MoodStrengthPart, 50), (Divorced, OpinionDurationPart, 150))),
                OwnClick(ValueButton(Rebuffed, true, SettingsWindow.Duration, false), "Rebuffed's opinion duration [-], back to 100%", offMood, offOpinion, start),
                OwnClick(LimitButton(Rebuffed, false, true), "Rebuffed's mood [+], from off", new[] { 1, 1, 10, 1, 1, 1 }, offOpinion, start),
                OwnClick(LimitButton(HadToRebuff, true, false), "HadToRebuff's opinion [-]", new[] { 1, 1, 10, 1, 1, 1 }, new[] { 0, 4, 1, 1, 1, 1 }, start),
                OwnClick(LimitButton(BrokeUp, false, false), "BrokeUp's mood [-], from 10", mood, new[] { 0, 4, 1, 1, 1, 1 }, start),
                OwnClick(LimitButton(Divorced, true, true), "Divorced's opinion [+]", mood, opinion, start),
                OwnClick(ValueButton(BrokeUp, false, SettingsWindow.Strength, false), "BrokeUp's mood strength [-], from 50%", mood, opinion,
                    Percents((BrokeUp, MoodStrengthPart, 40), (Divorced, OpinionDurationPart, 150))),
                OwnClick(ValueButton(Divorced, true, SettingsWindow.Duration, true), "Divorced's opinion duration [+], from 150%", mood, opinion,
                    Percents((BrokeUp, MoodStrengthPart, 40), (Divorced, OpinionDurationPart, 160))),
                OwnClick(ValueButton(ProposalRejected, true, SettingsWindow.Strength, true), "ProposalRejected's opinion strength [+]", mood, opinion,
                    Percents((BrokeUp, MoodStrengthPart, 40), (Divorced, OpinionDurationPart, 160), (ProposalRejected, OpinionStrengthPart, 110))),
                OwnClick(PresetButton(MoreOrLessRebuffSettings.Preset.Vanilla), "the Vanilla preset", VanillaMood, VanillaOpinion, Percents()),
                OwnClick(PresetButton(MoreOrLessRebuffSettings.Preset.LessRebuffOpinion), "the Less Rebuff + opinion preset", ones, ones, Percents()),
                OwnClick(PresetButton(MoreOrLessRebuffSettings.Preset.LessRebuff), "the Less Rebuff preset", ones, VanillaOpinion, Percents())
            };
        }

        // addon: in rows scrolled to their end, a [-] and a [+] of one of the add-on's events there, which put its value back.
        private static Click[] AddOnClicks()
        {
            RomanceThought stacked = RomanceThoughts.Named("MLRTest_Stacked");
            int row = RomanceThoughts.Penalties.ToList().IndexOf(stacked);
            Click MoodStrength(bool plus, int percent) => new Click(() => SettingsWindow.LastButtons[ValueButton(row, false, SettingsWindow.Strength, plus)],
                "MLRTest_Stacked's mood strength " + (plus ? "[+]" : "[-]") + ", in rows that scroll,", () =>
                {
                    float[] game = stacked.MoodDef.stages.Select(s => s.baseMoodEffect).ToArray();
                    float[] expected = { -4f * percent / 100f, -10f * percent / 100f };
                    return (Settings.MoodStrength(stacked) == percent && game.Zip(expected, Mathf.Approximately).All(same => same),
                        "setting " + Settings.MoodStrength(stacked) + "%, expected " + percent + "%; game [" + string.Join(", ", game) + "], expected [" + string.Join(", ", expected) + "]");
                });
            return new[] { MoodStrength(false, 90), MoodStrength(true, 100) };
        }

        // A button's index in SettingsWindow.LastButtons on the Rebuffs tab. `column` is SettingsWindow.Limit, Strength or Duration.
        private static int PresetButton(MoreOrLessRebuffSettings.Preset preset) => MoreOrLessRebuffSettings.AllPresets.ToList().IndexOf(preset);
        private static int ValueButton(int row, bool opinion, int column, bool plus) =>
            MoreOrLessRebuffSettings.AllPresets.Count + ButtonsPerEvent * row + (opinion ? ButtonsPerEvent / 2 : 0) + 2 * column + (plus ? 1 : 0);
        private static int LimitButton(int row, bool opinion, bool plus) => ValueButton(row, opinion, SettingsWindow.Limit, plus);

        // The clicks, one step a frame, through the game's own input, as a player's mouse gives it: the mouse goes to the
        // button's center and presses, then lets go. The page must then have changed the settings and given the game the
        // new limits, with the window still open (closing it applies them too). Each frame the engine runs what was posted
        // to the main thread, then reads the mouse's buttons, then updates the game, and it forgets a press or release at
        // the end of the frame, so each change is posted from here for the next frame. Returns true once every click is
        // done, or one wasn't taken.
        private bool ClickStep()
        {
            if (clickIndex >= clicks.Length)
            {
                return true;
            }
            Click click = clicks[clickIndex];
            if (clickPhase == 0)
            {
                int buttons = ButtonCount();
                if (mainThread == null || SettingsWindow.LastButtons.Count != buttons)
                {
                    Check(false, "the harness can click the settings window",
                        mainThread == null ? "no main-thread context to post to" : SettingsWindow.LastButtons.Count + " buttons drawn, not " + buttons);
                    clickIndex = clicks.Length;
                    return true;
                }
                Vector2 down = clickAt = MouseAt(click.Target());
                mainThread.Post(_ =>
                {
                    EngineInput.QueueMouseMove(down);
                    EngineInput.QueueMouseButton(0, true, down);
                }, null);
                clickPhase = 1;
                frames = 0;
                return false;
            }
            bool pressed = EngineMouse.current.leftButton.isPressed;
            if (clickPhase == 1 && pressed)
            {
                Vector2 up = clickAt;
                mainThread.Post(_ => EngineInput.QueueMouseButton(0, false, up), null);
                clickPhase = 2;
                frames = 0;
            }
            else if (clickPhase == 2 && !pressed)
            {
                CheckClick(click);
                clickIndex++;
                clickPhase = 0;
            }
            else if (++frames > 60)
            {
                Check(false, "the game took the click on " + click.What, "the mouse button was " + (pressed ? "still down" : "never down") + " after 60 frames");
                clickIndex = clicks.Length;
                return true;
            }
            return false;
        }

        // The center of a button of the open settings window, given from the page's corner, as the game's input takes
        // the mouse: in the game window's pixels, from its bottom left corner.
        private Vector2 MouseAt(Rect button)
        {
            Vector2 ui = dialog.windowRect.position + new Vector2(Window.StandardMargin, Window.StandardMargin) + SettingsRect.position + button.center;
            return new Vector2(ui.x * Prefs.UIScale, (UI.screenHeight - ui.y) * Prefs.UIScale);
        }

        private void CheckClick(Click click)
        {
            (bool right, string detail) = click.Result();
            bool open = Find.WindowStack.IsOpen(dialog);
            Check(open && right, "clicking " + click.What + " in the settings window gives the settings expected, and the game has them, while the window is open",
                detail + (open ? "" : "; the window closed"));
        }

        private static (bool Right, string Detail) OwnValues(int[] expectedMood, int[] expectedOpinion, int[][] values)
        {
            int[] all = Enumerable.Range(0, RomanceThoughts.Penalties.Count).ToArray();
            int[] mood = all.Select(Settings.MoodLimit).ToArray(), opinion = all.Select(Settings.OpinionLimit).ToArray();
            int[] gameMood = all.Select(i => LiveMood(i).stackLimit).ToArray(), gameOpinion = all.Select(i => LiveOpinion(i).stackLimitForSameOtherPawn).ToArray();
            int[][] percents = SettingsPercents(Settings);
            string gameValues = GameValuesWrong(values);
            return (mood.SequenceEqual(expectedMood) && opinion.SequenceEqual(expectedOpinion) && gameMood.SequenceEqual(expectedMood) && gameOpinion.SequenceEqual(expectedOpinion)
                && SamePercents(percents, values) && gameValues.Length == 0,
                "settings " + LimitsText(mood, opinion) + ", " + PercentsText(percents) + "; game " + LimitsText(gameMood, gameOpinion) + (gameValues.Length > 0 ? ", " + gameValues : "")
                    + "; expected " + LimitsText(expectedMood, expectedOpinion) + ", " + PercentsText(values));
        }

        private static string LimitsText(int[] mood, int[] opinion) => "mood [" + string.Join(",", mood) + "] opinion [" + string.Join(",", opinion) + "]";

        // Tooltips are built only for the cell under the mouse. First with the mouse off the page: drawing it must build
        // none of the event tooltips. For this their descriptions are made very long, so that building even one allocates
        // far more than the rest of the page does. This engine takes the mouse position inside a GUI group from the real
        // cursor, not from one set here, so the page is drawn in a group far off the screen, where the cursor can't be.
        // Then each event's tooltip, with its text, and the first preset's must still be offered: for that, the game's
        // debug view "draw tooltip edges", with which the game, and the page, offer every tooltip whatever the mouse does.
        // Reads the game's private list of active tooltips, where each is kept under an id from its text. The descriptions
        // and the debug view are put back after.
        private void TooltipChecks()
        {
            bool edges = DebugViewSettings.drawTooltipEdges;
            try
            {
                DebugViewSettings.drawTooltipEdges = false;
                string[] descs = RomanceThoughts.Penalties.Select(t => t.Def.description).ToArray();
                foreach (RomanceThought t in RomanceThoughts.Penalties)
                {
                    t.Def.description = Repeated(t.Def.description, 20000);
                }
                try
                {
                    // The first draw fills the page's store of texts cut short.
                    DrawAway();
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    Vector2 mouse = DrawAway();
                    tipsAwayBytes = GC.GetAllocatedBytesForCurrentThread() - before;
                    before = GC.GetAllocatedBytesForCurrentThread();
                    string tip = SettingsWindow.EventTip(RomanceThoughts.Penalties[Rebuffed]);
                    oneTipBytes = GC.GetAllocatedBytesForCurrentThread() - before;
                    tipsAwayDetail = "drawing the page with the mouse at " + mouse + " in it allocated " + tipsAwayBytes
                        + " bytes; building one event tooltip, of " + tip.Length + " characters, allocates " + oneTipBytes;
                }
                finally
                {
                    for (int i = 0; i < descs.Length; i++)
                    {
                        RomanceThoughts.Penalties[i].Def.description = descs[i];
                    }
                }
                Log.Message(P + tipsAwayDetail);

                // The page gives every tooltip as a string: a TipSignal made from a TaggedString has another ID.
                string[] tips = RomanceThoughts.Penalties.Select(SettingsWindow.EventTip).ToArray();
                string[] valueTips =
                {
                    SettingsWindow.CellTip(RomanceThoughts.Penalties[Rebuffed], Settings, false, SettingsWindow.Strength),
                    SettingsWindow.CellTip(RomanceThoughts.Penalties[Divorced], Settings, true, SettingsWindow.Duration)
                };
                int[] ids = tips.Select(tip => new TipSignal(tip).uniqueId)
                    .Append(new TipSignal("MoreOrLessRebuff_Preset_Vanilla_Desc".Translate().Resolve()).uniqueId)
                    .Concat(valueTips.Select(tip => new TipSignal(tip ?? "").uniqueId)).ToArray();
                IDictionary activeTips = ActiveTips();
                foreach (int id in ids)
                {
                    activeTips.Remove(id);
                }
                DebugViewSettings.drawTooltipEdges = true;
                SettingsWindow.Draw(SettingsRect, Settings);
                bool[] shown = ids.Select(id => activeTips.Contains(id)).ToArray();
                tipsShown = shown.Count(x => x);
                tipsDetail = "missing: " + string.Join(", ", RomanceThoughts.Penalties.Select(rt => rt.key)
                    .Concat(new[] { "the Vanilla preset", "Rebuffed's mood strength", "Divorced's opinion duration" }).Where((_, i) => !shown[i]));
            }
            finally
            {
                DebugViewSettings.drawTooltipEdges = edges;
            }
        }

        // Rows that scroll out of sight lie under the page's headers and presets, or its footnote, so the mouse can be
        // over one of them there. The game's scroll view (Widgets.BeginScrollView) blocks the mouse inside it while it is
        // outside the view (Mouse.IsOver), so such a row must offer no tooltip. In a page too short for every row, the
        // mouse is put over the first row's mood strength: the engine takes the mouse from the real cursor, so the page is
        // drawn in a GUI group placed for the cursor to fall there. With the rows at the top, that strength, in sight,
        // must offer its tooltip, which shows that the mouse reaches the page. Scrolled by one row, it lies under the
        // Strength column's header, whose tooltip the mouse must get instead. The scroll position is put back after.
        private void ScrolledRowTipChecks()
        {
            Rect page = new Rect(SettingsRect.x, SettingsRect.y, SettingsRect.width, ShortPageHeight);
            // The first row's [-] and [+] for its strength, and the second row's [-], from the page's corner.
            int minus = ValueButton(Rebuffed, false, SettingsWindow.Strength, false), plus = ValueButton(Rebuffed, false, SettingsWindow.Strength, true);
            int nextRow = ValueButton(Rebuffed, true, SettingsWindow.Strength, false);
            string rowTip = SettingsWindow.CellTip(RomanceThoughts.Penalties[Rebuffed], Settings, false, SettingsWindow.Strength);
            int rowId = new TipSignal(rowTip).uniqueId, headerId = new TipSignal("MoreOrLessRebuff_ColumnStrength_Desc".Translate().Resolve()).uniqueId;
            IDictionary activeTips = ActiveTips();
            Vector2 scroll = PageScroll;
            try
            {
                PageScroll = Vector2.zero;
                DrawAway(page);
                bool scrolls = SettingsWindow.LastDrawScrolled;
                Rect[] buttons = SettingsWindow.LastButtons.ToArray();
                Vector2 inSight = new Vector2((buttons[minus].xMax + buttons[plus].xMin) / 2f, buttons[minus].center.y);
                float rowHeight = buttons[nextRow].y - buttons[minus].y;
                activeTips.Remove(rowId);
                Vector2 seen = DrawWithMouseAt(page, inSight);
                // The engine places the mouse on a grid finer than a pixel.
                rowTipInSight = scrolls && Vector2.Distance(seen, inSight) < 1f && activeTips.Contains(rowId);
                string detail = "scrolls " + scrolls + "; in sight, the mouse at " + inSight + ", seen at " + seen + ", the row's tooltip " + rowTipInSight;

                PageScroll = new Vector2(0f, rowHeight);
                DrawAway(page);
                buttons = SettingsWindow.LastButtons.ToArray();
                Vector2 outOfSight = new Vector2((buttons[minus].xMax + buttons[plus].xMin) / 2f, buttons[minus].center.y);
                activeTips.Remove(rowId);
                activeTips.Remove(headerId);
                seen = DrawWithMouseAt(page, outOfSight);
                bool there = Vector2.Distance(seen, outOfSight) < 1f && Mathf.Approximately(outOfSight.y, inSight.y - rowHeight) && Mathf.Approximately(PageScroll.y, rowHeight);
                rowTipOutOfSight = !there || activeTips.Contains(rowId);
                headerTipOverRow = there && activeTips.Contains(headerId);
                scrolledTipsDetail = detail + "; scrolled by " + PageScroll.y + " of a row's " + rowHeight + ", the mouse at " + outOfSight + ", seen at " + seen
                    + ", the row's tooltip " + activeTips.Contains(rowId) + ", the header's " + activeTips.Contains(headerId);
            }
            finally
            {
                PageScroll = scroll;
            }
        }

        /// <summary>
        /// Draws the page in a GUI group far off the screen, where the real mouse can't be over it. Returns the mouse
        /// position in the group, as the page saw it.
        /// </summary>
        private static Vector2 DrawAway() => DrawAway(SettingsRect);

        private static Vector2 DrawAway(Rect page)
        {
            Widgets.BeginGroup(new Rect(-100000f, -100000f, page.xMax, page.yMax));
            try
            {
                SettingsWindow.Draw(page, Settings);
                return Event.current.mousePosition;
            }
            finally
            {
                Widgets.EndGroup();
            }
        }

        /// <summary>
        /// Draws the page in <paramref name="page"/>, in a GUI group placed so that the real mouse is at
        /// <paramref name="target"/> from the page's corner. Returns where the page saw the mouse, from its corner.
        /// </summary>
        private static Vector2 DrawWithMouseAt(Rect page, Vector2 target)
        {
            Widgets.BeginGroup(new Rect(Event.current.mousePosition - page.position - target, page.max));
            try
            {
                SettingsWindow.Draw(page, Settings);
                return Event.current.mousePosition - page.position;
            }
            finally
            {
                Widgets.EndGroup();
            }
        }

        /// <summary>The page's private scroll position on the tab it shows, which every draw of that tab shares.</summary>
        private static Vector2 PageScroll
        {
            get => PageScrolls[SettingsWindow.BuffsTab ? 1 : 0];
            set => PageScrolls[SettingsWindow.BuffsTab ? 1 : 0] = value;
        }

        private static readonly Vector2[] PageScrolls =
            (Vector2[])typeof(SettingsWindow).GetField("scrollPositions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);

        /// <summary>The game's private list of the tooltips it is showing or about to show, by id.</summary>
        private static IDictionary ActiveTips() =>
            (IDictionary)typeof(TooltipHandler).GetField("activeTips", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);

        // The settings' private stores, by field: the limits the player has set, and the strengths and durations other than
        // 100%, by event key.
        private static readonly string[] StoreFields = { "moodLimits", "opinionLimits", "moodStrengths", "opinionStrengths", "moodDurations", "opinionDurations" };

        /// <summary>One of the settings' private stores (see <see cref="StoreFields"/>). Changes to it change the settings.</summary>
        private static Dictionary<string, int> Stored(MoreOrLessRebuffSettings settings, string field) =>
            (Dictionary<string, int>)typeof(MoreOrLessRebuffSettings).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(settings);

        /// <summary>A copy of every one of the settings' stores, for <see cref="RestoreStored"/>.</summary>
        private static Dictionary<string, int>[] SaveStored() => StoreFields.Select(field => new Dictionary<string, int>(Stored(Settings, field))).ToArray();

        /// <summary>Empty stores, for <see cref="RestoreStored"/>: the settings as new, with nothing the player has set.</summary>
        private static Dictionary<string, int>[] NoneStored() => StoreFields.Select(_ => new Dictionary<string, int>()).ToArray();

        private static void RestoreStored(Dictionary<string, int>[] saved)
        {
            for (int i = 0; i < StoreFields.Length; i++)
            {
                Dictionary<string, int> stored = Stored(Settings, StoreFields[i]);
                stored.Clear();
                foreach (KeyValuePair<string, int> value in saved[i])
                {
                    stored.Add(value.Key, value.Value);
                }
            }
        }

        // The page is drawn with the caller's text alignment, color and font set to others than the game's defaults, and word
        // wrap off: it must draw with the defaults all the same, so take the same height, and put all four back as they were.
        // The game's language worker, which sees each text the game fills in, tells what the page draws with: the first
        // such text is the line with the current preset. The real ones, and the worker, are put back after.
        private void GuiStateChecks()
        {
            LoadedLanguage language = LanguageDatabase.activeLanguage;
            FieldInfo workerField = typeof(LoadedLanguage).GetField("workerInt", BindingFlags.NonPublic | BindingFlags.Instance);
            LanguageWorker worker = language.Worker;
            GuiStateWorker seen = new GuiStateWorker();
            TextAnchor anchor = Text.Anchor;
            Color color = GUI.color;
            GameFont font = Text.Font;
            bool wrap = Text.WordWrap;
            try
            {
                Color tint = new Color(1f, 0.5f, 0.5f, 0.5f);
                Text.Anchor = TextAnchor.LowerRight;
                GUI.color = tint;
                Text.Font = GameFont.Tiny;
                Text.WordWrap = false;
                workerField.SetValue(language, seen);
                float height = SettingsWindow.Draw(SettingsRect, Settings);
                stateKept = height == drawnHeight && seen.First == (TextAnchor.UpperLeft, Color.white, GameFont.Small, true)
                    && Text.Anchor == TextAnchor.LowerRight && GUI.color == tint && Text.Font == GameFont.Tiny && !Text.WordWrap;
                stateDetail = "height " + height + " (" + drawnHeight + " as usual), drawn with " + (seen.First?.ToString() ?? "nothing seen") + ", then " + Text.Anchor + ", "
                    + GUI.color + ", " + Text.Font + ", word wrap " + Text.WordWrap;
            }
            finally
            {
                workerField.SetValue(language, worker);
                Text.Anchor = anchor;
                GUI.color = color;
                Text.Font = font;
                Text.WordWrap = wrap;
            }
        }

        // The text alignment, color, font and word wrap in use when the game first fills in a text.
        private sealed class GuiStateWorker : LanguageWorker_English
        {
            public (TextAnchor Anchor, Color Color, GameFont Font, bool Wrap)? First { get; private set; }

            public override string PostProcessed(string str)
            {
                First ??= (Text.Anchor, GUI.color, Text.Font, Text.WordWrap);
                return base.PostProcessed(str);
            }
        }

        // Texts too long for their space, as a translation might have: the event names, the column headers, the row names
        // and the preset names, each made far wider than its space in the active language for two draws. The page must keep its
        // height and shorten them, and each one's tooltip must start with the full text: shown with the game's debug view
        // "draw tooltip edges", as in TooltipChecks. One limit is set to 3, which no preset sets, so "Current settings"
        // says "Custom": a preset's long name there is a paragraph, which rightly grows. The language's own texts, the
        // settings and the debug view are put back after.
        private void LongTextChecks()
        {
            Dictionary<string, int>[] savedLimits = SaveStored();
            Dictionary<string, LoadedLanguage.KeyedReplacement> keyed = LanguageDatabase.activeLanguage.keyedReplacements;
            string[] keys = LongTextKeys();
            longTexts = RomanceThoughts.Penalties.Count + keys.Length;
            string[] originals = null, labels = null, noLimitOriginal = null, offOriginal = null;
            Vector2 mouse = Event.current.mousePosition;
            bool edges = DebugViewSettings.drawTooltipEdges;
            try
            {
                // "Off" sets the width of every value's number too, so a translation of it wider than "no limit" still fits, as
                // long as the value's column has room for it: in English, by a few characters.
                Settings.SetMoodLimit(Rebuffed, 0);
                offOriginal = MakeTextsLong(new[] { OffKey }, NoLimitKey.Translate().Length + 1);
                SettingsWindow.Draw(SettingsRect, Settings);
                bool offDrawFitted = SettingsWindow.LastDrawFitted;
                GameFont font = Text.Font;
                Text.Font = GameFont.Small;
                float offWidth = Text.CalcSize(SettingsWindow.LimitText(0)).x, noLimitWidth = Text.CalcSize(SettingsWindow.LimitText(-1)).x;
                Text.Font = font;
                offFits = offDrawFitted && Settings.MoodLimit(Rebuffed) == 0 && SettingsWindow.LimitText(0) == keyed[OffKey].value && offWidth > noLimitWidth;
                offDetail = "fitted " + offDrawFitted + ", mood limit " + Settings.MoodLimit(Rebuffed) + ", shown as \"" + SettingsWindow.LimitText(0) + "\", "
                    + offWidth + " wide, \"" + SettingsWindow.LimitText(-1) + "\" " + noLimitWidth;
                RestoreTexts(new[] { OffKey }, offOriginal);

                // Far wider than the column, the value is cut short there, with its [+] 8 pixels clear of the next column, and
                // its tooltip starts with the full text.
                offOriginal = MakeTextsLong(new[] { OffKey });
                string longTip = SettingsWindow.LimitText(0) + "\n\n" + SettingsWindow.CellTip(RomanceThoughts.Penalties[Rebuffed], Settings, false, SettingsWindow.Limit);
                int longTipId = new TipSignal(longTip).uniqueId;
                ActiveTips().Remove(longTipId);
                DebugViewSettings.drawTooltipEdges = true;
                SettingsWindow.Draw(SettingsRect, Settings);
                float plusEnd = SettingsWindow.LastButtons[LimitButton(Rebuffed, false, true)].xMax;
                float nextColumn = SettingsWindow.LastButtons[ValueButton(Rebuffed, false, SettingsWindow.Strength, false)].xMin;
                longValueCut = !SettingsWindow.LastDrawFitted && plusEnd <= nextColumn - 7.99f && ActiveTips().Contains(longTipId);
                longValueDetail = "fitted " + SettingsWindow.LastDrawFitted + ", [+] ends at " + plusEnd + ", the next column starts at " + nextColumn + ", tooltip with the full text "
                    + ActiveTips().Contains(longTipId);
                RestoreTexts(new[] { OffKey }, offOriginal);

                Settings.SetMoodLimit(Rebuffed, 3);
                Event.current.mousePosition = new Vector2(-10000f, -10000f);
                DebugViewSettings.drawTooltipEdges = false;
                longBaseHeight = Settings.CurrentPreset() == null ? SettingsWindow.Draw(SettingsRect, Settings) : -3f;
                originals = MakeTextsLong(keys);
                labels = MakeLabelsLong();
                longHeight = SettingsWindow.Draw(SettingsRect, Settings);
                longShortened = !SettingsWindow.LastDrawFitted;

                string Long(string key) => keyed[key].value;
                string Desc(string key) => key.Translate().Resolve();
                // In the order of LongTextKeys. A text with a description has it in its tooltip, after the full text.
                string[] tips = RomanceThoughts.Penalties.Select(t => t.Label + "\n\n" + SettingsWindow.EventTip(t))
                    .Concat(keys.Select(key => (key + "_Desc").CanTranslate() ? Long(key) + "\n\n" + Desc(key + "_Desc") : Long(key)))
                    .ToArray();
                int[] ids = tips.Select(tip => new TipSignal(tip).uniqueId).ToArray();
                IDictionary activeTips = ActiveTips();
                foreach (int id in ids)
                {
                    activeTips.Remove(id);
                }
                DebugViewSettings.drawTooltipEdges = true;
                SettingsWindow.Draw(SettingsRect, Settings);
                bool[] shown = ids.Select(id => activeTips.Contains(id)).ToArray();
                longTips = shown.Count(x => x);
                longDetail = "missing: " + string.Join(", ", RomanceThoughts.Penalties.Select(t => t.key).Concat(keys).Where((_, i) => !shown[i]));

                // "No limit" sets the width of every limit's number, shown or not, so a long one must not push the [+]
                // buttons out of their column.
                noLimitOriginal = MakeTextsLong(new[] { NoLimitKey });
                float column = SettingsWindow.ValueColumnWidth(SettingsRect.width);
                float number = SettingsWindow.NumberColumnWidth(column);
                longNumberFits = 2f * SettingsWindow.ButtonSize + number <= column;
                longNumberDetail = "buttons " + 2f * SettingsWindow.ButtonSize + " and number " + number + " in a column of " + column;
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
                if (noLimitOriginal != null)
                {
                    RestoreTexts(new[] { NoLimitKey }, noLimitOriginal);
                }
                if (offOriginal != null)
                {
                    RestoreTexts(new[] { OffKey }, offOriginal);
                }
                RestoreStored(savedLimits);
                DebugViewSettings.drawTooltipEdges = edges;
                Event.current.mousePosition = mouse;
            }
            longRestored = originals != null && keys.Select((k, i) => k.Translate() == originals[i]).All(x => x) && LabelsRestored(labels)
                && noLimitOriginal != null && NoLimitKey.Translate() == noLimitOriginal[0] && offOriginal != null && OffKey.Translate() == offOriginal[0];
        }

        // The page keeps the texts it cut short. The game rounds each character's width to the screen's pixels, so a text is
        // a little wider or narrower at another UI scale. At each scale the options offer, then at the first again, the page
        // must cut a text as the game does there, not as it was cut at a scale before. Some text must be cut differently at
        // two of them, or this would show nothing. The texts are only measured, not drawn. The UI scale is put back after.
        private void UIScaleChecks()
        {
            string[] texts = RomanceThoughts.Penalties.Select(t => Repeated(t.Label, 120)).ToArray();
            float width = SettingsWindow.ValueColumnWidth(SettingsRect.width);
            float preference = Prefs.UIScalePreference;
            Matrix4x4 matrix = GUI.matrix;
            GameFont font = Text.Font;
            HashSet<string> cuts = new HashSet<string>();
            List<string> wrong = new List<string>();
            try
            {
                Text.Font = GameFont.Small;
                foreach (float scale in Dialog_Options.UIScales.Append(Dialog_Options.UIScales[0]))
                {
                    Prefs.UIScalePreference = scale;
                    // As the game does before it draws anything, but ApplyUIScale leaves the matrix alone at a scale of 1.
                    GUI.matrix = Matrix4x4.identity;
                    UI.ApplyUIScale();
                    CompareCuts(texts, width, "at " + scale, cuts, wrong);
                }
            }
            finally
            {
                Prefs.UIScalePreference = preference;
                UI.ApplyUIScale();
                GUI.matrix = matrix;
                Text.Font = font;
            }
            scaledCuts = wrong.Count == 0 && cuts.Count > texts.Length;
            scaledCutsDetail = CutsDetail(texts, cuts, wrong);
        }

        // The game draws Chinese and Japanese in a font that depends on its language, and in Korean a narrower one. An event
        // of a mod with no translation keeps such a name in every language. In each language with a font of its own, then in
        // English again, the page must cut a text as the game does there, not as it was cut in a language before. Some text
        // must be cut differently in two of them, or this would show nothing. The language is only set, with its font, as
        // the game does when it changes language, but nothing is loaded. It is put back after.
        private void LanguageFontChecks()
        {
            string[] texts = new[] { "某人拒絕了我的求婚", "プロポーズを断られました" }.Select(text => Repeated(text, 120)).ToArray();
            float width = SettingsWindow.ValueColumnWidth(SettingsRect.width);
            LoadedLanguage active = LanguageDatabase.activeLanguage;
            GameFont font = Text.Font;
            HashSet<string> cuts = new HashSet<string>();
            List<string> wrong = new List<string>();
            try
            {
                Text.Font = GameFont.Small;
                foreach (string name in new[] { "English", "Japanese", "Korean", "ChineseSimplified", "ChineseTraditional", "English" })
                {
                    SetLanguageAndFont(LanguageDatabase.AllLoadedLanguages.First(language => language.LegacyFolderName == name));
                    CompareCuts(texts, width, "in " + name, cuts, wrong);
                }
            }
            finally
            {
                SetLanguageAndFont(active);
                Text.Font = font;
            }
            languageCuts = wrong.Count == 0 && cuts.Count > texts.Length;
            languageCutsDetail = CutsDetail(texts, cuts, wrong);
        }

        private static void SetLanguageAndFont(LoadedLanguage language)
        {
            LanguageDatabase.activeLanguage = language;
            GuiBackend.Current.SetTextLanguage(language.folderName);
        }

        // Adds how the game cuts each text to `cuts`, and each one the page cuts in another way to `wrong`.
        private static void CompareCuts(string[] texts, float width, string where, HashSet<string> cuts, List<string> wrong)
        {
            MethodInfo fitted = typeof(SettingsWindow).GetMethod("Fitted", BindingFlags.NonPublic | BindingFlags.Static);
            foreach (string text in texts)
            {
                string shown = (string)fitted.Invoke(null, new object[] { text, width, null }), expected = text.Truncate(width);
                cuts.Add(expected);
                if (shown != expected)
                {
                    wrong.Add(where + " \"" + shown + "\", not \"" + expected + "\"");
                }
            }
        }

        private static string CutsDetail(string[] texts, HashSet<string> cuts, List<string> wrong)
        {
            return texts.Length + " texts cut in " + cuts.Count + " ways; wrong: " + (wrong.Count == 0 ? "none" : string.Join(", ", wrong));
        }

        private const string NoLimitKey = "MoreOrLessRebuff_NoLimit";
        private const string OffKey = "MoreOrLessRebuff_Off";

        // The keys of the page's one-line texts that the long-text checks and screenshot make too long, with the event
        // names, which are the events' labels (see MakeLabelsLong).
        private static string[] LongTextKeys() => new[]
            {
                "MoreOrLessRebuff_ColumnEvent", "MoreOrLessRebuff_ColumnLimit", "MoreOrLessRebuff_ColumnStrength", "MoreOrLessRebuff_ColumnDuration", "MoreOrLessRebuff_RowMood", "MoreOrLessRebuff_RowOpinion"
            }
            .Concat(MoreOrLessRebuffSettings.AllPresets.Select(preset => "MoreOrLessRebuff_Preset_" + preset)).ToArray();

        // Repeats each text, in the active language, to at least `length` characters: by default 120, far wider than its
        // space on the page (the widest, the event column, is about 310 pixels). Counted in characters, as the screenshot step runs outside the GUI
        // pass. Returns the language's own texts, for RestoreTexts.
        private static string[] MakeTextsLong(string[] keys, int length = 120)
        {
            Dictionary<string, LoadedLanguage.KeyedReplacement> keyed = LanguageDatabase.activeLanguage.keyedReplacements;
            string[] originals = keys.Select(k => keyed[k].value).ToArray();
            for (int i = 0; i < keys.Length; i++)
            {
                keyed[keys[i]].value = Repeated(originals[i], length);
            }
            return originals;
        }

        // The text, repeated to at least `length` characters.
        private static string Repeated(string text, int length)
        {
            StringBuilder repeated = new StringBuilder(text);
            while (repeated.Length < length)
            {
                repeated.Append(' ').Append(text);
            }
            return repeated.ToString();
        }

        // The event names, which are their defs' labels, made long as MakeTextsLong makes the page's other texts. Returns
        // the defs' own labels, for RestoreLabels. A def keeps its capitalized label until told to forget it.
        private static string[] MakeLabelsLong(int length = 120)
        {
            string[] originals = RomanceThoughts.All.Select(t => t.Def.label).ToArray();
            foreach (RomanceThought t in RomanceThoughts.All)
            {
                t.Def.label = Repeated(t.Def.label, length);
                t.Def.ClearCachedData();
            }
            return originals;
        }

        private static void RestoreLabels(string[] originals)
        {
            for (int i = 0; i < originals.Length; i++)
            {
                RomanceThoughts.All[i].Def.label = originals[i];
                RomanceThoughts.All[i].Def.ClearCachedData();
            }
        }

        private static bool LabelsRestored(string[] originals) =>
            originals != null && RomanceThoughts.All.Select((t, i) => t.Def.label == originals[i] && t.Label == originals[i].CapitalizeFirst()).All(x => x);

        private static void RestoreTexts(string[] keys, string[] originals)
        {
            Dictionary<string, LoadedLanguage.KeyedReplacement> keyed = LanguageDatabase.activeLanguage.keyedReplacements;
            for (int i = 0; i < keys.Length; i++)
            {
                keyed[keys[i]].value = originals[i];
            }
        }

        // Checks that hold in every scenario: the mod is loaded and found the game's thoughts with their vanilla limits. In
        // main, LateChangeChecks too.
        private void StartupChecks()
        {
            ModContentPack mod = LoadedModManager.RunningModsListForReading.FirstOrDefault(m => m.PackageId == "githubcreaker.moreorlessrebuff");
            if (!Check(mod != null, "More or Less Rebuff is among the running mods"))
            {
                throw new Exception("More or Less Rebuff is not loaded");
            }
            Log.Message(P + "mod root=" + mod.RootDir + " folders=" + string.Join(" | ", mod.foldersToLoadDescendingOrder)
                + " assemblies=" + string.Join(", ", mod.assemblies.loadedAssemblies.Select(x => x.GetName().Name + " " + x.ManifestModule.ModuleVersionId)));
            Check(mod.assemblies.loadedAssemblies.Any(x => x.GetName().Name == "MoreOrLessRebuff"), "the game loaded MoreOrLessRebuff.dll");
            CheckNone(TestLanguage.Active(P, TestBatch.RunId("mlrtest"), scenario == "german" ? "German (Deutsch)" : "English"),
                "the game runs in the scenario's language, with its own texts in it");
            // The game drops a dependency with no download link, with only a warning. The runner names every mod it loads,
            // and the harness's `loadAfter` still puts it after More or Less Rebuff, so nothing else would show it.
            List<ModDependency> dependencies = ModLister.GetModWithIdentifier("mlrtest.harness")?.Dependencies ?? new List<ModDependency>();
            Check(dependencies.Any(d => string.Equals(d.packageId, "githubcreaker.MoreOrLessRebuff", StringComparison.OrdinalIgnoreCase)),
                "the game keeps the harness's dependency on More or Less Rebuff, from its About.xml",
                "dependencies: " + (dependencies.Count == 0 ? "none" : string.Join(", ", dependencies.Select(d => d.packageId))));
            CheckStartupWarnings();

            // Another mod can't change the mod's state by accident: no public type declares a public field that can be
            // written, a public setter, or a public array, whose items could be replaced. That includes an array, or a list or
            // dictionary that can be changed, behind a read-only type such as IReadOnlyList, which a cast gets back: for
            // static fields and properties, their value is checked too. Enums are left out, as their value field is public.
            // The harness itself sets some of these through InternalsVisibleTo.
            static bool Changeable(object value) => value is IList { IsReadOnly: false } or IDictionary { IsReadOnly: false };
            Assembly moreOrLessRebuff = mod.assemblies.loadedAssemblies.First(x => x.GetName().Name == "MoreOrLessRebuff");
            const BindingFlags declared = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
            string[] writable = moreOrLessRebuff.GetExportedTypes().Where(type => !type.IsEnum).SelectMany(type =>
                type.GetFields(declared).Where(f => (!f.IsInitOnly && !f.IsLiteral) || f.FieldType.IsArray || (f.IsStatic && !f.IsLiteral && Changeable(f.GetValue(null))))
                    .Select(f => type.Name + "." + f.Name)
                    .Concat(type.GetProperties(declared).Where(p => (p.SetMethod != null && p.SetMethod.IsPublic) || p.PropertyType.IsArray
                            || (p.GetMethod != null && p.GetMethod.IsPublic && p.GetMethod.IsStatic && p.GetIndexParameters().Length == 0 && Changeable(p.GetValue(null))))
                        .Select(p => type.Name + "." + p.Name)))
                .ToArray();
            Check(writable.Length == 0, "the mod's public types expose no state that other code can change: no writable public field, public setter or public array, nor an array, list or dictionary behind a read-only type",
                "writable: " + string.Join(", ", writable));

            // remove: the test remover's patch took out one of the mod's own events, so the checks below, which name
            // events by their index, can't run. RemovedEventChecks checks the rest once there are colonists.
            if (scenario == "remove")
            {
                return;
            }

            // The mod's own events come first, from its defs, with any other mod's after them. The checks below name
            // events by their index there, and list the game's own limits for each of the six.
            BuffStartupChecks();
            string[] keys = RomanceThoughts.Penalties.Select(t => t.key).ToArray();
            if (!Check(keys.Take(BuiltIns.Length).SequenceEqual(BuiltIns) && VanillaMood.Length == BuiltIns.Length && VanillaOpinion.Length == BuiltIns.Length,
                "the Rebuffs tab lists More or Less Rebuff's own " + BuiltIns.Length + " penalties first, in their order, and the tests list the game's own limits for each",
                "events: " + string.Join(", ", keys)))
            {
                throw new Exception("the mod's own events aren't the ones the tests know");
            }
            if (!AddOnLoaded)
            {
                Check(keys.Length == BuiltIns.Length, "with no other mod's events, the Rebuffs tab lists only those", "events: " + string.Join(", ", keys));
            }
            Check(RomanceThoughts.All.All(t => RomanceThoughts.Named(t.key) == t) && RomanceThoughts.Named("MLRTest_NoSuchEvent") == null,
                "RomanceThoughts.Named finds each event by its key, and gives null for a key no event has");
            string[] labels = RomanceThoughts.Penalties.Take(BuiltIns.Length).Select(t => t.Label).ToArray();
            // In German, the names the game's German translations give the defs, the mod's own among them if it has one.
            string[] expectedLabels = scenario == "german" ? BuiltInLabels.Select((label, i) => InjectedLabel(BuiltIns[i]) ?? label).ToArray() : BuiltInLabels;
            Check(labels.SequenceEqual(expectedLabels) && RomanceThoughts.Penalties.Take(BuiltIns.Length).All(t => !t.Description.NullOrEmpty()),
                "More or Less Rebuff's own events take their names and descriptions from their defs", "names: " + string.Join(", ", labels));

            // Each index the tests name is that of the event with the same key, so a reordered list can't make a check
            // test the wrong event.
            (int index, string key)[] named =
            {
                (Rebuffed, nameof(Rebuffed)), (HadToRebuff, nameof(HadToRebuff)), (BrokeUp, nameof(BrokeUp)), (CheatedOn, nameof(CheatedOn)),
                (Divorced, nameof(Divorced)), (ProposalRejected, nameof(ProposalRejected))
            };
            string[] misnamed = named.Where(n => n.index >= RomanceThoughts.Penalties.Count || RomanceThoughts.Penalties[n.index].key != n.key)
                .Select(n => n.key + " = " + n.index + (n.index < RomanceThoughts.Penalties.Count ? ", which is " + RomanceThoughts.Penalties[n.index].key : "")).ToArray();
            Check(misnamed.Length == 0, "the event indexes the tests name match the mod's events", "wrong: " + string.Join("; ", misnamed));

            // Before anything below reads the game's limits: these checks put the game's own limits back afterward.
            if (scenario == "main")
            {
                LateChangeChecks();
            }

            // New settings, as for a player without a settings file: a limit for every thought, at the defaults.
            try
            {
                MoreOrLessRebuffSettings settings = new MoreOrLessRebuffSettings();
                string fresh = string.Join(", ", RomanceThoughts.Penalties.Take(BuiltIns.Length).Select((t, i) => t.key + " " + settings.MoodLimit(i) + "/" + settings.OpinionLimit(i)));
                Check(Enumerable.Range(0, BuiltIns.Length).All(i => settings.MoodLimit(i) == 1 && settings.OpinionLimit(i) == VanillaOpinion[i])
                    && (AddOnLoaded || settings.CurrentPreset() == MoreOrLessRebuffSettings.Preset.LessRebuff),
                    "new settings have a limit for every thought, at the defaults: mood 1, opinion as in the game", fresh);
                Check(SamePercents(SettingsPercents(settings), Percents()), "new settings give every strength and duration as in the game: 100%", PercentsText(SettingsPercents(settings)));
            }
            catch (Exception e)
            {
                Check(false, "new settings have a limit for every thought, at the defaults: mood 1, opinion as in the game", "threw " + e.GetType().Name + ": " + e.Message);
            }

            for (int i = 0; i < BuiltIns.Length; i++)
            {
                RomanceThought t = RomanceThoughts.Penalties[i];
                Check(t.MoodDef != null && t.OpinionDef != null, t.key + ": both thoughts found");
                Check(t.VanillaMoodLimit == VanillaMood[i] && t.VanillaOpinionLimit == VanillaOpinion[i], t.key + ": vanilla limits recorded",
                    "mood " + t.VanillaMoodLimit + ", opinion " + t.VanillaOpinionLimit);
                Check(t.VanillaMoodEffects.SequenceEqual(new[] { VanillaMoodEffect[i] }) && t.VanillaOpinionOffsets.SequenceEqual(new[] { VanillaOpinionOffset[i] })
                    && Mathf.Approximately(t.VanillaMoodDays, VanillaMoodDays[i]) && Mathf.Approximately(t.VanillaOpinionDays, VanillaOpinionDays[i])
                    && t.SetsMoodDuration && t.SetsOpinionDuration,
                    t.key + ": the game's own effects and durations recorded, and the event sets both durations",
                    "mood [" + string.Join(", ", t.VanillaMoodEffects) + "] for " + t.VanillaMoodDays + " days, opinion [" + string.Join(", ", t.VanillaOpinionOffsets) + "] for "
                        + t.VanillaOpinionDays + " days, sets durations " + t.SetsMoodDuration + "/" + t.SetsOpinionDuration);
            }

            CheckNone(TestLanguage.Keys("MoreOrLessRebuff_", TranslationKeys.All), "English has exactly the " + TranslationKeys.All.Length + " expected translation keys");
            string title = LoadedModManager.GetMod<MoreOrLessRebuffMod>().SettingsCategory();
            Check(title == (scenario == "german" ? GermanTitle : "More or Less Rebuff"), "the settings title follows the game's language", title);
        }

        // The name the active language's translations give one of the mod's events, as the page shows it, or null if none does.
        private static string InjectedLabel(string key)
        {
            DefInjectionPackage package = LanguageDatabase.activeLanguage.defInjections.FirstOrDefault(p => p.defType == typeof(RomanceEventDef));
            return package != null && package.injections.TryGetValue(key + ".label", out DefInjectionPackage.DefInjection injection) && !injection.isPlaceholder
                ? injection.injection.CapitalizeFirst() : null;
        }

        private void MainChecks()
        {
            Check(!File.Exists(SettingsPath()), "no settings file at startup");

            // Defaults: Less Rebuff's original behavior.
            CheckLimits("defaults applied at startup", new[] { 1, 1, 1, 1, 1, 1 }, VanillaOpinion);
            CheckValues("defaults applied at startup", Percents());
            Check(Settings.CurrentPreset() == MoreOrLessRebuffSettings.Preset.LessRebuff, "the defaults are the Less Rebuff preset");
            Check(MoreOrLessRebuffSettings.AllPresets.OrderBy(x => x).SequenceEqual(Enum.GetValues<MoreOrLessRebuffSettings.Preset>().OrderBy(x => x)),
                "the list of presets the page shows has every preset once", string.Join(", ", MoreOrLessRebuffSettings.AllPresets));
            for (int i = 0; i < RomanceThoughts.Penalties.Count; i++)
            {
                ThoughtDef mood = RomanceThoughts.Penalties[i].MoodDef;
                ClearAll();
                Gain(mood, b, c, d);
                List<Thought_Memory> left = Memories(a, mood);
                Check(left.Count == 1 && left[0].otherPawn == d, RomanceThoughts.Penalties[i].key + ": with the defaults, the newest of three mood penalties replaces the others",
                    Describe(left));
                ClearAll();
                Gain(mood, b, b);
                Check(Memories(a, mood).Count == 1, RomanceThoughts.Penalties[i].key + ": with the defaults, a repeat from the same person doesn't stack");
            }
            OpinionStacking("with the defaults", Rebuffed, 3, 3);
            OpinionStacking("with the defaults", HadToRebuff, 3, 3);

            // Vanilla preset.
            Settings.ApplyPreset(MoreOrLessRebuffSettings.Preset.Vanilla);
            RomanceThoughts.Apply(Settings);
            CheckLimits("Vanilla preset", VanillaMood, VanillaOpinion);
            Check(Settings.CurrentPreset() == MoreOrLessRebuffSettings.Preset.Vanilla, "the Vanilla preset is recognized");
            for (int i = 0; i < RomanceThoughts.Penalties.Count; i++)
            {
                ThoughtDef mood = RomanceThoughts.Penalties[i].MoodDef;
                ClearAll();
                Gain(mood, b, c, d);
                int expected = Math.Min(3, VanillaMood[i]);
                Check(Memories(a, mood).Count == expected, RomanceThoughts.Penalties[i].key + ": with Vanilla, three mood penalties from three people leave " + expected,
                    Describe(Memories(a, mood)));
            }
            OpinionStacking("with Vanilla", Rebuffed, 5, 5);

            // With room for three memories, penalties about different people count in full, repeats less.
            // Way Better Romance caps rebuffs at one. We checked that cap above, so raise it for this comparison.
            if (VanillaMood[Rebuffed] < 3)
            {
                Settings.SetMoodLimit(Rebuffed, 3);
                RomanceThoughts.Apply(Settings);
            }
            ThoughtDef rebuffedMood = RomanceThoughts.Penalties[Rebuffed].MoodDef;
            ClearAll();
            Gain(rebuffedMood, b);
            float one = MoodOffsetOf(a, rebuffedMood);
            ClearAll();
            Gain(rebuffedMood, b, c, d);
            float three = MoodOffsetOf(a, rebuffedMood);
            Check(one < 0f && Mathf.Approximately(three, 3f * one), "three stacked rebuffs by different people count in full", "one " + one + ", three " + three);
            ClearAll();
            Gain(rebuffedMood, b, b, b);
            float same = MoodOffsetOf(a, rebuffedMood);
            float m = rebuffedMood.stackedEffectMultiplier;
            Check(Mathf.Approximately(same, one * (1f + m + m * m)), "three stacked rebuffs by the same person count less", "three " + same + ", one " + one);

            // Less Rebuff + opinion preset.
            Settings.ApplyPreset(MoreOrLessRebuffSettings.Preset.LessRebuffOpinion);
            RomanceThoughts.Apply(Settings);
            CheckLimits("Less Rebuff + opinion preset", new[] { 1, 1, 1, 1, 1, 1 }, new[] { 1, 1, 1, 1, 1, 1 });
            Check(Settings.CurrentPreset() == MoreOrLessRebuffSettings.Preset.LessRebuffOpinion, "the Less Rebuff + opinion preset is recognized");
            OpinionStacking("with Less Rebuff + opinion", Rebuffed, 3, 1);
            OpinionStacking("with Less Rebuff + opinion", HadToRebuff, 3, 1);
            // The limit is per person: a penalty about someone else doesn't remove this one.
            ThoughtDef rebuffedOpinion = RomanceThoughts.Penalties[Rebuffed].OpinionDef;
            ClearAll();
            Gain(rebuffedOpinion, b, c);
            Check(Memories(a, rebuffedOpinion, b).Count == 1 && Memories(a, rebuffedOpinion, c).Count == 1,
                "with Less Rebuff + opinion, a penalty about one person stays when another person gives the same one", Describe(Memories(a, rebuffedOpinion)));

            PresetStorageChecks();

            // A custom limit above the game's own, and a limit set to the game's own value.
            Settings.ApplyPreset(MoreOrLessRebuffSettings.Preset.LessRebuff);
            Settings.SetMoodLimit(BrokeUp, 3);
            RomanceThoughts.Apply(Settings);
            Check(RomanceThoughts.Penalties[BrokeUp].MoodDef.stackLimit == 3, "a custom mood limit of 3 is applied");
            Check(Settings.CurrentPreset() == null, "custom settings match no preset");
            ClearAll();
            Gain(RomanceThoughts.Penalties[BrokeUp].MoodDef, b, c, d);
            Check(Memories(a, RomanceThoughts.Penalties[BrokeUp].MoodDef).Count == 3, "with a custom limit of 3, three break-ups stack (the game allows " + VanillaMood[BrokeUp] + ")");
            // Opinion limits above the game's own, for the four events whose opinion penalty the game allows once per person:
            // repeats from the same person then stack, up to the limit.
            int[] onePerPerson = { BrokeUp, CheatedOn, Divorced, ProposalRejected };
            foreach (int i in onePerPerson)
            {
                Settings.SetOpinionLimit(i, 3);
            }
            RomanceThoughts.Apply(Settings);
            foreach (int i in onePerPerson)
            {
                Check(VanillaOpinion[i] == 1 && LiveOpinion(i).stackLimitForSameOtherPawn == 3,
                    RomanceThoughts.Penalties[i].key + ": a custom opinion limit of 3 is applied (the game allows 1)", "limit " + LiveOpinion(i).stackLimitForSameOtherPawn);
                OpinionStacking("with a custom opinion limit of 3", i, 4, 3);
            }

            // A limit of 0 turns the penalty off: the game adds it, then drops it at once. One the colonist had before goes
            // the next time they get the same penalty: for mood, from anyone (a repeat from the same person renews it
            // first); for opinion, about the same person.
            Settings.ApplyPreset(MoreOrLessRebuffSettings.Preset.LessRebuff);
            RomanceThoughts.Apply(Settings);
            ClearAll();
            Gain(rebuffedMood, b);
            Gain(rebuffedOpinion, b, c);
            Settings.SetMoodLimit(Rebuffed, 0);
            Settings.SetOpinionLimit(Rebuffed, 0);
            RomanceThoughts.Apply(Settings);
            Check(rebuffedMood.stackLimit == 0 && rebuffedOpinion.stackLimitForSameOtherPawn == 0, "limits of 0 are applied",
                "mood " + rebuffedMood.stackLimit + ", opinion " + rebuffedOpinion.stackLimitForSameOtherPawn);
            Gain(rebuffedMood, b);
            Gain(rebuffedOpinion, b);
            Check(Memories(a, rebuffedMood).Count == 0 && Memories(a, rebuffedOpinion, b).Count == 0 && Memories(a, rebuffedOpinion, c).Count == 1,
                "with limits of 0, a rebuff takes away the mood penalty the colonist had, and their opinion penalty about that person, but not one about someone else",
                "mood: " + Describe(Memories(a, rebuffedMood)) + "; opinion: " + Describe(Memories(a, rebuffedOpinion)));
            ClearAll();
            Gain(rebuffedMood, b, c);
            Gain(rebuffedOpinion, b, c);
            Check(Memories(a, rebuffedMood).Count == 0 && Memories(a, rebuffedOpinion).Count == 0 && MoodOffsetOf(a, rebuffedMood) == 0f,
                "with limits of 0, rebuffs by two people leave no mood or opinion penalty",
                "mood: " + Describe(Memories(a, rebuffedMood)) + "; opinion: " + Describe(Memories(a, rebuffedOpinion)));
            Settings.ApplyPreset(MoreOrLessRebuffSettings.Preset.LessRebuff);
            RomanceThoughts.Apply(Settings);
            ClearAll();

            ValueChecks();
            OffValueChecks();
            ExactDefaultChecks();
            StageChangeChecks();
            ExplicitChoiceChecks();
            LimitStepChecks();
            NoLimitChecks();
            EventTipChecks();
            TipTextChecks();
            NullArgumentChecks();
            BuffChecks();
        }

        // Strength and duration: percentages of the game's own values, which the page sets for each event's mood and
        // opinion penalty. The game reads a mood penalty's strength, and both penalties' duration, from the thought each
        // time, so a change applies to the penalties colonists already have too; each opinion penalty keeps the strength it
        // started with, so a change applies to new ones. The settings go back to the defaults after.
        private void ValueChecks()
        {
            RomanceThought rebuffed = RomanceThoughts.Penalties[Rebuffed], brokeUp = RomanceThoughts.Penalties[BrokeUp];
            ThoughtDef rebuffedMood = rebuffed.MoodDef, rebuffedOpinion = rebuffed.OpinionDef;

            // Strength. The opinion penalty brings its mood penalty, through the thought's thoughtToMake.
            ClearAll();
            Gain(rebuffedOpinion, b);
            float moodBefore = MoodOffsetOf(a, rebuffedMood), opinionBefore = OpinionOf(rebuffedOpinion, b);
            Settings.SetMoodStrength(rebuffed, 50);
            Settings.SetOpinionStrength(rebuffed, 50);
            RomanceThoughts.Apply(Settings);
            CheckValues("mood and opinion strengths of 50% for Rebuffed", Percents((Rebuffed, MoodStrengthPart, 50), (Rebuffed, OpinionStrengthPart, 50)));
            float moodAfter = MoodOffsetOf(a, rebuffedMood), opinionKept = OpinionOf(rebuffedOpinion, b);
            Check(moodBefore < 0f && Mathf.Approximately(moodAfter, moodBefore / 2f), "a mood strength of 50% halves the mood penalty a colonist already has, at once",
                "before " + moodBefore + ", after " + moodAfter);
            Gain(rebuffedOpinion, c);
            float opinionNew = OpinionOf(rebuffedOpinion, c);
            Check(opinionBefore < 0f && Mathf.Approximately(opinionKept, opinionBefore) && Mathf.Approximately(opinionNew, opinionBefore / 2f),
                "an opinion strength of 50% halves new opinion penalties, and leaves those colonists already have",
                "before " + opinionBefore + ", the same one after " + opinionKept + ", a new one " + opinionNew);
            string moodTip = SettingsWindow.CellTip(rebuffed, Settings, false, SettingsWindow.Strength) ?? "";
            string opinionTip = SettingsWindow.CellTip(rebuffed, Settings, true, SettingsWindow.Strength) ?? "";
            float moodEffect = VanillaMoodEffect[Rebuffed], opinionOffset = VanillaOpinionOffset[Rebuffed];
            Check(moodTip.StartsWith(Number(moodEffect / 2f) + " mood, where the game has " + Number(moodEffect) + ".", StringComparison.Ordinal)
                && opinionTip.StartsWith(Number(opinionOffset / 2f) + " opinion, where the game has " + Number(opinionOffset) + ".", StringComparison.Ordinal),
                "a strength's tooltip gives the penalty with the settings, then in the game", moodTip + " / " + opinionTip);

            // Age both penalties past half their expected duration, but short of expiry at 100%.
            int moodTicks = Mathf.RoundToInt(VanillaMoodDays[BrokeUp] * GenDate.TicksPerDay);
            int opinionTicks = Mathf.RoundToInt(VanillaOpinionDays[BrokeUp] * GenDate.TicksPerDay);
            ThoughtDef brokeUpMood = brokeUp.MoodDef, brokeUpOpinion = brokeUp.OpinionDef;
            ClearAll();
            Gain(brokeUpOpinion, b);
            Thought_Memory moodMemory = Memories(a, brokeUpMood, b).FirstOrDefault(), opinionMemory = Memories(a, brokeUpOpinion, b).FirstOrDefault();
            if (Check(moodMemory != null && opinionMemory != null, "BrokeUp's opinion penalty brings its mood penalty"))
            {
                moodMemory.age = moodTicks * 3 / 5;
                opinionMemory.age = opinionTicks * 2 / 3;
                bool keptBefore = !moodMemory.ShouldDiscard && !opinionMemory.ShouldDiscard;
                Settings.SetMoodDuration(brokeUp, 50);
                Settings.SetOpinionDuration(brokeUp, 50);
                RomanceThoughts.Apply(Settings);
                int moodHalf = moodMemory.DurationTicks, opinionHalf = opinionMemory.DurationTicks;
                bool goneAtHalf = moodMemory.ShouldDiscard && opinionMemory.ShouldDiscard;
                Settings.SetMoodDuration(brokeUp, 150);
                Settings.SetOpinionDuration(brokeUp, 150);
                RomanceThoughts.Apply(Settings);
                Check(keptBefore && goneAtHalf && moodHalf == moodTicks / 2 && opinionHalf == opinionTicks / 2 && !moodMemory.ShouldDiscard && !opinionMemory.ShouldDiscard
                    && moodMemory.DurationTicks == moodTicks * 3 / 2 && opinionMemory.DurationTicks == opinionTicks * 3 / 2,
                    "a duration applies at once to the penalties colonists already have, mood and opinion: at 50% they are past it, at 150% they last longer",
                    "kept before " + keptBefore + "; at 50%: " + moodHalf + " and " + opinionHalf + " ticks, past them " + goneAtHalf + "; at 150%: " + moodMemory.DurationTicks
                        + " and " + opinionMemory.DurationTicks + ", past them " + moodMemory.ShouldDiscard + "/" + opinionMemory.ShouldDiscard);

                // BrokeUp fades from 70% of its duration. At 85% of its original duration, it counts half,
                // 5/27 with the duration shortened to 90%, and in full when extended to 150%.
                if (Check(opinionMemory is Thought_MemorySocial, "BrokeUp's opinion penalty is a social memory"))
                {
                    Thought_MemorySocial social = (Thought_MemorySocial)opinionMemory;
                    social.age = opinionTicks * 85 / 100;
                    float CountsAt(int percent)
                    {
                        Settings.SetOpinionDuration(brokeUp, percent);
                        RomanceThoughts.Apply(Settings);
                        return social.OpinionOffset() / social.opinionOffset;
                    }
                    float atGame = CountsAt(100), atShorter = CountsAt(90), atLonger = CountsAt(150);
                    Check(Mathf.Approximately(brokeUpOpinion.lerpOpinionToZeroAfterDurationPct, 0.7f) && Mathf.Abs(atGame - 0.5f) < 0.001f
                        && Mathf.Abs(atShorter - 5f / 27f) < 0.001f && Mathf.Abs(atLonger - 1f) < 0.001f,
                        "at 85% of its original duration, an opinion penalty counts half at 100%, less at 90% and in full at 150%",
                        "at 100% " + atGame + ", at 90% " + atShorter + ", at 150% " + atLonger);
                }
            }
            CheckValues("those, and mood and opinion durations of 150% for BrokeUp",
                Percents((Rebuffed, MoodStrengthPart, 50), (Rebuffed, OpinionStrengthPart, 50), (BrokeUp, MoodDurationPart, 150), (BrokeUp, OpinionDurationPart, 150)));
            string durationTip = SettingsWindow.CellTip(brokeUp, Settings, false, SettingsWindow.Duration) ?? "";
            string limitTip = SettingsWindow.CellTip(brokeUp, Settings, false, SettingsWindow.Limit) ?? "";
            Check(durationTip.Contains(Number(VanillaMoodDays[BrokeUp] * 1.5f)) && durationTip.Contains(" " + Number(VanillaMoodDays[BrokeUp]))
                && limitTip.Contains(SettingsWindow.LimitText(VanillaMood[BrokeUp])),
                "a duration's tooltip gives the days with the settings, and in the game, and a limit's gives the game's own", durationTip + " / " + limitTip);

            // Presets: Vanilla gives the game's own values back, and the other two leave them as they are, so they are
            // recognized whatever the values.
            int[][] changed = SettingsPercents(Settings);
            Settings.ApplyPreset(MoreOrLessRebuffSettings.Preset.LessRebuffOpinion);
            bool keptByOpinion = SamePercents(SettingsPercents(Settings), changed) && Settings.CurrentPreset() == MoreOrLessRebuffSettings.Preset.LessRebuffOpinion;
            Settings.ApplyPreset(MoreOrLessRebuffSettings.Preset.LessRebuff);
            bool keptByLessRebuff = SamePercents(SettingsPercents(Settings), changed) && Settings.CurrentPreset() == MoreOrLessRebuffSettings.Preset.LessRebuff;
            Check(!SamePercents(changed, Percents()) && keptByOpinion && keptByLessRebuff,
                "the Less Rebuff presets leave strength and duration as they are, and are recognized whatever they are", PercentsText(SettingsPercents(Settings)));
            Settings.ApplyPreset(MoreOrLessRebuffSettings.Preset.Vanilla);
            bool vanilla = Settings.CurrentPreset() == MoreOrLessRebuffSettings.Preset.Vanilla;
            Settings.SetOpinionDuration(rebuffed, 90);
            bool notVanilla = Settings.CurrentPreset() == null;
            Settings.SetOpinionDuration(rebuffed, 100);
            RomanceThoughts.Apply(Settings);
            Check(vanilla && notVanilla && Settings.CurrentPreset() == MoreOrLessRebuffSettings.Preset.Vanilla,
                "the Vanilla preset gives the game's own strengths and durations, and with any other, the settings aren't Vanilla",
                "Vanilla " + vanilla + ", then with one duration at 90% " + (notVanilla ? "Custom" : "still a preset"));
            CheckValues("after the Vanilla preset", Percents());

            // The setters store what loading the settings would: 10% to 200%, between the steps too; any other value gives
            // 100%.
            (int percent, int stored)[] cases = { (250, 100), (5, 100), (0, 100), (-10, 100), (55, 55), (10, 10), (200, 200) };
            string wrongSet = "";
            foreach ((int percent, int stored) in cases)
            {
                Settings.SetMoodStrength(rebuffed, percent);
                Settings.SetOpinionStrength(rebuffed, percent);
                Settings.SetMoodDuration(rebuffed, percent);
                Settings.SetOpinionDuration(rebuffed, percent);
                int[] got = { Settings.MoodStrength(rebuffed), Settings.OpinionStrength(rebuffed), Settings.MoodDuration(rebuffed), Settings.OpinionDuration(rebuffed) };
                if (got.Any(value => value != stored))
                {
                    wrongSet += percent + " gives " + string.Join("/", got) + "; ";
                }
            }
            Check(wrongSet.Length == 0, "setting a strength or duration of 10% to 200% keeps it, between the steps too, and any other value gives 100%, as loading the settings would",
                wrongSet);

            // The page's [-] and [+]: steps of 10% from 10% to 200%, and from a value between the steps, to the next step. A
            // direction of 0, which the page never gives, as another mod might, leaves the value.
            int[][] steps =
            {
                new[] { 100, 90, 110 }, new[] { 10, 10, 20 }, new[] { 200, 190, 200 }, new[] { 105, 100, 110 }, new[] { 15, 10, 20 }, new[] { 195, 190, 200 },
                new[] { 55, 50, 60 }
            };
            string wrongStep = string.Join("; ", steps
                .Where(x => MoreOrLessRebuffSettings.StepPercent(x[0], -1) != x[1] || MoreOrLessRebuffSettings.StepPercent(x[0], 1) != x[2]
                    || MoreOrLessRebuffSettings.StepPercent(x[0], 0) != x[0])
                .Select(x => x[0] + "%: [-] " + MoreOrLessRebuffSettings.StepPercent(x[0], -1) + ", [+] " + MoreOrLessRebuffSettings.StepPercent(x[0], 1) + ", 0 "
                    + MoreOrLessRebuffSettings.StepPercent(x[0], 0)));
            HashSet<int> offered = ReachablePercents(MoreOrLessRebuffSettings.DefaultPercent);
            Check(wrongStep.Length == 0 && offered.SetEquals(Enumerable.Range(1, 20).Select(x => 10 * x)),
                "the strength and duration buttons step by 10%, from 10% to 200%, and from a value between the steps to the next one, and a step of 0 leaves the value",
                wrongStep + "; from 100% they offer " + string.Join(" ", offered.OrderBy(x => x)));

            Settings.ApplyPreset(MoreOrLessRebuffSettings.Preset.Vanilla);
            Settings.ApplyPreset(MoreOrLessRebuffSettings.Preset.LessRebuff);
            RomanceThoughts.Apply(Settings);
            ClearAll();
        }

        // Every percentage the strength and duration buttons can reach from start.
        private static HashSet<int> ReachablePercents(int start)
        {
            HashSet<int> seen = new HashSet<int> { start };
            Queue<int> queue = new Queue<int>(seen);
            while (queue.Count > 0)
            {
                int percent = queue.Dequeue();
                foreach (int next in new[] { MoreOrLessRebuffSettings.StepPercent(percent, -1), MoreOrLessRebuffSettings.StepPercent(percent, 1) })
                {
                    if (seen.Add(next))
                    {
                        queue.Enqueue(next);
                    }
                }
            }
            return seen;
        }

        // The opinion the colonist's first penalty of the thought about the pawn gives, or NaN if they have none.
        private float OpinionOf(ThoughtDef def, Pawn about)
        {
            List<Thought_Memory> memories = Memories(a, def, about);
            return memories.Count > 0 ? ((ISocialThought)memories[0]).OpinionOffset() : float.NaN;
        }

        // Another mod calling the mod's public methods with null gets an ArgumentNullException that names the argument,
        // not a NullReferenceException from inside them, and nothing changes.
        private void NullArgumentChecks()
        {
            string Limits() => string.Join(" ", RomanceThoughts.All.Select(t => t.MoodDef?.stackLimit + "/" + t.OpinionDef?.stackLimitForSameOtherPawn + "/"
                + t.MoodDef?.stages[0]?.baseMoodEffect + "/" + t.OpinionDef?.durationDays));
            static string Thrown(Action call)
            {
                try
                {
                    call();
                    return "nothing";
                }
                catch (ArgumentNullException e)
                {
                    return "ArgumentNullException(" + e.ParamName + ")";
                }
                catch (Exception e)
                {
                    return e.GetType().Name;
                }
            }
            string before = Limits();
            string apply = Thrown(() => RomanceThoughts.Apply(null));
            string draw = Thrown(() => SettingsWindow.Draw(SettingsRect, null));
            string tip = Thrown(() => SettingsWindow.EventTip(null));
            string named = Thrown(() => RomanceThoughts.Named(null));
            string[] settings =
            {
                Thrown(() => Settings.MoodLimit(null)), Thrown(() => Settings.OpinionLimit(null)),
                Thrown(() => Settings.SetMoodLimit(null, 1)), Thrown(() => Settings.SetOpinionLimit(null, 1)),
                Thrown(() => Settings.MoodStrength(null)), Thrown(() => Settings.OpinionStrength(null)),
                Thrown(() => Settings.MoodDuration(null)), Thrown(() => Settings.OpinionDuration(null)),
                Thrown(() => Settings.MoodDurationInEffect(null)), Thrown(() => Settings.OpinionDurationInEffect(null)),
                Thrown(() => Settings.SetMoodStrength(null, 50)), Thrown(() => Settings.SetOpinionStrength(null, 50)),
                Thrown(() => Settings.SetMoodDuration(null, 50)), Thrown(() => Settings.SetOpinionDuration(null, 50))
            };
            string after = Limits();
            Check(apply == "ArgumentNullException(settings)" && draw == "ArgumentNullException(settings)" && tip == "ArgumentNullException(t)"
                && named == "ArgumentNullException(key)" && settings.All(x => x == "ArgumentNullException(t)") && after == before,
                "the mod's public methods, given null, throw an ArgumentNullException that names the argument, and change nothing",
                "Apply: " + apply + ", Draw: " + draw + ", EventTip: " + tip + ", Named: " + named + ", the settings' methods: " + string.Join(", ", settings)
                    + "; limits " + before + " then " + after);
        }

        /// <summary>
        /// Each event's tooltip, also for thoughts another mod might change: a null first stage, which the game allows; a
        /// <c>labelSocial</c>, which the Social tab shows in place of the label and which names people with
        /// <c>{OTHERPAWN_...}</c>; labels with words that depend on a person's gender, as many of the game's translations
        /// have; a duration of one day; or no mood thought at all. Each change is put back right after.
        /// </summary>
        private void EventTipChecks()
        {
            RomanceThought t = RomanceThoughts.Penalties[Rebuffed];
            ThoughtDef moodDef = t.MoodDef, opinionDef = t.OpinionDef;
            ThoughtStage moodStage = moodDef.stages[0], opinionStage = opinionDef.stages[0];
            string description = t.Description;
            string moodLabel = moodStage.label.Replace("{0}", "...");
            string opinionLabel = opinionStage.label.Replace("{0}", "...");

            string[] lines = TipLines(t);
            Check(lines.Length == 4 && lines[0] == description && lines[1] == "" && lines[2].Quotes(moodLabel) && lines[3].Quotes(opinionLabel),
                "Rebuffed: the tooltip has the description, a blank line, then the mood and opinion lines", string.Join(" / ", lines));

            try
            {
                moodDef.stages[0] = null;
                lines = TipLines(t);
            }
            finally
            {
                moodDef.stages[0] = moodStage;
            }
            Check(lines.Length == 3 && lines[1] == "" && lines[2].Quotes(opinionLabel),
                "with a null first mood stage, the tooltip leaves the mood line out and keeps the blank line", string.Join(" / ", lines));

            try
            {
                opinionDef.stages[0] = null;
                lines = TipLines(t);
            }
            finally
            {
                opinionDef.stages[0] = opinionStage;
            }
            Check(lines.Length == 3 && lines[1] == "" && lines[2].Quotes(moodLabel),
                "with a null first opinion stage, the tooltip leaves the opinion line out", string.Join(" / ", lines));

            try
            {
                t.MoodDef = null;
                lines = TipLines(t);
            }
            finally
            {
                t.MoodDef = moodDef;
            }
            Check(lines.Length == 3 && lines[1] == "" && lines[2].Quotes(opinionLabel),
                "with no mood thought, the opinion line still follows a blank line", string.Join(" / ", lines));

            string labelSocial = opinionStage.labelSocial;
            try
            {
                opinionStage.labelSocial = "snubbed by {OTHERPAWN_labelShort}";
                lines = TipLines(t);
            }
            finally
            {
                opinionStage.labelSocial = labelSocial;
            }
            Check(lines.Length == 4 && lines[3].Quotes("snubbed by ..."),
                "with a labelSocial, the opinion line shows it, with \"...\" for the person", string.Join(" / ", lines));

            // Words that depend on the other person's gender, as in the game's Russian, French and Polish labels: each
            // different form, not "..." in their place, also the third the game takes, for someone of no gender. A
            // placeholder of another kind with two texts still gives "...".
            string moodStageLabel = moodStage.label;
            string[] gendered, endings;
            try
            {
                moodStage.label = "{0} {1_gender ? refused_m : refused_f}";
                opinionStage.labelSocial = "{OTHERPAWN_gender ? refused_m : refused_f : refused_n} me";
                gendered = TipLines(t);
                moodStage.label = "{0} refuse{1_gender ? : e}";
                opinionStage.labelSocial = "refuse{1_gender ? d : da} {1_humanlike ? one : other} {1_gender ? same : same} {1_gender ? his : her : his}";
                endings = TipLines(t);
            }
            finally
            {
                moodStage.label = moodStageLabel;
                opinionStage.labelSocial = labelSocial;
            }
            Check(gendered.Length == 4 && gendered[2].Quotes("... refused_m/refused_f") && gendered[3].Quotes("refused_m/refused_f/refused_n me"),
                "with a word in a label that depends on the other person's gender, the tooltip shows its two or three forms", string.Join(" / ", gendered));
            Check(endings.Length == 4 && endings[2].Quotes("... refuse(e)") && endings[3].Quotes("refused/da ... same his/her"),
                "with an ending that depends on it, the tooltip shows each different one once, or the only one in parentheses", string.Join(" / ", endings));

            // A placeholder inside another, which the game resolves from the inside out: a name in a function, also one in
            // another, gives "...", and one in a form of a word that depends on a gender stays in that form.
            string[] nested;
            try
            {
                moodStage.label = "refused by {lookup: {replace: {0}; \"a\"-\"b\"}; Case; 1}";
                opinionStage.labelSocial = "{1_gender ? {0} refused_m : {lookup: {0}; Case; 1} refused_f} me";
                nested = TipLines(t);
            }
            finally
            {
                moodStage.label = moodStageLabel;
                opinionStage.labelSocial = labelSocial;
            }
            Check(nested.Length == 4 && nested[2].Quotes("refused by ...") && nested[3].Quotes("... refused_m/... refused_f me"),
                "with a placeholder inside another in a label, the tooltip shows none of the game's symbols", string.Join(" / ", nested));

            // The game starts a sentence, with a capital, after ". ", "!", "?" or ":" in a text it fills in. The tooltip must give
            // a label as it is, also after a colon in the translated text, with "..." for the person before a word.
            LoadedLanguage.KeyedReplacement moodTip = LanguageDatabase.activeLanguage.keyedReplacements["MoreOrLessRebuff_MoodTip"];
            string moodTipText = moodTip.value;
            string asIs, withReplacement;
            try
            {
                moodTip.value = "In the game: {0} gives {1} mood for {2}.";
                moodStage.label = "{0} left me. why? oh: well! so";
                asIs = TipLines(t).ElementAtOrDefault(2);

                // The same label can also be an argument to a function. It must reach the game with all three dots together.
                moodTip.value = "{2} / {replace: {0}; \"...\"-\"…\"} / {1}: {0}";
                moodStage.label = "{0} left me";
                withReplacement = TipLines(t).ElementAtOrDefault(2);
            }
            finally
            {
                moodTip.value = moodTipText;
                moodStage.label = moodStageLabel;
            }
            string asIsExpected = "In the game: ... left me. why? oh: well! so gives " + Number(VanillaMoodEffect[Rebuffed]) + " mood for " + Number(VanillaMoodDays[Rebuffed]) + " days.";
            Check(asIs == asIsExpected, "the tooltip gives a label as it is, with no capital after \"...\", or after a colon or the end of a sentence", asIs + " | expected: " + asIsExpected);
            string replacedExpected = Number(VanillaMoodDays[Rebuffed]) + " days / … left me / " + Number(VanillaMoodEffect[Rebuffed]) + ": ... left me";
            Check(withReplacement == replacedExpected, "a translation can replace the three dots in a label and also show the original label as written",
                withReplacement + " | expected: " + replacedExpected);

            // The game's worker for a language changes words by the letters beside them, so it must see the label itself. Korean
            // picks a particle by the label's last letter, whether it ends in a consonant or not, also past a quotation mark.
            // French shortens "de" before a vowel.
            LoadedLanguage language = LanguageDatabase.activeLanguage;
            FieldInfo workerField = typeof(LoadedLanguage).GetField("workerInt", BindingFlags.NonPublic | BindingFlags.Instance);
            LanguageWorker ownWorker = language.Worker;
            string consonant, vowel, french;
            try
            {
                workerField.SetValue(language, new LanguageWorker_Korean());
                moodTip.value = "\"{0}\"(은)는 {1}";
                moodStage.label = "{0}에게 차임";
                consonant = TipLines(t).ElementAtOrDefault(2);
                moodStage.label = "{0}의 거부";
                vowel = TipLines(t).ElementAtOrDefault(2);
                workerField.SetValue(language, new LanguageWorker_French());
                moodTip.value = "Effet de {0} : {1}";
                moodStage.label = "abandon par {0}";
                french = TipLines(t).ElementAtOrDefault(2);
            }
            finally
            {
                workerField.SetValue(language, ownWorker);
                moodTip.value = moodTipText;
                moodStage.label = moodStageLabel;
            }
            string moodNumber = Number(VanillaMoodEffect[Rebuffed]);
            Check(consonant == "\"...에게 차임\"은 " + moodNumber && vowel == "\"...의 거부\"는 " + moodNumber,
                "in Korean, the game picks the particle after a label by the label's last letter", consonant + " / " + vowel);
            Check(french == "Effet d'abandon par ... : " + moodNumber, "in French, the game shortens \"de\" before a label that starts with a vowel", french);

            // "1 day", not "1 days": for a duration the settings make one day, and for a thought that lasts one in the game.
            string oneDay, twoDays;
            float opinionDays = t.VanillaOpinionDays;
            Dictionary<string, int>[] savedDays = SaveStored();
            try
            {
                Settings.SetOpinionDuration(t, 10);
                oneDay = SettingsWindow.CellTip(t, Settings, true, SettingsWindow.Duration) ?? "";
                Settings.SetOpinionDuration(t, 20);
                twoDays = SettingsWindow.CellTip(t, Settings, true, SettingsWindow.Duration) ?? "";
                t.VanillaOpinionDays = 1f;
                lines = TipLines(t);
            }
            finally
            {
                t.VanillaOpinionDays = opinionDays;
                RestoreStored(savedDays);
            }
            Check(oneDay.StartsWith("1 day, where the game has 10 days.", StringComparison.Ordinal) && twoDays.StartsWith("2 days, where the game has 10 days.", StringComparison.Ordinal)
                && lines.Length == 4 && lines[3].EndsWith(" for 1 day.", StringComparison.Ordinal),
                "the tooltips say \"1 day\" for one day and \"days\" for more", oneDay + " / " + twoDays + " / " + lines[lines.Length - 1]);

            // The tooltip gives the game's own values, which the thoughts no longer have once the settings change them.
            string[] before = TipLines(t), after;
            float changedEffect, changedDays;
            Dictionary<string, int>[] saved = SaveStored();
            try
            {
                Settings.SetMoodStrength(t, 50);
                Settings.SetMoodDuration(t, 50);
                Settings.SetOpinionStrength(t, 150);
                Settings.SetOpinionDuration(t, 150);
                RomanceThoughts.Apply(Settings);
                changedEffect = moodStage.baseMoodEffect;
                changedDays = opinionDef.durationDays;
                after = TipLines(t);
            }
            finally
            {
                RestoreStored(saved);
                RomanceThoughts.Apply(Settings);
            }
            Check(Mathf.Approximately(changedEffect, VanillaMoodEffect[Rebuffed] / 2f) && Mathf.Approximately(changedDays, VanillaOpinionDays[Rebuffed] * 1.5f)
                && before.Length == 4 && before.SequenceEqual(after) && before[2].Contains(Number(VanillaMoodEffect[Rebuffed]) + " ")
                && before[3].Contains(Number(VanillaOpinionOffset[Rebuffed]) + " "),
                "with other strengths and durations, the tooltip still gives the game's own values",
                "the thoughts at " + changedEffect + " mood and " + changedDays + " days: " + string.Join(" / ", before) + ", then " + string.Join(" / ", after));

            Check(t.MoodDef == moodDef && moodDef.stages[0] == moodStage && opinionDef.stages[0] == opinionStage && opinionStage.labelSocial == labelSocial
                && moodStage.label == moodStageLabel && Mathf.Approximately(t.VanillaOpinionDays, VanillaOpinionDays[Rebuffed])
                && Mathf.Approximately(moodStage.baseMoodEffect, VanillaMoodEffect[Rebuffed]) && Mathf.Approximately(opinionDef.durationDays, VanillaOpinionDays[Rebuffed]),
                "after that, the thoughts are as the game loaded them");
        }

        /// <summary>
        /// The mood and opinion lines of an event's tooltip, for many translated texts and labels, with the rules of each of the
        /// game's languages. They must be what the game makes of them, but without the capitals it adds. The expected text
        /// comes from the game's own steps, not from the mod's way around the capitals. The game fills the text in, then adds
        /// capitals, then applies the language's rules. This leaves the second step out, or, where the text has a closing
        /// brace, does it only for what follows the brace, where the mod can't keep the game from adding them.
        /// </summary>
        private void TipTextChecks()
        {
            string[] formats =
            {
                "In the game, \"{0}\" gives {1} mood for {2}.", "In the game: {0} ({1}, {2})", "{2} — {0} ({1})", "({1}). ({0}) {2}", "{1}! {0}? {0}",
                "Mood\n{0}\n{1}", "Mood: <color=#FF0000>{0}</color> {1}", "{0}'s {1}", "\"{0}\"(은)는 {1}", "{0}(이)가 {1}", "Effet de {0} : {1}",
                "{replace: {0}; \"...\"-\"…\"} / {1}", "Mood: {replace: {0}; \"...\"-\"…\"} / {1}: {0}",
                "{{Mood}}: {0} ({1})", "mood: {0} ({1}}. {0}"
            };
            string[] labels =
            {
                "{0} left me", "turned down", "why? oh: well! so. and", "left me\nwithout a word", "left me\r\nwithout a word", "jilted (badly)", "hans",
                "abandon par {0}", "rejet de élan", "{0}에게 차임", "{0}의 거부", "left} me. for good"
            };
            Type[] workers = typeof(LanguageWorker).Assembly.GetTypes().Where(type => type.IsSubclassOf(typeof(LanguageWorker)) && !type.IsAbstract).ToArray();
            MethodInfo fillIn = typeof(GrammarResolverSimple).GetMethod("TryResolveInner", BindingFlags.NonPublic | BindingFlags.Static);
            FieldInfo workerField = typeof(LoadedLanguage).GetField("workerInt", BindingFlags.NonPublic | BindingFlags.Instance);
            if (fillIn == null || workerField == null)
            {
                Check(false, "the harness can fill in a text as the game does, with any language's rules", "GrammarResolverSimple.TryResolveInner or LoadedLanguage.workerInt is gone");
                return;
            }

            RomanceThought t = RomanceThoughts.Penalties[Rebuffed];
            ThoughtStage moodStage = t.MoodDef.stages[0], opinionStage = t.OpinionDef.stages[0];
            LoadedLanguage language = LanguageDatabase.activeLanguage;
            LanguageWorker ownWorker = language.Worker;
            LoadedLanguage.KeyedReplacement moodTip = language.keyedReplacements["MoreOrLessRebuff_MoodTip"];
            LoadedLanguage.KeyedReplacement opinionTip = language.keyedReplacements["MoreOrLessRebuff_OpinionTip"];
            LoadedLanguage.KeyedReplacement period = language.keyedReplacements["PeriodDays"];
            string moodTipText = moodTip.value, opinionTipText = opinionTip.value, periodText = period.value;
            string moodLabel = moodStage.label, labelSocial = opinionStage.labelSocial;

            // What the game makes of a text without its capitals, or with those after a closing brace alone.
            string Expected(string format, bool capitalsAfterBrace, params object[] args)
            {
                StringBuilder filled = new StringBuilder();
                fillIn.Invoke(null, new object[] { new TaggedString(format), 0, filled, args.Select(_ => (string)null).ToList(), args.ToList(), false });
                string text = filled.ToString();
                int brace = text.IndexOf('}') + 1;
                if (capitalsAfterBrace && brace > 0)
                {
                    text = string.Concat(text.AsSpan(0, brace), GenText.CapitalizeSentences(text.Substring(brace), capitalizeFirstSentence: false));
                }
                return new TaggedString(language.Worker.PostProcessed(text));
            }

            // Each first without a closing brace in the text, then with one.
            int[] texts = new int[2], capitalized = new int[2], wrong = new int[2];
            string[] firstWrong = new string[2];
            try
            {
                // Some of the game's translations shorten "days" with a period, after which a sentence would start.
                period.value = "{0} d.";
                foreach (Type type in workers)
                {
                    workerField.SetValue(language, Activator.CreateInstance(type));
                    string moodDays = "PeriodDays".Translate(Number(VanillaMoodDays[Rebuffed])), opinionDays = "PeriodDays".Translate(Number(VanillaOpinionDays[Rebuffed]));
                    foreach (string format in formats)
                    {
                        moodTip.value = opinionTip.value = format;
                        foreach (string label in labels)
                        {
                            moodStage.label = opinionStage.labelSocial = label;
                            string shown = label.Replace("{0}", "..."), mood = Number(VanillaMoodEffect[Rebuffed]), opinion = Number(VanillaOpinionOffset[Rebuffed]);
                            string Lines(bool capitalsAfterBrace) => t.Description + "\n\n" + Expected(format, capitalsAfterBrace, shown, mood, moodDays) + "\n"
                                + Expected(format, capitalsAfterBrace, shown, opinion, opinionDays);
                            string plain = Lines(false), expected = Lines(true), tip = SettingsWindow.EventTip(t);
                            string game = new TaggedString(format).Formatted(shown, mood, moodDays);
                            int kind = Expected(format, false, shown, mood, moodDays).Contains('}') ? 1 : 0;
                            texts[kind]++;
                            capitalized[kind] += (kind == 0 ? game != Expected(format, false, shown, mood, moodDays) : plain != expected) ? 1 : 0;
                            if (tip != expected)
                            {
                                wrong[kind]++;
                                firstWrong[kind] = firstWrong[kind] ?? type.Name + ", \"" + format + "\" with \"" + label + "\": " + tip + " | expected: " + expected;
                            }
                        }
                    }
                }
            }
            finally
            {
                workerField.SetValue(language, ownWorker);
                period.value = periodText;
                moodTip.value = moodTipText;
                opinionTip.value = opinionTipText;
                moodStage.label = moodLabel;
                opinionStage.labelSocial = labelSocial;
            }
            string Counts(int kind) => wrong[kind] + " of " + texts[kind] + " wrong, with " + workers.Length + " languages' rules, and capitals to tell apart in " + capitalized[kind]
                + (firstWrong[kind] == null ? "" : "; first, " + firstWrong[kind]);
            Check(workers.Contains(typeof(LanguageWorker_Korean)) && workers.Contains(typeof(LanguageWorker_French)) && capitalized[0] > 0 && wrong[0] == 0,
                "with every language's rules, the tooltip gives a translated text and label as the game does, without the capitals it adds", Counts(0));
            Check(capitalized[1] > 0 && wrong[1] == 0, "after a closing brace in the text itself, the tooltip has the game's capitals again, and nothing else changes", Counts(1));
        }

        private static string Number(float value) => value.ToString(CultureInfo.InvariantCulture);

        // The event's tooltip, line by line, or the exception it threw.
        private static string[] TipLines(RomanceThought t)
        {
            try
            {
                return SettingsWindow.EventTip(t).Split('\n');
            }
            catch (Exception e)
            {
                return new[] { "threw " + e.GetType().Name + ": " + e.Message };
            }
        }

        // A preset keeps its values when the game's own limits change, as a later version or another mod might change them.
        // Only the values the mod recorded are changed here, each put back right after. Then the setters' out-of-range values.
        private void PresetStorageChecks()
        {
            RomanceThought t = RomanceThoughts.Penalties[BrokeUp];
            int vanillaMood = t.VanillaMoodLimit, vanillaOpinion = t.VanillaOpinionLimit;
            int newMood = vanillaMood + 2, newOpinion = vanillaOpinion + 2;

            // { preset, its mood and opinion limits for BrokeUp once the game's own change }
            (MoreOrLessRebuffSettings.Preset preset, int mood, int opinion)[] expected =
            {
                (MoreOrLessRebuffSettings.Preset.Vanilla, newMood, newOpinion),
                (MoreOrLessRebuffSettings.Preset.LessRebuff, 1, newOpinion),
                (MoreOrLessRebuffSettings.Preset.LessRebuffOpinion, 1, 1)
            };
            foreach ((MoreOrLessRebuffSettings.Preset preset, int mood, int opinion) in expected)
            {
                Settings.ApplyPreset(preset);
                int gotMood, gotOpinion;
                try
                {
                    t.VanillaMoodLimit = newMood;
                    t.VanillaOpinionLimit = newOpinion;
                    gotMood = Settings.MoodLimit(BrokeUp);
                    gotOpinion = Settings.OpinionLimit(BrokeUp);
                }
                finally
                {
                    t.VanillaMoodLimit = vanillaMood;
                    t.VanillaOpinionLimit = vanillaOpinion;
                }
                Check(gotMood == mood && gotOpinion == opinion,
                    preset + " preset: when the game's own BrokeUp limits change from " + vanillaMood + " and " + vanillaOpinion + " to " + newMood + " and " + newOpinion + ", its limits are " + mood + " and " + opinion,
                    "got " + gotMood + " and " + gotOpinion);
            }

            // Also a mood 1 picked while the game's own limit was 1 too.
            int moodAfter;
            try
            {
                t.VanillaMoodLimit = 1;
                Settings.ApplyPreset(MoreOrLessRebuffSettings.Preset.LessRebuff);
                t.VanillaMoodLimit = newMood;
                moodAfter = Settings.MoodLimit(BrokeUp);
            }
            finally
            {
                t.VanillaMoodLimit = vanillaMood;
            }
            Check(moodAfter == 1, "Less Rebuff preset: a mood limit of 1 picked while the game's own was also 1 stays 1 when the game's own changes", "got " + moodAfter);

            // Set to the game's own value one at a time, as with the page's buttons, both limits follow the game too.
            int moodFollows, opinionFollows;
            Settings.SetMoodLimit(BrokeUp, vanillaMood);
            Settings.SetOpinionLimit(BrokeUp, vanillaOpinion);
            try
            {
                t.VanillaMoodLimit = newMood;
                t.VanillaOpinionLimit = newOpinion;
                moodFollows = Settings.MoodLimit(BrokeUp);
                opinionFollows = Settings.OpinionLimit(BrokeUp);
            }
            finally
            {
                t.VanillaMoodLimit = vanillaMood;
                t.VanillaOpinionLimit = vanillaOpinion;
            }
            Check(moodFollows == newMood && opinionFollows == newOpinion, "a mood and an opinion limit set to the game's own value follow the game when that changes",
                "got " + moodFollows + " and " + opinionFollows + ", not " + newMood + " and " + newOpinion);

            // The settings file keeps the preset's 1s, and they load back as 1s.
            MoreOrLessRebuffMod mod = LoadedModManager.GetMod<MoreOrLessRebuffMod>();
            Settings.ApplyPreset(MoreOrLessRebuffSettings.Preset.LessRebuffOpinion);
            mod.WriteSettings();
            string xml = File.ReadAllText(SettingsPath());
            string[] alreadyOne = Enumerable.Range(0, RomanceThoughts.Penalties.Count).Where(i => VanillaOpinion[i] == 1).Select(i => RomanceThoughts.Penalties[i].key).ToArray();
            Check(alreadyOne.All(k => xml.Contains("<opinion_" + k + ">1</opinion_" + k + ">")),
                "Less Rebuff + opinion saves 1, not vanilla, for " + string.Join(", ", alreadyOne) + ", whose limit in the game is also 1", xml);
            MoreOrLessRebuffSettings loaded = LoadedModManager.ReadModSettings<MoreOrLessRebuffSettings>(mod.Content.FolderName, mod.GetType().Name);
            int loadedOpinion;
            try
            {
                t.VanillaOpinionLimit = newOpinion;
                loadedOpinion = loaded.OpinionLimit(BrokeUp);
            }
            finally
            {
                t.VanillaOpinionLimit = vanillaOpinion;
            }
            Check(loadedOpinion == 1, "loaded back, those 1s stay 1 when the game's own limit changes", "got " + loadedOpinion);

            // The setters store what loading the settings would: 0 is kept (off), -1 (Vanilla) follows the game, and any
            // other negative value gives the default: mood 1, opinion as in the game.
            Settings.ApplyPreset(MoreOrLessRebuffSettings.Preset.LessRebuff);
            Settings.SetMoodLimit(Rebuffed, 0);
            int zero = Settings.MoodLimit(Rebuffed);
            Settings.SetOpinionLimit(Rebuffed, 0);
            int opinionZero = Settings.OpinionLimit(Rebuffed);
            Settings.SetMoodLimit(Rebuffed, -5);
            int minusFive = Settings.MoodLimit(Rebuffed);
            Settings.SetOpinionLimit(Rebuffed, -5);
            int opinionMinusFive = Settings.OpinionLimit(Rebuffed);
            Settings.SetMoodLimit(Rebuffed, MoreOrLessRebuffSettings.Vanilla);
            int followsGame = Settings.MoodLimit(Rebuffed);
            Check(zero == 0 && opinionZero == 0 && minusFive == 1 && opinionMinusFive == VanillaOpinion[Rebuffed] && followsGame == VanillaMood[Rebuffed],
                "setting a limit of 0 stores 0, -1 follows the game, and -5 gives the default (mood 1, opinion as in the game), as loading the settings would",
                "mood 0 -> " + zero + ", opinion 0 -> " + opinionZero + ", mood -5 -> " + minusFive + ", opinion -5 -> " + opinionMinusFive + ", mood -1 -> " + followsGame);
            Settings.ApplyPreset(MoreOrLessRebuffSettings.Preset.LessRebuff);
            Check(t.VanillaMoodLimit == VanillaMood[BrokeUp] && t.VanillaOpinionLimit == VanillaOpinion[BrokeUp], "after that, the recorded game limits are as the game loaded them");
        }

        // A limit of 0 stops new penalties, but those colonists have stay until they wear off or the colonist gets the same
        // penalty again. The game reads a mood penalty's strength, and every penalty's duration, from the thought each
        // time, so those settings still change them, and the page keeps their buttons, with a tooltip that says so. An
        // opinion penalty keeps the strength it started with, so with its limit at 0 its strength changes nothing, and the
        // page makes its buttons inactive. The settings go back as they were after.
        // A thought's first stage may be null, as the game allows: the strength's tooltip then has no value to give, but
        // with the penalty off it must still say what the strength does. The stages go back after.
        private void OffValueChecks()
        {
            RomanceThought t = RomanceThoughts.Penalties[Rebuffed];
            ThoughtDef mood = t.MoodDef, opinion = t.OpinionDef;
            ThoughtStage moodStage = mood.stages[0], opinionStage = opinion.stages[0];
            Dictionary<string, int>[] saved = SaveStored();
            try
            {
                RestoreStored(NoneStored());
                RomanceThoughts.Apply(Settings);
                ClearAll();
                Gain(mood, b);
                Gain(opinion, b);
                Thought_Memory moodMemory = Memories(a, mood).FirstOrDefault();
                Thought_MemorySocial opinionMemory = Memories(a, opinion).FirstOrDefault() as Thought_MemorySocial;
                float effect = MoodOffsetOf(a, mood);
                if (!Check(moodMemory != null && opinionMemory != null && effect < 0f, "with the defaults, a rebuffed colonist has both of its penalties"))
                {
                    return;
                }
                float offset = opinionMemory.opinionOffset;
                int moodTicks = moodMemory.DurationTicks, opinionTicks = opinionMemory.DurationTicks;
                Settings.SetMoodLimit(t, 0);
                Settings.SetOpinionLimit(t, 0);
                Settings.SetMoodStrength(t, 50);
                Settings.SetMoodDuration(t, 50);
                Settings.SetOpinionStrength(t, 50);
                Settings.SetOpinionDuration(t, 50);
                RomanceThoughts.Apply(Settings);
                bool kept = Memories(a, mood).Count == 1 && Memories(a, opinion).Count == 1;
                float effectNow = MoodOffsetOf(a, mood);
                Check(kept && Mathf.Approximately(effectNow, effect / 2f) && Math.Abs(moodMemory.DurationTicks - moodTicks / 2) <= 1
                    && Math.Abs(opinionMemory.DurationTicks - opinionTicks / 2) <= 1 && Mathf.Approximately(opinionMemory.opinionOffset, offset),
                    "with both limits of Rebuffed at 0, the penalties a colonist already has stay; its mood strength and both durations of 50% still halve them, while its opinion strength leaves theirs",
                    "kept " + kept + ", mood " + effectNow + " (was " + effect + "), " + moodMemory.DurationTicks + " ticks (was " + moodTicks + "), opinion "
                        + opinionMemory.opinionOffset + " (was " + offset + "), " + opinionMemory.DurationTicks + " ticks (was " + opinionTicks + ")");

                (bool opinion, int column)[] values = { (false, SettingsWindow.Strength), (false, SettingsWindow.Duration), (true, SettingsWindow.Strength), (true, SettingsWindow.Duration) };
                bool[] applies = values.Select(v => SettingsWindow.ValueApplies(t, Settings, v.opinion, v.column)).ToArray();
                Check(applies.SequenceEqual(new[] { true, true, false, true }),
                    "with both limits at 0, the page keeps the buttons of the mood strength and both durations, which still apply to the penalties colonists have, and makes the opinion strength's inactive",
                    "mood strength, mood duration, opinion strength, opinion duration: " + string.Join(", ", applies));
                string existing = "MoreOrLessRebuff_OffExisting".Translate().Resolve(), nothing = "MoreOrLessRebuff_OffNothing".Translate().Resolve();
                string[] tips = values.Select(v => SettingsWindow.CellTip(t, Settings, v.opinion, v.column) ?? "").ToArray();
                Check(tips[0].Contains(existing) && tips[1].Contains(existing) && !tips[2].Contains(existing) && tips[2].Contains(nothing) && tips[3].Contains(existing),
                    "their tooltips say which apply only to the penalties colonists already have, and which does nothing", string.Join(" | ", tips));
                Settings.SetMoodLimit(t, 1);
                Settings.SetOpinionLimit(t, 1);
                tips = values.Select(v => SettingsWindow.CellTip(t, Settings, v.opinion, v.column) ?? "").ToArray();
                Check(tips.All(tip => !tip.Contains(existing) && !tip.Contains(nothing)), "with the limits above 0, they don't", string.Join(" | ", tips));

                ClearAll();
                mood.stages[0] = null;
                opinion.stages[0] = null;
                string[] nullTips = new[] { false, true }.Select(side => SettingsWindow.CellTip(t, Settings, side, SettingsWindow.Strength)).ToArray();
                Check(nullTips.All(tip => tip == null), "with a null first stage, and the limits above 0, the strengths have no tooltip",
                    string.Join(" | ", nullTips.Select(tip => tip ?? "none")));
                Settings.SetMoodLimit(t, 0);
                Settings.SetOpinionLimit(t, 0);
                nullTips = new[] { false, true }.Select(side => SettingsWindow.CellTip(t, Settings, side, SettingsWindow.Strength)).ToArray();
                Check(nullTips[0] == existing && nullTips[1] == nothing,
                    "with a null first stage, and both limits at 0, the strengths' tooltips still say that the mood strength applies only to the penalties colonists already have, and the opinion strength does nothing",
                    string.Join(" | ", nullTips.Select(tip => tip ?? "none")));
            }
            finally
            {
                mood.stages[0] = moodStage;
                opinion.stages[0] = opinionStage;
                ClearAll();
                RestoreStored(saved);
                RomanceThoughts.Apply(Settings);
            }
        }

        // At 100%, a strength or duration must be the game's own value, exactly. Another mod's value may have more decimals
        // than the game's, and float arithmetic doesn't give every such value back: 0.041 times 100, then divided by 100, is
        // a little less, which makes a duration of 0.041 days a tick shorter. First every value with up to three decimals,
        // from -100 to 100, as the game reads it from a def; then the mood thought of Rebuffed, with 0.041 days recorded as
        // the game's own duration. The settings and the duration go back after.
        private void ExactDefaultChecks()
        {
            int count = 0;
            List<string> changed = new List<string>();
            for (int n = -100000; n <= 100000; n++, count++)
            {
                string text = (n / 1000m).ToString(CultureInfo.InvariantCulture);
                float value = float.Parse(text, CultureInfo.InvariantCulture), scaled = RomanceThoughts.Scaled(value, MoreOrLessRebuffSettings.DefaultPercent);
                if (BitConverter.SingleToInt32Bits(scaled) != BitConverter.SingleToInt32Bits(value))
                {
                    changed.Add(text + " gives " + scaled.ToString("R", CultureInfo.InvariantCulture));
                }
            }
            Check(changed.Count == 0, "at 100%, each of the " + count + " values with up to three decimals from -100 to 100 is exactly the game's own",
                changed.Count + " are not, as " + string.Join(", ", changed.Take(5)));

            RomanceThought t = RomanceThoughts.Penalties[Rebuffed];
            float game = t.VanillaMoodDays;
            Dictionary<string, int>[] saved = SaveStored();
            try
            {
                RestoreStored(NoneStored());
                t.VanillaMoodDays = 0.041f;
                RomanceThoughts.Apply(Settings);
                float days = t.MoodDef.durationDays;
                Check(BitConverter.SingleToInt32Bits(days) == BitConverter.SingleToInt32Bits(0.041f) && t.MoodDef.DurationTicks == 2460,
                    "with 0.041 days recorded as the game's own duration of a thought, at 100% the thought lasts exactly that, 2460 ticks",
                    days.ToString("R", CultureInfo.InvariantCulture) + " days, " + t.MoodDef.DurationTicks + " ticks");
            }
            finally
            {
                t.VanillaMoodDays = game;
                RestoreStored(saved);
                RomanceThoughts.Apply(Settings);
            }
        }

        // Another mod can change a thought's stages after startup, as by putting a new one before the others. Each stage's
        // strength is a percentage of the value it had when the mod first saw it: the others keep theirs, and the new one
        // is scaled from its own, once, however often the settings are applied. The stage and settings go back after.
        private void StageChangeChecks()
        {
            RomanceThought t = RomanceThoughts.Penalties[Rebuffed];
            ThoughtDef mood = t.MoodDef;
            ThoughtStage added = new ThoughtStage { label = "rebuffed hard (test)", baseMoodEffect = -30f };
            Dictionary<string, int>[] saved = SaveStored();
            try
            {
                ClearAll();
                mood.stages.Insert(0, added);
                Settings.SetMoodStrength(t, 50);
                RomanceThoughts.Apply(Settings);
                RomanceThoughts.Apply(Settings);
                float[] half = mood.stages.Select(s => s.baseMoodEffect).ToArray();
                mood.stages.Remove(added);
                Settings.SetMoodStrength(t, MoreOrLessRebuffSettings.DefaultPercent);
                RomanceThoughts.Apply(Settings);
                float[] full = mood.stages.Select(s => s.baseMoodEffect).ToArray();
                float own = VanillaMoodEffect[Rebuffed];
                Check(half.Length == 2 && Mathf.Approximately(half[0], -15f) && Mathf.Approximately(half[1], own / 2f) && full.Length == 1 && Mathf.Approximately(full[0], own),
                    "with a stage another mod put first after startup, a strength of 50% halves each stage's own value, once however often it is applied, and 100% then gives the game's own back",
                    "at 50% [" + string.Join(", ", half) + "], expected [-15, " + own / 2f + "]; at 100% [" + string.Join(", ", full) + "], expected [" + own + "]");
            }
            finally
            {
                mood.stages.Remove(added);
                RestoreStored(saved);
                RomanceThoughts.Apply(Settings);
            }
        }

        // A limit the player sets, with a preset or a button, stays as set, also when it is the event's default then: an
        // add-on's update, or a later version of this mod, can change the default, which must not change the player's
        // choice. A limit the player never set follows the default, whatever it becomes. The defaults change here as such
        // an update would change them, through the mod's InternalsVisibleTo; they and the settings are put back after.
        private void ExplicitChoiceChecks()
        {
            RomanceThought had = RomanceThoughts.Penalties[HadToRebuff], divorced = RomanceThoughts.Penalties[Divorced], cheated = RomanceThoughts.Penalties[CheatedOn];
            (RomanceThought t, int mood, int opinion)[] defaults = new[] { had, divorced, cheated }.Select(t => (t, t.DefaultMoodLimit, t.DefaultOpinionLimit)).ToArray();
            Dictionary<string, int>[] saved = SaveStored();
            MoreOrLessRebuffMod mod = LoadedModManager.GetMod<MoreOrLessRebuffMod>();
            try
            {
                // The Vanilla preset on HadToRebuff, whose opinion default is the game's own limit (-1), as the preset's.
                RestoreStored(NoneStored());
                Settings.ApplyPreset(MoreOrLessRebuffSettings.Preset.Vanilla);
                had.DefaultMoodLimit = 3;
                had.DefaultOpinionLimit = 3;
                int vanillaMood = Settings.MoodLimit(had), vanillaOpinion = Settings.OpinionLimit(had);
                MoreOrLessRebuffSettings.Preset? vanillaCurrent = Settings.CurrentPreset();
                Check(vanillaMood == VanillaMood[HadToRebuff] && vanillaOpinion == VanillaOpinion[HadToRebuff] && vanillaCurrent == MoreOrLessRebuffSettings.Preset.Vanilla,
                    "the Vanilla preset's limits stay the game's own when the event's defaults change, also one that was the default, and the preset stays current",
                    "mood " + vanillaMood + ", opinion " + vanillaOpinion + ", current preset " + (vanillaCurrent?.ToString() ?? "none"));
                had.DefaultMoodLimit = defaults[0].mood;
                had.DefaultOpinionLimit = defaults[0].opinion;

                // The Less Rebuff preset gives HadToRebuff a mood limit of 1, its default; saved, and loaded back, it stays 1.
                RestoreStored(NoneStored());
                Settings.ApplyPreset(MoreOrLessRebuffSettings.Preset.LessRebuff);
                mod.WriteSettings();
                string xml = File.ReadAllText(SettingsPath());
                had.DefaultMoodLimit = 3;
                int lessRebuffMood = Settings.MoodLimit(had);
                MoreOrLessRebuffSettings.Preset? lessRebuffCurrent = Settings.CurrentPreset();
                int loadedMood = LoadedModManager.ReadModSettings<MoreOrLessRebuffSettings>(mod.Content.FolderName, mod.GetType().Name).MoodLimit(had);
                Check(lessRebuffMood == 1 && loadedMood == 1 && lessRebuffCurrent == MoreOrLessRebuffSettings.Preset.LessRebuff
                    && xml.Contains("<mood_HadToRebuff>1</mood_HadToRebuff>") && xml.Contains("<opinion_HadToRebuff>-1</opinion_HadToRebuff>"),
                    "the Less Rebuff preset saves every limit it sets, also those equal to the event's default, which then stay when the default changes",
                    "mood " + lessRebuffMood + ", loaded back " + loadedMood + ", current preset " + (lessRebuffCurrent?.ToString() ?? "none") + "; file:\n" + xml);
                had.DefaultMoodLimit = defaults[0].mood;

                // With the buttons: the mood limit of Divorced set to 1, its default, and that of CheatedOn never set.
                RestoreStored(NoneStored());
                Settings.SetMoodLimit(divorced, 1);
                divorced.DefaultMoodLimit = 3;
                cheated.DefaultMoodLimit = 3;
                int set = Settings.MoodLimit(divorced), unset = Settings.MoodLimit(cheated);
                Settings.SetMoodLimit(divorced, -5);
                int reset = Settings.MoodLimit(divorced);
                Check(set == 1 && unset == 3 && reset == 3,
                    "a limit set to the event's default stays when the default changes, while one never set, or set to a negative value other than -1, follows the new default",
                    "set " + set + ", never set " + unset + ", set to -5 " + reset);
            }
            finally
            {
                foreach ((RomanceThought t, int mood, int opinion) in defaults)
                {
                    t.DefaultMoodLimit = mood;
                    t.DefaultOpinionLimit = opinion;
                }
                RestoreStored(saved);
                RomanceThoughts.Apply(Settings);
            }
        }

        // The settings page's [-] and [+] buttons: 0 (off) to 10, or to the game's own limit if that is higher, and also
        // a negative game limit (no limit), which only another mod would set, above the highest.
        private void LimitStepChecks()
        {
            // { the game's own limit, the event's default (-1: the game's), the limit now, [-] gives, [+] gives }. A direction
            // of 0, which the page never gives, as another mod might, leaves the limit.
            int[][] cases =
            {
                new[] { 5, -1, 0, 0, 1 }, new[] { 5, -1, 1, 0, 2 }, new[] { 5, -1, 5, 4, 6 }, new[] { 5, -1, 10, 9, 10 },
                new[] { 12, -1, 10, 9, 11 }, new[] { 12, -1, 12, 11, 12 },
                new[] { -1, -1, -1, 10, -1 }, new[] { -1, -1, 10, 9, -1 }, new[] { -1, -1, 1, 0, 2 }, new[] { -1, -1, 0, 0, 1 },
                new[] { 0, -1, 0, 0, 1 }, new[] { 0, -1, 1, 0, 2 }, new[] { 0, -1, 10, 9, 10 },
                // An event whose own default is higher than 10 and the game's limit: the buttons reach it too.
                new[] { 6, 12, 12, 11, 12 }, new[] { 6, 12, 11, 10, 12 }, new[] { 6, 12, 10, 9, 11 }, new[] { 6, 1, 10, 9, 10 },
                new[] { -1, 12, 12, 11, -1 }, new[] { -1, 12, -1, 12, -1 }
            };
            string wrong = string.Join("; ", cases
                .Where(x => MoreOrLessRebuffSettings.StepLimit(x[2], x[0], x[1], -1) != x[3] || MoreOrLessRebuffSettings.StepLimit(x[2], x[0], x[1], 1) != x[4]
                    || MoreOrLessRebuffSettings.StepLimit(x[2], x[0], x[1], 0) != x[2])
                .Select(x => "game " + x[0] + ", default " + x[1] + ", limit " + x[2] + ": [-] " + MoreOrLessRebuffSettings.StepLimit(x[2], x[0], x[1], -1) + ", [+] "
                    + MoreOrLessRebuffSettings.StepLimit(x[2], x[0], x[1], 1) + ", 0 " + MoreOrLessRebuffSettings.StepLimit(x[2], x[0], x[1], 0)));
            Check(wrong.Length == 0, "the [-] and [+] buttons give the expected limit in " + cases.Length + " cases, and a step of 0 leaves it", wrong);

            // { the game's own limit, the event's default }
            foreach ((int vanilla, int fallback) in new[] { (5, -1), (12, -1), (0, -1), (-1, -1), (5, 1), (6, 12), (-1, 12) })
            {
                int start = fallback < 0 ? vanilla : fallback;
                HashSet<int> offered = Reachable(start, vanilla, fallback);
                int highest = Math.Max(MoreOrLessRebuffSettings.Highest, Math.Max(vanilla, fallback));
                HashSet<int> expected = new HashSet<int>(Enumerable.Range(0, highest + 1)) { vanilla };
                int[] stuck = offered.Where(v => !Reachable(v, vanilla, fallback).Contains(vanilla) || !Reachable(v, vanilla, fallback).Contains(start)).OrderBy(v => v).ToArray();
                Check(offered.SetEquals(expected) && stuck.Length == 0,
                    "with the game's own limit at " + vanilla + (fallback < 0 ? "" : " and the event's default at " + fallback) + ", the buttons offer 0 to " + highest
                        + (vanilla < 0 ? " and no limit" : "") + ", and every one leads back to " + (fallback < 0 ? "the game's" : "both"),
                    "offered " + string.Join(" ", offered.OrderBy(v => v)) + (stuck.Length > 0 ? "; no way back from " + string.Join(" ", stuck) : ""));
            }

            Check(SettingsWindow.LimitText(-1) == NoLimitKey.Translate().ToString() && SettingsWindow.LimitText(0) == OffKey.Translate().ToString() && SettingsWindow.LimitText(3) == "3",
                "the page shows a negative limit as \"" + SettingsWindow.LimitText(-1) + "\" and 0 as \"" + SettingsWindow.LimitText(0) + "\"");

            // The tooltip shows them the same way, though they follow a colon, after which the game starts a sentence.
            RomanceThought t = RomanceThoughts.Penalties[Rebuffed];
            int own = t.VanillaMoodLimit;
            LoadedLanguage language = LanguageDatabase.activeLanguage;
            LoadedLanguage.KeyedReplacement limitTip = language.keyedReplacements["MoreOrLessRebuff_LimitTip"];
            string limitFormat = limitTip.value;
            int? forms = language.info.totalNumCaseCount;
            string offTip, noLimitTip, counted;
            try
            {
                t.VanillaMoodLimit = 0;
                offTip = SettingsWindow.CellTip(t, Settings, false, SettingsWindow.Limit) ?? "";
                t.VanillaMoodLimit = -1;
                noLimitTip = SettingsWindow.CellTip(t, Settings, false, SettingsWindow.Limit) ?? "";
                // Give the game's number function three word forms, as a language with two plurals would.
                language.info.totalNumCaseCount = 3;
                limitTip.value = "Limit: {0_numCase ? one : few : many}.";
                t.VanillaMoodLimit = 5;
                counted = SettingsWindow.CellTip(t, Settings, false, SettingsWindow.Limit);
            }
            finally
            {
                t.VanillaMoodLimit = own;
                limitTip.value = limitFormat;
                language.info.totalNumCaseCount = forms;
            }
            Check(offTip == "In the game: off." && noLimitTip.StartsWith("In the game: no limit.\n", StringComparison.Ordinal),
                "a limit's tooltip gives a game limit of 0 as \"off\" and a negative one as \"no limit\", as the page does", offTip + " / " + noLimitTip);
            Check(counted == "Limit: 5 many.", "the game's number function can read a numeric limit and choose its word form", counted);
            PercentChecks();
        }

        // The page has the game format a percentage, as it does every other text with a value in it, so a translation can do
        // with it what the game allows. The page keeps the texts it made: they must change with the format, and with the
        // language, whose worker changes them last, also when both languages have the same format.
        private void PercentChecks()
        {
            LoadedLanguage language = LanguageDatabase.activeLanguage;
            LoadedLanguage.KeyedReplacement percent = language.keyedReplacements["MoreOrLessRebuff_Percent"];
            FieldInfo workerField = typeof(LoadedLanguage).GetField("workerInt", BindingFlags.NonPublic | BindingFlags.Instance);
            string format = percent.value;
            LanguageWorker worker = language.Worker;
            string Shown() => SettingsWindow.PercentText(50) + ", " + SettingsWindow.PercentText(100);
            string before = Shown(), signFirst, replaced, otherWorker;
            try
            {
                percent.value = "% {0}";
                signFirst = Shown();
                percent.value = "{replace: {0}; \"50\"-\"half\"}";
                replaced = Shown();
                percent.value = format;
                workerField.SetValue(language, new SpacedPercentWorker());
                otherWorker = Shown();
            }
            finally
            {
                percent.value = format;
                workerField.SetValue(language, worker);
            }
            string after = Shown();
            Check(signFirst == "% 50, % 100" && replaced == "half, 100",
                "the game formats the percentages, so a translation can put the sign first or use one of the game's functions", signFirst + " / " + replaced);
            Check(before == "50%, 100%" && otherWorker == "50 %, 100 %" && after == before,
                "the percentages follow a change of language, also to one with the same format", before + " / " + otherWorker + " / " + after);
        }

        // A language that puts a space before every percent sign, whatever the format.
        private sealed class SpacedPercentWorker : LanguageWorker
        {
            public override string PostProcessed(string str) => base.PostProcessed(str).Replace("%", " %");
        }

        // A negative mood limit, which another mod can give the game's thought and the page shows as "no limit",
        // removes the game's cap on how many of it a colonist has. But the game still merges a new memory of an
        // ordinary mood thought, as each of the game's six is, into the one about the same person, or with the same
        // label, as one about someone else with the same name has, and renews that one instead. The limit's tooltip says so, or that the colonist keeps only one in all where the label doesn't name
        // the person, and says neither for an opinion limit or a social mood thought, which never merges. With two
        // stages, as another mod's thought can have, the game keeps one of each stage where they don't stack, and
        // merges memories from different people only where their labels match; the tooltip says as many, or where its
        // labels make that no simple count, the rule, by which the oldest of those that match is renewed. As the
        // tooltip's texts are found by their translation, the English ones are checked for what they say. Everything is
        // put back.
        private void NoLimitChecks()
        {
            RomanceThought t = RomanceThoughts.Penalties[Rebuffed];
            ThoughtDef mood = t.MoodDef;
            int own = mood.stackLimit, vanillaMood = t.VanillaMoodLimit, vanillaOpinion = t.VanillaOpinionLimit;
            string label = mood.stages[0].label;
            Type thoughtClass = mood.thoughtClass;
            List<ThoughtStage> stages = mood.stages;
            bool stagesStack = mood.stagesStack;
            Name dName = d.Name;
            string Tip(bool opinion) => SettingsWindow.CellTip(t, Settings, opinion, SettingsWindow.Limit) ?? "";
            try
            {
                mood.stackLimit = -1;
                ClearAll();
                Gain(mood, b, c, d);
                List<Thought_Memory> first = Memories(a, mood);
                foreach (Thought_Memory memory in first)
                {
                    memory.age = 1000;
                }
                Gain(mood, b, c, d);
                List<Thought_Memory> left = Memories(a, mood);
                Check(first.Count == 3 && left.Count == 3 && left.Select(m => m.otherPawn).Distinct().Count() == 3 && left.All(m => m.age == 0),
                    "with the game's own mood limit at -1, as another mod can set it, rebuffs by three people, twice each, leave one about each person, which the second renewed",
                    Describe(left) + "; ages " + string.Join(", ", left.Select(m => m.age)));

                // A rebuff by someone who goes by the name of another the colonist has one about renews that one, whose
                // label matches, and leaves the rest alone.
                try
                {
                    NameTriple name = (NameTriple)dName;
                    d.Name = new NameTriple(name.First, b.LabelShort, name.Last);
                    ClearAll();
                    Gain(mood, b, c);
                    foreach (Thought_Memory memory in Memories(a, mood))
                    {
                        memory.age = 600;
                    }
                    Gain(mood, d);
                }
                finally
                {
                    d.Name = dName;
                }
                List<Thought_Memory> shared = Memories(a, mood);
                Check(shared.Count == 2 && shared.Any(m => m.otherPawn == b && m.age == 0) && shared.Any(m => m.otherPawn == c && m.age == 600),
                    "with no limit, a rebuff by someone who goes by the name of another the colonist has one about renews that one, whose label matches, and leaves the other alone",
                    Describe(shared) + "; ages " + string.Join(", ", shared.Select(m => m.age)));

                t.VanillaMoodLimit = -1;
                t.VanillaOpinionLimit = -1;
                string perPerson = Tip(false), opinionTip = Tip(true);
                mood.stages[0].label = "rebuffed";
                string one = Tip(false);
                mood.stages[0].label = label;
                mood.thoughtClass = typeof(Thought_MemorySocial);
                string social = Tip(false);
                string perPersonText = "MoreOrLessRebuff_NoLimitPerPerson_Desc".Translate(), oneText = "MoreOrLessRebuff_NoLimitOne_Desc".Translate();
                bool Says(string tip, string text) => tip.Contains(text, StringComparison.Ordinal);
                Check(Says(perPerson, perPersonText) && !Says(perPerson, oneText) && Says(one, oneText) && !Says(one, perPersonText)
                    && !Says(opinionTip, perPersonText) && !Says(opinionTip, oneText) && !Says(social, perPersonText) && !Says(social, oneText),
                    "the tooltip of a mood limit that is \"no limit\" in the game says that colonists still keep one about each person, or one in all where the label doesn't name the person, and an opinion limit's or a social mood thought's doesn't",
                    "mood: " + perPerson + " | without the person in the label: " + one + " | opinion: " + opinionTip + " | social: " + social);

                // Each setup gains the penalty from b, c and d, at each of the two stages, twice: how many the game keeps,
                // and which of the three texts the tooltip has, and whether it adds the one for each stage. In some, d
                // goes by c's name meanwhile, so their memories group where their labels match. A setup with another
                // placeholder, which the game would resolve by its own grammar, checks the tooltip alone.
                mood.thoughtClass = thoughtClass;
                ThoughtStage model = stages[0];
                ThoughtStage Stage(string text) => new ThoughtStage { label = text, description = model.description, baseMoodEffect = model.baseMoodEffect };
                const string PerPerson = "MoreOrLessRebuff_NoLimitPerPerson_Desc", One = "MoreOrLessRebuff_NoLimitOne_Desc", ByLabel = "MoreOrLessRebuff_NoLimitByLabel_Desc";
                string[] texts = { PerPerson, One, ByLabel };
                string perStageText = "MoreOrLessRebuff_NoLimitPerStage_Desc".Translate();
                (string what, string firstLabel, string secondLabel, bool stack, bool sameName, int kept, string text, bool perStage)[] setups =
                {
                    ("labels that name the person, stages that don't stack", "rebuffed by {0}", "rebuffed hard by {0}", false, false, 6, PerPerson, true),
                    ("labels that name the person, stages that don't stack, two people with the same name", "rebuffed by {0}", "rebuffed hard by {0}", false, true, 4, PerPerson, true),
                    ("labels that name the person, stages that stack", "rebuffed by {0}", "rebuffed hard by {0}", true, false, 3, PerPerson, false),
                    ("one label that names the person, stages that stack", "rebuffed by {0}", "rebuffed by {0}", true, false, 3, PerPerson, false),
                    ("one label that names the person, stages that stack, two people with the same name", "rebuffed by {0}", "rebuffed by {0}", true, true, 2, PerPerson, false),
                    ("labels of their own that don't name the person, stages that don't stack", "rebuffed", "rebuffed hard", false, false, 2, One, true),
                    ("labels of their own that don't name the person, stages that stack", "rebuffed", "rebuffed hard", true, false, 2, ByLabel, false),
                    ("one label that doesn't name the person, stages that stack", "rebuffed", "rebuffed", true, false, 1, One, false),
                    ("a label that names the person and one that doesn't, stages that don't stack", "rebuffed by {0}", "rebuffed hard", false, false, 4, ByLabel, true),
                    ("a label that names the person and one that doesn't, stages that stack", "rebuffed by {0}", "rebuffed hard", true, false, 3, ByLabel, false),
                    ("labels with another placeholder, stages that stack", "rebuffed by {0_labelShort}", "rebuffed hard by {0_labelShort}", true, false, -1, ByLabel, false)
                };
                List<string> wrong = new List<string>();
                foreach ((string what, string firstLabel, string secondLabel, bool stack, bool sameName, int kept, string text, bool perStage) in setups)
                {
                    mood.stages = new List<ThoughtStage> { Stage(firstLabel), Stage(secondLabel) };
                    mood.stagesStack = stack;
                    ClearAll();
                    try
                    {
                        if (sameName)
                        {
                            NameTriple name = (NameTriple)dName;
                            d.Name = new NameTriple(name.First, PawnNick(2), name.Last);
                        }
                        for (int round = 0; kept >= 0 && round < 2; round++)
                        {
                            foreach (Pawn other in new[] { b, c, d })
                            {
                                for (int stage = 0; stage < 2; stage++)
                                {
                                    a.needs.mood.thoughts.memories.TryGainMemory(ThoughtMaker.MakeThought(mood, stage), other);
                                }
                            }
                        }
                    }
                    finally
                    {
                        d.Name = dName;
                    }
                    List<Thought_Memory> keptMemories = Memories(a, mood);
                    string tip = Tip(false);
                    bool rightText = texts.All(key => Says(tip, key.Translate()) == (key == text));
                    if ((kept >= 0 && keptMemories.Count != kept) || !rightText || Says(tip, perStageText) != perStage)
                    {
                        wrong.Add(what + ": kept " + keptMemories.Count + ", expected " + kept + " (" + string.Join(", ", keptMemories.Select(m => m.LabelCap + " stage " + m.CurStageIndex))
                            + "); tooltip " + tip.Replace("\n\n", " | "));
                    }
                }
                Check(wrong.Count == 0,
                    "with no limit and two stages, from three people, the game keeps as many of a mood thought as the tooltip says: at most one about each person where every label names the person, with one about two people of the same name where their labels match, one in all where none does and those that group share a label, either for each stage where the stages don't stack, and otherwise the rule, which holds",
                    string.Join("; ", wrong));

                // Where a new memory matches one the colonist has by person and another by label, the game renews the
                // older of the two, whichever that is, as the rule in the tooltip says.
                mood.stages = new List<ThoughtStage> { Stage("rebuffed"), Stage("rebuffed hard") };
                mood.stagesStack = true;
                ClearAll();
                void GainAt(int stage, Pawn other) => a.needs.mood.thoughts.memories.TryGainMemory(ThoughtMaker.MakeThought(mood, stage), other);
                GainAt(0, b);
                GainAt(1, c);
                Thought_Memory byPerson = Memories(a, mood, b).FirstOrDefault(), byLabel = Memories(a, mood, c).FirstOrDefault();
                bool olderByPerson = false, olderByLabel = false;
                if (byPerson != null && byLabel != null)
                {
                    byPerson.age = 550;
                    byLabel.age = 220;
                    GainAt(1, b);
                    olderByPerson = byPerson.age == 0 && byLabel.age == 220;
                    byPerson.age = 15;
                    GainAt(1, b);
                    olderByLabel = byPerson.age == 15 && byLabel.age == 0;
                }
                List<Thought_Memory> matched = Memories(a, mood);
                Check(olderByPerson && olderByLabel && matched.Count == 2,
                    "with no limit, a rebuff that matches one memory by person and another by label renews the older of the two, whichever that is",
                    Describe(matched) + "; ages " + string.Join(", ", matched.Select(m => m.age)) + (olderByPerson ? "" : "; not the older one by person") + (olderByLabel ? "" : "; not the older one by label"));

                // The English texts, which the checks above find in the tooltip by their translation, so that any text
                // would pass them: each must say what the game does, as those checks show, and none that a colonist can
                // have the penalty from any number of people, which two people with the same name, or labels that don't
                // name the person, make untrue.
                Dictionary<string, LoadedLanguage.KeyedReplacement> keyed = LanguageDatabase.defaultLanguage.keyedReplacements;
                (string key, string[] says)[] claims =
                {
                    (PerPerson, new[] { "at most one", "about each person", "same person", "same label", "same name" }),
                    (One, new[] { "only one", "doesn't name the other person", "renews" }),
                    (ByLabel, new[] { "only if they have none about the same person or with the same label", "renews the oldest" }),
                    ("MoreOrLessRebuff_NoLimitPerStage_Desc", new[] { "don't stack", "each stage on its own" })
                };
                List<string> untrue = new List<string>();
                foreach ((string key, string[] says) in claims)
                {
                    string english = keyed.TryGetValue(key, out LoadedLanguage.KeyedReplacement replacement) ? replacement.value : "";
                    string[] unsaid = says.Where(phrase => !english.Contains(phrase, StringComparison.Ordinal)).ToArray();
                    bool anyNumber = english.Contains("any number of people", StringComparison.Ordinal);
                    if (unsaid.Length > 0 || anyNumber)
                    {
                        untrue.Add(key + (unsaid.Length > 0 ? " doesn't say \"" + string.Join("\", \"", unsaid) + "\"" : "") + (anyNumber ? " says \"any number of people\"" : "") + ": " + english);
                    }
                }
                Check(untrue.Count == 0,
                    "the English \"no limit\" texts say what the game does: at most one about each person, also for the same name or label, one in all where the label doesn't name the person, the rule that renews the oldest, and each stage on its own, never any number of people",
                    string.Join("; ", untrue));
            }
            finally
            {
                mood.stackLimit = own;
                mood.stages = stages;
                mood.stagesStack = stagesStack;
                mood.stages[0].label = label;
                mood.thoughtClass = thoughtClass;
                t.VanillaMoodLimit = vanillaMood;
                t.VanillaOpinionLimit = vanillaOpinion;
                d.Name = dName;
                ClearAll();
            }
        }

        // Every limit the buttons can reach from start.
        private static HashSet<int> Reachable(int start, int vanilla, int fallback)
        {
            HashSet<int> seen = new HashSet<int> { start };
            Queue<int> queue = new Queue<int>(seen);
            while (queue.Count > 0)
            {
                int limit = queue.Dequeue();
                foreach (int next in new[] { MoreOrLessRebuffSettings.StepLimit(limit, vanilla, fallback, -1), MoreOrLessRebuffSettings.StepLimit(limit, vanilla, fallback, 1) })
                {
                    if (seen.Add(next))
                    {
                        queue.Enqueue(next);
                    }
                }
            }
            return seen;
        }

        // Saves a mix of settings, reads the file and loads it back. Leaves the file for the reload and language scenarios.
        private void PersistenceChecks()
        {
            MoreOrLessRebuffMod mod = LoadedModManager.GetMod<MoreOrLessRebuffMod>();
            // From settings as new, so the limits set below are the only ones the player has set.
            RestoreStored(NoneStored());
            Settings.SetMoodLimit(Rebuffed, VanillaMood[Rebuffed]);
            Settings.SetMoodLimit(BrokeUp, 3);
            Settings.SetOpinionLimit(BrokeUp, 0);
            Settings.SetMoodLimit(Divorced, 0);
            Settings.SetOpinionLimit(Rebuffed, 2);
            Settings.SetMoodStrength(Rebuffed, 50);
            Settings.SetOpinionStrength(HadToRebuff, 10);
            Settings.SetOpinionDuration(BrokeUp, 150);
            Settings.SetMoodDuration(Divorced, 10);
            Settings.SetMoodStrength(CheatedOn, 200);
            SetSavedBuffs();
            mod.WriteSettings();
            CheckLimits("settings applied when written", MainMoodLimits, MainOpinionLimits);
            CheckValues("settings applied when written", SavedPercents);
            CheckBuffs("settings applied when written", SavedBuffs);

            string path = SettingsPath();
            string xml = File.Exists(path) ? File.ReadAllText(path) : "";
            Log.Message(P + "settings file " + path + ":\n" + xml);
            Check(xml.Contains("<mood_Rebuffed>-1</mood_Rebuffed>"), "a limit equal to the game's own is saved as vanilla (-1)");
            Check(xml.Contains("<mood_BrokeUp>3</mood_BrokeUp>") && xml.Contains("<opinion_BrokeUp>0</opinion_BrokeUp>") && xml.Contains("<mood_Divorced>0</mood_Divorced>")
                && xml.Contains("<opinion_Rebuffed>2</opinion_Rebuffed>"), "changed limits are saved, a mood and an opinion limit of 0 included");
            Check(!xml.Contains("mood_HadToRebuff") && !xml.Contains("opinion_Divorced"), "limits never set aren't written");
            string[] savedValues =
            {
                "<moodStrength_Rebuffed>50</moodStrength_Rebuffed>", "<opinionStrength_HadToRebuff>10</opinionStrength_HadToRebuff>",
                "<opinionDuration_BrokeUp>150</opinionDuration_BrokeUp>", "<moodDuration_Divorced>10</moodDuration_Divorced>", "<moodStrength_CheatedOn>200</moodStrength_CheatedOn>"
            };
            Check(savedValues.All(xml.Contains) && !xml.Contains("moodStrength_HadToRebuff") && !xml.Contains("Duration_Rebuffed"),
                "changed strengths and durations are saved, and those at 100% aren't");
            Check(SavedBuffLines.All(xml.Contains) && !xml.Contains("opinion_GotMarried") && !xml.Contains("_AttendedWedding>100<"),
                "the buffs' changed values are saved too, and the others aren't written");

            MoreOrLessRebuffSettings loaded = LoadedModManager.ReadModSettings<MoreOrLessRebuffSettings>(mod.Content.FolderName, mod.GetType().Name);
            Check(loaded.MoodLimit(Rebuffed) == VanillaMood[Rebuffed] && loaded.MoodLimit(HadToRebuff) == 1 && loaded.MoodLimit(BrokeUp) == 3 && loaded.MoodLimit(Divorced) == 0
                && loaded.OpinionLimit(Rebuffed) == 2 && loaded.OpinionLimit(HadToRebuff) == 5 && loaded.OpinionLimit(BrokeUp) == 0,
                "the saved settings load back, a mood and an opinion limit of 0 included",
                "mood " + string.Join(",", RomanceThoughts.Penalties.Select((_, i) => loaded.MoodLimit(i))) + ", opinion " + string.Join(",", RomanceThoughts.Penalties.Select((_, i) => loaded.OpinionLimit(i))));
            Check(SamePercents(SettingsPercents(loaded), SavedPercents), "the saved strengths and durations load back", PercentsText(SettingsPercents(loaded)));
            string buffsWrong = BuffsWrong(SavedBuffs, loaded);
            Check(buffsWrong.Length == 0, "the buffs' saved values load back", buffsWrong);

            // In a hand-edited file, a negative limit other than -1 would mean no limit, which the page offers only as the
            // game's own: it loads as the default, as a missing one does, not as 0, which turns the penalty off.
            // A strength or duration out of range loads as 100%, and one between the steps as it is.
            File.WriteAllText(path, xml.Replace("<mood_Divorced>0</mood_Divorced>", "<mood_Divorced>-5</mood_Divorced>")
                .Replace("<moodStrength_CheatedOn>200</moodStrength_CheatedOn>", "<moodStrength_CheatedOn>250</moodStrength_CheatedOn>")
                .Replace("</ModSettings>", "<opinion_HadToRebuff>-5</opinion_HadToRebuff><moodDuration_ProposalRejected>5</moodDuration_ProposalRejected>"
                    + "<opinionStrength_ProposalRejected>55</opinionStrength_ProposalRejected><opinionDuration_CheatedOn>x</opinionDuration_CheatedOn>"
                    + "<moodStrength_HadToRebuff>0</moodStrength_HadToRebuff></ModSettings>"));
            MoreOrLessRebuffSettings edited = LoadedModManager.ReadModSettings<MoreOrLessRebuffSettings>(mod.Content.FolderName, mod.GetType().Name);
            Check(edited.OpinionLimit(HadToRebuff) == VanillaOpinion[HadToRebuff] && edited.MoodLimit(Divorced) == 1,
                "a limit of -5 in the file loads as the default: mood 1, opinion as in the game",
                "opinion " + edited.OpinionLimit(HadToRebuff) + ", mood " + edited.MoodLimit(Divorced));
            int[][] editedPercents = Percents((Rebuffed, MoodStrengthPart, 50), (HadToRebuff, OpinionStrengthPart, 10), (BrokeUp, OpinionDurationPart, 150),
                (Divorced, MoodDurationPart, 10), (ProposalRejected, OpinionStrengthPart, 55));
            Check(SamePercents(SettingsPercents(edited), editedPercents), "in the file, a strength or duration out of range, or not a number, loads as 100%, and one between the steps as it is",
                PercentsText(SettingsPercents(edited)));
            File.WriteAllText(path, xml);
        }

        // The thoughts the game uses now, looked up by name: after a change of language they aren't the ones it loaded at
        // startup, which the mod may still hold.
        private static ThoughtDef LiveMood(int i) => DefDatabase<ThoughtDef>.GetNamed(RomanceThoughts.Penalties[i].moodDefName);
        private static ThoughtDef LiveOpinion(int i) => DefDatabase<ThoughtDef>.GetNamed(RomanceThoughts.Penalties[i].opinionDefName);

        /// <summary>
        /// From <see cref="MLRLateChange"/>: as the game started, another mod changed the Rebuffed thoughts' limits, the mood
        /// thought's effect and the opinion thought's duration after every mod's startup code had run. More or Less Rebuff must
        /// count the changes as the game's own, and its settings must still win: by default, mood 1, opinion as in the game,
        /// and 100% of the values. Afterward, the settings and every thought's limits are put back as the mod left them at
        /// startup, so that the checks that follow still test its work there, except the other mod's change: the recorded
        /// limits and values of the Rebuffed thoughts, and their opinion limit and values, go back to the game's own.
        /// </summary>
        private void LateChangeChecks()
        {
            RomanceThought t = RomanceThoughts.Penalties[Rebuffed];
            ThoughtDef mood = LiveMood(Rebuffed), opinion = LiveOpinion(Rebuffed);
            int count = RomanceThoughts.Penalties.Count;
            int[] moodsInEffect = Enumerable.Range(0, count).Select(i => LiveMood(i).stackLimit).ToArray();
            int[] opinionsInEffect = Enumerable.Range(0, count).Select(i => LiveOpinion(i).stackLimitForSameOtherPawn).ToArray();
            Dictionary<string, int>[] savedLimits = SaveStored();
            try
            {
                Check(t.VanillaMoodEffects.SequenceEqual(new[] { MLRLateChange.MoodEffect }) && Mathf.Approximately(mood.stages[0].baseMoodEffect, MLRLateChange.MoodEffect)
                    && Mathf.Approximately(t.VanillaOpinionDays, MLRLateChange.OpinionDays) && Mathf.Approximately(opinion.durationDays, MLRLateChange.OpinionDays),
                    "a mood effect and an opinion duration another mod changes late in startup count as the game's own, which the settings, at 100%, keep",
                    "recorded [" + string.Join(", ", t.VanillaMoodEffects) + "] and " + t.VanillaOpinionDays + " days, in effect " + mood.stages[0].baseMoodEffect + " and "
                        + opinion.durationDays + "; expected " + MLRLateChange.MoodEffect + " and " + MLRLateChange.OpinionDays);
                Check(t.VanillaMoodLimit == MLRLateChange.Mood && mood.stackLimit == 1,
                    "a mood limit another mod changes in a callback its startup code defers counts as the game's own, and the settings' limit applies after it",
                    "recorded " + t.VanillaMoodLimit + ", in effect " + mood.stackLimit + "; expected " + MLRLateChange.Mood + " and 1");
                Check(t.VanillaOpinionLimit == MLRLateChange.Opinion && opinion.stackLimitForSameOtherPawn == MLRLateChange.Opinion,
                    "an opinion limit another mod changes in a long event its startup code queues counts as the game's own, and the settings, which follow it, keep it",
                    "recorded " + t.VanillaOpinionLimit + ", in effect " + opinion.stackLimitForSameOtherPawn + "; expected " + MLRLateChange.Opinion + " for both");
                Settings.SetMoodStrength(t, 50);
                Settings.SetOpinionDuration(t, 50);
                RomanceThoughts.Apply(Settings);
                float halfEffect = mood.stages[0].baseMoodEffect, halfDays = opinion.durationDays;
                Settings.ApplyPreset(MoreOrLessRebuffSettings.Preset.Vanilla);
                RomanceThoughts.Apply(Settings);
                Check(Mathf.Approximately(halfEffect, MLRLateChange.MoodEffect / 2f) && Mathf.Approximately(halfDays, MLRLateChange.OpinionDays / 2f),
                    "a strength and a duration of 50% halve the other mod's values", "mood " + halfEffect + ", opinion " + halfDays + " days");
                Check(mood.stackLimit == MLRLateChange.Mood && opinion.stackLimitForSameOtherPawn == MLRLateChange.Opinion
                    && Mathf.Approximately(mood.stages[0].baseMoodEffect, MLRLateChange.MoodEffect) && Mathf.Approximately(opinion.durationDays, MLRLateChange.OpinionDays),
                    "the Vanilla preset then gives the limits and values the other mod set",
                    "mood " + mood.stackLimit + ", opinion " + opinion.stackLimitForSameOtherPawn + ", mood effect " + mood.stages[0].baseMoodEffect + ", opinion "
                        + opinion.durationDays + " days");
            }
            finally
            {
                for (int i = 0; i < count; i++)
                {
                    LiveMood(i).stackLimit = moodsInEffect[i];
                    LiveOpinion(i).stackLimitForSameOtherPawn = opinionsInEffect[i];
                }
                RestoreStored(savedLimits);
                opinion.stackLimitForSameOtherPawn = VanillaOpinion[Rebuffed];
                t.VanillaMoodLimit = VanillaMood[Rebuffed];
                t.VanillaOpinionLimit = VanillaOpinion[Rebuffed];
                mood.stages[0].baseMoodEffect = VanillaMoodEffect[Rebuffed];
                opinion.durationDays = VanillaOpinionDays[Rebuffed];
                t.SetVanillaValue(mood.stages[0], false, VanillaMoodEffect[Rebuffed]);
                t.VanillaOpinionDays = VanillaOpinionDays[Rebuffed];
            }
        }

        // After reload, from the main menu: the language was changed twice, during startup and at the main menu once
        // startup was done, so the game loaded new thoughts each time. The mod must use the last ones, and have given
        // them the settings' limits; ReloadChecks follows.
        private void LanguageChecks()
        {
            Check(MLRLanguageSwitch.Switched, "the game was started after both changes of language");
            Check(MLRLanguageSwitch.NoGameAtMenu, "the second change of language came at the main menu, with no game running");
            Check(MLRLanguageSwitch.DefsBefore != null && GameThoughts().All(def => !MLRLanguageSwitch.DefsBefore.Contains(def)),
                "the changes of language made the game load new thoughts");
            Check(MLRLanguageSwitch.ReadyAtMenu, "at the main menu, once startup was done, the mod held the thoughts the game had loaded, with the settings' limits, strengths and durations",
                MLRLanguageSwitch.MenuDetail);
            Check(MLRLanguageSwitch.DefsAtMenu != null && GameThoughts().All(def => !MLRLanguageSwitch.DefsAtMenu.Contains(def)),
                "the change of language at the main menu made the game load new thoughts again");
            static ThoughtDef Live(string name) => name == null ? null : DefDatabase<ThoughtDef>.GetNamed(name);
            string stale = string.Join(", ", RomanceThoughts.All.Where(t => t.MoodDef != Live(t.moodDefName) || t.OpinionDef != Live(t.opinionDefName)).Select(t => t.key));
            Check(stale.Length == 0, "the mod's events, which its settings page shows, hold the thoughts the game loaded after the change at the main menu", "still the old ones: " + stale);
            Check(RomanceThoughts.Penalties.Select((t, i) => t.VanillaMoodLimit == VanillaMood[i] && t.VanillaOpinionLimit == VanillaOpinion[i]).All(x => x),
                "the game's own limits are recorded again from the new thoughts, not from the ones the mod changed",
                string.Join(", ", RomanceThoughts.Penalties.Select(t => t.key + " " + t.VanillaMoodLimit + "/" + t.VanillaOpinionLimit)));
            StaleDefChecks();
        }

        /// <summary>The thoughts the game uses now for every penalty and buff, looked up by name.</summary>
        internal static ThoughtDef[] GameThoughts() => RomanceThoughts.All.SelectMany(t => new[] { t.moodDefName, t.opinionDefName }).Where(name => name != null).Distinct()
            .Select(DefDatabase<ThoughtDef>.GetNamedSilentFail).Where(def => def != null).ToArray();

        /// <summary>
        /// The first stage's label of each thought the mod holds for its own penalties and buffs: each event's mood thought,
        /// then its opinion thought, where it has another.
        /// </summary>
        internal static string[] OwnLabels() => RomanceThoughts.All.Take(BuiltIns.Length + BuiltInBuffs.Length)
            .SelectMany(t => new[] { t.MoodDef, t.OpinionDef }.Where(def => def != null).Distinct()).Select(def => def.stages[0]?.label).ToArray();

        // After a change of language, which loads every def again without running startup code: whatever field of the mod
        // still holds one from before, not only those the other checks look at.
        private void StaleDefChecks() =>
            CheckNone(TestLanguage.StaleDefs(typeof(MoreOrLessRebuffMod).Assembly), "the mod holds no def from before the change of language");

        // german: at the main menu, the language was changed to German, one of the game's own translations, as a player can,
        // which loads every def again, with German names. The mod must hold the thoughts the game loaded then, with the
        // settings' values (ReloadChecks follows). The harness loads after the mod, so its German translation in
        // Tests/InGame/Languages supplies the first event's name and description, the title, two values and both
        // tooltip lines. The game falls back to English for missing texts, marking them with accents in dev mode.
        // The "no limit" tooltip still finds the person in a German label.
        private void GermanChecks()
        {
            Check(MLRLanguageSwitch.Switched, "the game was started after the change of language");
            Check(MLRLanguageSwitch.NoGameAtMenu, "the change of language came at the main menu, with no game running");
            Check(MLRLanguageSwitch.ReadyAtMenu, "at the main menu, before the change, the mod held the thoughts the game had loaded, with the settings' limits, strengths and durations",
                MLRLanguageSwitch.MenuDetail);
            LoadedLanguage language = LanguageDatabase.activeLanguage;
            Check(language.LegacyFolderName == "German" && Prefs.LangFolderName == language.folderName && language != LanguageDatabase.defaultLanguage,
                "the game runs in German, as a player who chose it would", "language " + language.folderName + ", preferences " + Prefs.LangFolderName);
            StaleDefChecks();
            CheckNone(TestLanguage.Injected(HarnessRoot), "each of the test translation's names and descriptions reached its def");

            string[] before = MLRLanguageSwitch.LabelsBefore ?? Array.Empty<string>();
            string[] now = OwnLabels();
            // The English labels of the penalties' mood thoughts and a marriage's name the person.
            Check(before.Length == now.Length && now.Select((label, i) => label != null && label != before[i]
                    && label.Contains("{0}", StringComparison.Ordinal) == before[i].Contains("{0}", StringComparison.Ordinal)).All(x => x)
                && before.Count(label => label.Contains("{0}", StringComparison.Ordinal)) >= BuiltIns.Length + 1
                && RomanceThoughts.All.All(t => t.MoodDef == DefDatabase<ThoughtDef>.GetNamedSilentFail(t.moodDefName)
                    && t.OpinionDef == (t.opinionDefName == null ? null : DefDatabase<ThoughtDef>.GetNamedSilentFail(t.opinionDefName))),
                "the mod holds the thoughts of its own penalties and buffs as the game loaded them in German, each label translated and naming the person where the English one does",
                "before: " + string.Join(" | ", before) + "; now: " + string.Join(" | ", now));

            RomanceThought t = RomanceThoughts.Penalties[Rebuffed];
            Check(t.Label == GermanLabel && t.Description == GermanDescription, "the first event's name and description come from its def's German translation",
                t.Label + " | " + t.Description);
            // German labels often continue in lower case after the person's name. Check each label in its own line,
            // whatever punctuation the translation puts around it. The test translation quotes only the mood label.
            List<string> wrongLabels = new List<string>();
            int goOn = 0;
            foreach (RomanceThought own in RomanceThoughts.All)
            {
                ThoughtStage moodStage = own.MoodDef.stages[0], opinionStage = own.OpinionDef?.stages[0];
                string[] lines = TipLines(own);
                void CheckLabel(string label, string line)
                {
                    int after = label.IndexOf("{0} ", StringComparison.Ordinal) + 4;
                    goOn += after >= 4 && after < label.Length && char.IsLower(label[after]) ? 1 : 0;
                    if (line == null || !line.Contains(label.Replace("{0}", "..."), StringComparison.Ordinal))
                    {
                        wrongLabels.Add(label + ", in: " + string.Join(" / ", lines));
                    }
                }
                // The thoughts' lines follow the description and a blank line: the mood's, then the opinion's, if the event gives
                // one. Where another mod has the opinion thought give mood too, a line for that comes last.
                string[] thoughts = lines.Skip(Array.LastIndexOf(lines, "") + 1).ToArray();
                CheckLabel(moodStage.label, thoughts.ElementAtOrDefault(0));
                if (opinionStage != null)
                {
                    CheckLabel(opinionStage.labelSocial ?? opinionStage.label, thoughts.ElementAtOrDefault(1));
                }
            }
            Check(wrongLabels.Count == 0 && goOn > 0, "the tooltip of each penalty and buff gives its German labels as they are, also those that go on in lower case after the person's name",
                goOn + " go on after it; not as they are: " + string.Join("; ", wrongLabels));
            Check(SettingsWindow.LimitText(-1) == GermanNoLimit && SettingsWindow.LimitText(0) == GermanOff, "the page shows the two translated values in German",
                "no limit: " + SettingsWindow.LimitText(-1) + ", off: " + SettingsWindow.LimitText(0));
            List<string> fallback = null;
            WithTestGermanOnly(() => fallback = TestLanguage.Fallback("MoreOrLessRebuff_RowMood"));
            CheckNone(fallback, "a text with no German shows in English, marked as the game marks it in dev mode");

            int vanillaMood = t.VanillaMoodLimit;
            try
            {
                t.VanillaMoodLimit = -1;
                string tip = SettingsWindow.CellTip(t, Settings, false, SettingsWindow.Limit) ?? "";
                string perPerson = "MoreOrLessRebuff_NoLimitPerPerson_Desc".Translate();
                Check(tip.Contains(perPerson, StringComparison.Ordinal),
                    "with a game limit of \"no limit\", the tooltip still finds the person in the thought's German label, and says colonists keep one about each person", tip);
            }
            finally
            {
                t.VanillaMoodLimit = vanillaMood;
            }
        }

        // german: does something with the harness's German translation alone, as if the mod had none of its own, so that
        // what a translator writes there can't change the result: without the mod's other German texts, and with its other
        // events' names in English. Puts them back after.
        private static void WithTestGermanOnly(Action action)
        {
            string[] labels = RomanceThoughts.All.Select(t => t.Def.label).ToArray();
            try
            {
                RestoreLabels(BuiltInLabels.Concat(BuiltInBuffLabels).Select((label, i) => i == Rebuffed ? labels[i] : label).ToArray());
                TestLanguage.WithOnly(HarnessRoot, "MoreOrLessRebuff_", action);
            }
            finally
            {
                RestoreLabels(labels);
            }
        }

        private static string HarnessRoot => LoadedModManager.GetMod<MLRTestMod>().Content.RootDir;

        // Draws each tab of the page for GermanPageChecks, and goes back to the Rebuffs tab.
        private void DrawGermanPages(bool testAlone)
        {
            try
            {
                foreach (bool buffs in new[] { false, true })
                {
                    SettingsWindow.BuffsTab = buffs;
                    float height = SettingsWindow.Draw(SettingsRect, Settings);
                    germanPages.Add(new GermanPage(buffs, testAlone, height, SettingsWindow.LastDrawFitted, SettingsWindow.LastButtons.ToList()));
                }
            }
            finally
            {
                SettingsWindow.BuffsTab = false;
            }
        }

        // german, with a window: the page draws in German, with the translated texts, within the settings window, and has
        // every button. Every text fits its space with the harness's translation; one in the mod's own that doesn't is cut
        // short, as the page does with any, and the log says so. The screenshot was saved.
        private void GermanPageChecks()
        {
            int buttons = MoreOrLessRebuffSettings.AllPresets.Count + ButtonsPerEvent * RomanceThoughts.Penalties.Count;
            List<string> wrong = new List<string>();
            foreach (GermanPage page in germanPages)
            {
                string buttonsWrong = page.Buffs ? BuffButtonsWrong(page.Buttons, NoBuffButtons)
                    : page.Buttons.Count == buttons && page.Buttons.All(r => r != default) ? "" : page.Buttons.Count(r => r != default) + " of " + buttons + " buttons";
                if (!(page.Height > 0f && page.Height <= SettingsRect.height) || buttonsWrong.Length > 0 || (page.TestAlone && !page.Fitted))
                {
                    wrong.Add((page.Buffs ? "Buffs" : "Rebuffs") + " tab, " + (page.TestAlone ? "the test translation alone" : "every German text") + ": used " + page.Height + " of "
                        + SettingsRect.height + ", fitted " + page.Fitted + ", buttons " + (buttonsWrong.Length == 0 ? "right" : buttonsWrong));
                }
            }
            Check(germanPages.Count == 4 && wrong.Count == 0,
                "in German, each tab of the page draws in the settings window's space, with every button, and with the test translation, every text in it",
                germanPages.Count + " of 4 pages drawn" + (wrong.Count == 0 ? "" : "; " + string.Join("; ", wrong)) + (drawException == null ? "" : "; threw " + drawException));
            if (germanShot != null)
            {
                Check(File.Exists(germanShot), "the screenshot of the settings window in German was saved", germanShot);
            }
        }

        // remove: the test remover (Tests/InGame/Remover) has a patch that takes More or Less Rebuff's `Divorced` event out, as
        // another mod could. The settings list the other five, in their order, with the values from main's settings
        // file, while the thoughts of `Divorced` keep the game's own, as nothing names them, even though the file has
        // settings for that event. The mod keeps those in the file when it saves, so that restore finds them again once
        // the patch is gone.
        private void RemovedEventChecks()
        {
            string[] expected = BuiltIns.Where(key => key != "Divorced").ToArray();
            string[] keys = RomanceThoughts.Penalties.Select(t => t.key).ToArray();
            Check(keys.SequenceEqual(expected) && RomanceThoughts.Named("Divorced") == null,
                "with the remover's patch, the settings list More or Less Rebuff's other five events, in their order, and no Divorced", "events: " + string.Join(", ", keys));
            // Each by its key, as the indexes the other checks use are one off after Divorced.
            List<string> wrong = new List<string>();
            foreach (RomanceThought t in RomanceThoughts.Penalties)
            {
                int k = Array.IndexOf(BuiltIns, t.key);
                if (k < 0)
                {
                    wrong.Add(t.key + " isn't one of the mod's own");
                    continue;
                }
                int[] percents = SavedPercents[k];
                void Compare(string what, float value, float expected)
                {
                    if (!Mathf.Approximately(value, expected))
                    {
                        wrong.Add(t.key + "'s " + what + " " + value + ", not " + expected);
                    }
                }
                Compare("mood limit", t.MoodDef.stackLimit, MainMoodLimits[k]);
                Compare("opinion limit", t.OpinionDef.stackLimitForSameOtherPawn, MainOpinionLimits[k]);
                Compare("mood effect", t.MoodDef.stages[0].baseMoodEffect, VanillaMoodEffect[k] * percents[MoodStrengthPart] / 100f);
                Compare("mood days", t.MoodDef.durationDays, VanillaMoodDays[k] * percents[MoodDurationPart] / 100f);
                Compare("opinion offset", t.OpinionDef.stages[0].baseOpinionOffset, VanillaOpinionOffset[k] * percents[OpinionStrengthPart] / 100f);
                Compare("opinion days", t.OpinionDef.durationDays, VanillaOpinionDays[k] * percents[OpinionDurationPart] / 100f);
            }
            Check(wrong.Count == 0, "they have the limits, strengths and durations in main's settings file", string.Join(", ", wrong));
            CheckBuffs("as in main's settings file", SavedBuffs);

            ThoughtDef mood = DefDatabase<ThoughtDef>.GetNamed("DivorcedMeMood"), opinion = DefDatabase<ThoughtDef>.GetNamed("DivorcedMe");
            Check(mood.stackLimit == VanillaMood[Divorced] && opinion.stackLimitForSameOtherPawn == VanillaOpinion[Divorced]
                && Mathf.Approximately(mood.stages[0].baseMoodEffect, VanillaMoodEffect[Divorced]) && Mathf.Approximately(opinion.stages[0].baseOpinionOffset, VanillaOpinionOffset[Divorced])
                && Mathf.Approximately(mood.durationDays, VanillaMoodDays[Divorced]) && Mathf.Approximately(opinion.durationDays, VanillaOpinionDays[Divorced]),
                "Divorced's thoughts keep the game's own limits, effects and durations, though the settings file has values for it",
                "mood limit " + mood.stackLimit + ", " + mood.stages[0].baseMoodEffect + " for " + mood.durationDays + " days; opinion limit " + opinion.stackLimitForSameOtherPawn
                    + ", " + opinion.stages[0].baseOpinionOffset + " for " + opinion.durationDays + " days");
            ClearAll();
            Gain(mood, b, c, d);
            Check(Memories(a, mood).Count == VanillaMood[Divorced], "so three divorces leave as many mood penalties as the game's limit, not the 0 main saved",
                Describe(Memories(a, mood)));
            ClearAll();

            string[] Lines(string xml) => xml.Split('\n').Select(line => line.Trim()).Where(line => line.Contains("_Divorced>", StringComparison.Ordinal)).ToArray();
            string[] before = Lines(File.ReadAllText(SettingsPath()));
            LoadedModManager.GetMod<MoreOrLessRebuffMod>().WriteSettings();
            string[] after = Lines(File.ReadAllText(SettingsPath()));
            Check(before.Length > 0 && after.SequenceEqual(before), "saving the settings keeps Divorced's in the file, for when the event is back",
                "before: " + string.Join(" ", before) + "; after: " + string.Join(" ", after));
        }

        // After main: the game applied the saved settings at startup.
        private void ReloadChecks()
        {
            Check(File.Exists(SettingsPath()), "the settings file from the main scenario is there");
            CheckLimits("saved settings applied at startup", MainMoodLimits, MainOpinionLimits);
            CheckValues("saved settings applied at startup", SavedPercents);
            CheckBuffs("saved settings applied at startup", SavedBuffs);
            Check(Settings.CurrentPreset() == null, "the saved settings match no preset");
            ClearAll();
            Gain(LiveMood(BrokeUp), b, c, d);
            Check(Memories(a, LiveMood(BrokeUp)).Count == 3, "three break-ups stack, as saved");
            Gain(LiveOpinion(BrokeUp), b, c, d);
            Check(Memories(a, LiveOpinion(BrokeUp)).Count == 0, "those break-ups give no opinion penalty, as saved (0)", Describe(Memories(a, LiveOpinion(BrokeUp))));
            Gain(LiveMood(Divorced), b, c);
            Check(Memories(a, LiveMood(Divorced)).Count == 0, "a divorce gives no mood penalty, as saved (0)", Describe(Memories(a, LiveMood(Divorced))));
            OpinionStacking("as saved", Rebuffed, 3, 2);
            ClearAll();
        }

        // reload: MLRStartupApply applied the saved settings during startup, as an add-on's startup code can, before the mod
        // had recorded the game's values for this load. ReloadChecks found the settings applied once; the mod must also
        // have recorded the game's own values, not those it gave, so that the Vanilla preset gives them back.
        private void StartupApplyChecks()
        {
            string recorded = string.Join("; ", Enumerable.Range(0, BuiltIns.Length).Select(i => (t: RomanceThoughts.Penalties[i], i))
                .Where(x => !x.t.VanillaMoodEffects.SequenceEqual(new[] { VanillaMoodEffect[x.i] }) || !x.t.VanillaOpinionOffsets.SequenceEqual(new[] { VanillaOpinionOffset[x.i] })
                    || !Mathf.Approximately(x.t.VanillaMoodDays, VanillaMoodDays[x.i]) || !Mathf.Approximately(x.t.VanillaOpinionDays, VanillaOpinionDays[x.i]))
                .Select(x => x.t.key + ": mood [" + string.Join(", ", x.t.VanillaMoodEffects) + "] for " + x.t.VanillaMoodDays + " days, opinion ["
                    + string.Join(", ", x.t.VanillaOpinionOffsets) + "] for " + x.t.VanillaOpinionDays + " days"));
            Check(recorded.Length == 0, "with the settings applied during startup, as an add-on can, the mod still recorded the game's own effects and durations", recorded);
            Dictionary<string, int>[] saved = SaveStored();
            try
            {
                Settings.ApplyPreset(MoreOrLessRebuffSettings.Preset.Vanilla);
                RomanceThoughts.Apply(Settings);
                string wrong = GameValuesWrong(Percents());
                Check(wrong.Length == 0, "the Vanilla preset then gives the game's own effects and durations", wrong);
                Settings.ResetBuffs();
                RomanceThoughts.Apply(Settings);
                CheckBuffs("and the Buffs tab's Vanilla", BuffsLike());
            }
            finally
            {
                RestoreStored(saved);
                RomanceThoughts.Apply(Settings);
            }
        }

        // addon: `MLRTest_Spurned` names one thought as both its mood and its opinion thought, so both its limits apply to that
        // thought: the game drops a new one as soon as it is past either, and with it both penalties. With either limit at
        // 0, both penalties are off, and the page must show the other as off too, with its strength inactive where that
        // does nothing, and a tooltip on each limit that says they go together. The settings go back after.
        private void SharedThoughtChecks()
        {
            RomanceThought spurned = RomanceThoughts.Named("MLRTest_Spurned"), jilted = RomanceThoughts.Named("MLRTest_Jilted");
            ThoughtDef def = spurned.MoodDef;
            string withMood = SharedLimitText(true, spurned.Label), withOpinion = SharedLimitText(false, spurned.Label);
            Dictionary<string, int>[] saved = SaveStored();
            try
            {
                Settings.SetMoodLimit(spurned, 0);
                Settings.SetOpinionLimit(spurned, 2);
                RomanceThoughts.Apply(Settings);
                ClearAll();
                Gain(def, b);
                int kept = Memories(a, def).Count;
                bool off = SettingsWindow.EffectOff(spurned, Settings, true), strength = SettingsWindow.ValueApplies(spurned, Settings, true, SettingsWindow.Strength);
                string tip = SettingsWindow.CellTip(spurned, Settings, true, SettingsWindow.Limit) ?? "";
                Check(kept == 0 && off && !strength && tip.Contains(withMood),
                    "with the mood limit of MLRTest_Spurned, whose one thought gives both its penalties, at 0 and its opinion limit at 2, a colonist keeps none of the thought, and the page shows the opinion penalty as off too, with its strength inactive and a limit tooltip that says why",
                    "kept " + kept + ", off " + off + ", strength active " + strength + ", tooltip: " + tip);

                Settings.SetMoodLimit(spurned, 2);
                Settings.SetOpinionLimit(spurned, 0);
                RomanceThoughts.Apply(Settings);
                ClearAll();
                Gain(def, b);
                kept = Memories(a, def).Count;
                off = SettingsWindow.EffectOff(spurned, Settings, false);
                strength = SettingsWindow.ValueApplies(spurned, Settings, false, SettingsWindow.Strength);
                tip = SettingsWindow.CellTip(spurned, Settings, false, SettingsWindow.Limit) ?? "";
                Check(kept == 0 && off && strength && tip.Contains(withOpinion),
                    "with its opinion limit at 0 and its mood limit at 2, a colonist keeps none of it either, and the page shows the mood penalty as off too, with its strength, which still applies to the penalties colonists have, active, and a limit tooltip that says why",
                    "kept " + kept + ", off " + off + ", strength active " + strength + ", tooltip: " + tip);

                Settings.SetOpinionLimit(spurned, 2);
                bool neither = !SettingsWindow.EffectOff(spurned, Settings, false) && !SettingsWindow.EffectOff(spurned, Settings, true);
                string jiltedTips = (SettingsWindow.CellTip(jilted, Settings, false, SettingsWindow.Limit) ?? "") + " | " + (SettingsWindow.CellTip(jilted, Settings, true, SettingsWindow.Limit) ?? "");
                string[] jiltedShared = { SharedLimitText(true, jilted.Label), SharedLimitText(false, jilted.Label) };
                Check(neither && !jiltedShared.Any(jiltedTips.Contains),
                    "with both limits above 0, neither penalty shows as off, and the limits of an event whose penalties come from two thoughts don't say they go together", jiltedTips);
            }
            finally
            {
                ClearAll();
                RestoreStored(saved);
                RomanceThoughts.Apply(Settings);
            }
        }

        // What a limit's tooltip adds, for the opinion limit or the mood limit, where the event of that name has the other
        // penalty from the same thought. The name goes into the language's text here, not through the game's Translate,
        // which adds capitals.
        private static string SharedLimitText(bool opinion, string name) =>
            (opinion ? "MoreOrLessRebuff_LimitSharedMood_Desc" : "MoreOrLessRebuff_LimitSharedOpinion_Desc").Translate().RawText.Replace("{0}", name);

        // addon: those tooltips name the event as the page does, which capitalizes the first letter alone. The event's label
        // goes back after.
        private void SharedThoughtNameChecks()
        {
            RomanceThought spurned = RomanceThoughts.Named("MLRTest_Spurned");
            string label = spurned.Def.label;
            List<string> wrong = new List<string>();
            try
            {
                foreach ((string given, string name) in new[]
                    {
                        ("... hat mich verlassen", "... hat mich verlassen"), ("rejection: first date", "Rejection: first date"), ("why? oh: well! so. and", "Why? oh: well! so. and")
                    })
                {
                    spurned.Def.label = given;
                    spurned.Def.ClearCachedData();
                    foreach (bool opinion in new[] { false, true })
                    {
                        string tip = SettingsWindow.CellTip(spurned, Settings, opinion, SettingsWindow.Limit) ?? "";
                        if (spurned.Label != name || !tip.Contains(SharedLimitText(opinion, name), StringComparison.Ordinal))
                        {
                            wrong.Add("\"" + name + "\", on the page \"" + spurned.Label + "\", in the " + (opinion ? "opinion" : "mood") + " limit's tooltip: " + tip);
                        }
                    }
                }
            }
            finally
            {
                spurned.Def.label = label;
                spurned.Def.ClearCachedData();
            }
            Check(wrong.Count == 0, "where one thought gives two penalties, a limit's tooltip names the other's event as the page does, with no capital added after \"...\", a colon or the end of a sentence",
                wrong.Count == 0 ? "" : string.Join(" | ", wrong));
        }

        // addon: `MLRTest_Shunned` names a thought as its mood thought that `MLRTest_ShunnedOpinion` names as its opinion thought.
        // As with one event's two, both limits then apply to it, so 0 in either turns both penalties off, and the page must
        // say so, by the other event's name. The first event on the page sets its duration. The settings go back after.
        private void TwoEventsOneThoughtChecks()
        {
            RomanceThought first = RomanceThoughts.Named("MLRTest_Shunned"), second = RomanceThoughts.Named("MLRTest_ShunnedOpinion");
            ThoughtDef def = DefDatabase<ThoughtDef>.GetNamed("MLRTest_Shunned");
            string withFirst = SharedLimitText(true, first.Label), withSecond = SharedLimitText(false, second.Label);
            Dictionary<string, int>[] saved = SaveStored();
            try
            {
                (int kept, bool off, string tip) With(int mood, int opinion, RomanceThought other, bool side)
                {
                    Settings.SetMoodLimit(first, mood);
                    Settings.SetOpinionLimit(second, opinion);
                    RomanceThoughts.Apply(Settings);
                    ClearAll();
                    Gain(def, b);
                    return (Memories(a, def).Count, SettingsWindow.EffectOff(other, Settings, side), SettingsWindow.CellTip(other, Settings, side, SettingsWindow.Limit) ?? "");
                }
                (int kept, bool off, string tip) moodOff = With(0, 2, second, true), opinionOff = With(2, 0, first, false), neither = With(2, 2, second, true);
                Check(first.MoodDef == def && second.OpinionDef == def && moodOff.kept == 0 && moodOff.off && moodOff.tip.Contains(withFirst)
                    && opinionOff.kept == 0 && opinionOff.off && opinionOff.tip.Contains(withSecond) && neither.kept == 1 && !neither.off,
                    "where one event's mood thought is another's opinion thought, 0 in either's limit leaves a colonist none of it, and the page shows the other's penalty as off, with a limit tooltip that names the event",
                    "mood at 0: kept " + moodOff.kept + ", the other off " + moodOff.off + ", tooltip: " + moodOff.tip + " | opinion at 0: kept " + opinionOff.kept + ", the other off "
                        + opinionOff.off + ", tooltip: " + opinionOff.tip + " | both at 2: kept " + neither.kept + ", off " + neither.off);

                Settings.SetMoodDuration(first, 50);
                Settings.SetOpinionDuration(second, 200);
                RomanceThoughts.Apply(Settings);
                Check(first.SetsMoodDuration && !second.SetsOpinionDuration && Mathf.Approximately(def.durationDays, 3f) && Settings.OpinionDurationInEffect(second) == 50,
                    "the first of those events on the page sets the thought's duration, for the other's penalty too",
                    "sets it " + first.SetsMoodDuration + "/" + second.SetsOpinionDuration + ", " + def.durationDays + " days, in effect for the second " + Settings.OpinionDurationInEffect(second) + "%");
            }
            finally
            {
                ClearAll();
                RestoreStored(saved);
                RomanceThoughts.Apply(Settings);
            }
        }

        // addon: `MLRTest_Spurned`'s thought has two stages, which don't stack, and the game counts the per-person limit for
        // each stage on its own: with an opinion limit of 1, a colonist keeps one memory of each stage about the same
        // person. The mood limit counts the whole thought. The opinion limit's tooltip says so, for such a thought only.
        private void StageLimitChecks()
        {
            RomanceThought spurned = RomanceThoughts.Named("MLRTest_Spurned"), jilted = RomanceThoughts.Named("MLRTest_Jilted");
            ThoughtDef def = spurned.OpinionDef;
            string perStage = "MoreOrLessRebuff_LimitPerStage_Desc".Translate().Resolve();
            Dictionary<string, int>[] saved = SaveStored();
            try
            {
                Settings.SetMoodLimit(spurned, 10);
                Settings.SetOpinionLimit(spurned, 1);
                RomanceThoughts.Apply(Settings);
                ClearAll();
                GainStage(def, 0, b);
                GainStage(def, 1, b);
                GainStage(def, 0, b);
                List<Thought_Memory> kept = Memories(a, def, b);
                int first = kept.Count(m => m.CurStageIndex == 0), second = kept.Count(m => m.CurStageIndex == 1);
                Check(first == 1 && second == 1,
                    "with the opinion limit of MLRTest_Spurned, whose thought has two stages that don't stack, at 1, a colonist keeps one memory of each stage about the same person, as the game counts that limit for each stage",
                    "first stage " + first + ", second " + second);

                Settings.SetMoodLimit(spurned, 1);
                RomanceThoughts.Apply(Settings);
                ClearAll();
                GainStage(def, 0, b);
                GainStage(def, 1, c);
                int moodKept = Memories(a, def).Count;
                Check(moodKept == 1, "its mood limit counts the whole thought: at 1, a colonist keeps one memory of either stage", "kept " + moodKept);

                string opinionTip = SettingsWindow.CellTip(spurned, Settings, true, SettingsWindow.Limit) ?? "";
                string moodTip = SettingsWindow.CellTip(spurned, Settings, false, SettingsWindow.Limit) ?? "";
                string jiltedTip = SettingsWindow.CellTip(jilted, Settings, true, SettingsWindow.Limit) ?? "";
                Check(opinionTip.Contains(perStage) && !moodTip.Contains(perStage) && !jiltedTip.Contains(perStage),
                    "the opinion limit's tooltip says the game counts it for each stage where the thought's stages don't stack, and neither the mood limit's nor that of a thought with one stage does",
                    "opinion: " + opinionTip + " | mood: " + moodTip + " | MLRTest_Jilted's opinion: " + jiltedTip);
            }
            finally
            {
                ClearAll();
                RestoreStored(saved);
                RomanceThoughts.Apply(Settings);
            }
        }

        // addon: `MLRTest_Stacked`'s thought has two stages that stack, unlike `MLRTest_Spurned`'s, so the game puts a
        // colonist's memories of either stage about the same person in one group. It counts the per-person limit across
        // both stages, and stacks their mood effects, which each mood strength scales, as the opinion strength does
        // each opinion penalty a colonist gains. The opinion limit's tooltip doesn't say it counts each stage on its
        // own.
        private void StackedStageChecks()
        {
            RomanceThought stacked = RomanceThoughts.Named("MLRTest_Stacked");
            ThoughtDef def = stacked.OpinionDef;
            Check(def != null && def == stacked.MoodDef && def.stagesStack && def.stages.Count == 2 && stacked.VanillaMoodEffects.SequenceEqual(new[] { -4f, -10f })
                && stacked.VanillaOpinionOffsets.SequenceEqual(new[] { -10f, -24f }),
                "MLRTest_Stacked's thought has two stages that stack, and the mod recorded both stages' effects",
                def == null ? "no thought" : "stack " + def.stagesStack + ", mood [" + string.Join(", ", stacked.VanillaMoodEffects) + "], opinion [" + string.Join(", ", stacked.VanillaOpinionOffsets) + "]");
            if (def == null)
            {
                return;
            }
            // Each memory a tick older than the one gained after it, so the oldest is always the first.
            void GainInOrder(params (int stage, Pawn about)[] gains)
            {
                ClearAll();
                foreach ((int stage, Pawn about) in gains)
                {
                    foreach (Thought_Memory m in Memories(a, def))
                    {
                        m.age++;
                    }
                    GainStage(def, stage, about);
                }
            }
            string Stages(List<Thought_Memory> memories) =>
                memories.Count + " left: " + string.Join(", ", memories.Select(m => "stage " + m.CurStageIndex + " about " + (m.otherPawn?.LabelShort ?? "nobody")));
            Dictionary<string, int>[] saved = SaveStored();
            try
            {
                Settings.SetMoodLimit(stacked, 10);
                Settings.SetOpinionLimit(stacked, 1);
                RomanceThoughts.Apply(Settings);
                GainInOrder((0, b), (1, b), (0, c));
                List<Thought_Memory> kept = Memories(a, def);
                Check(kept.Count == 2 && kept.Count(m => m.otherPawn == b) == 1 && kept.Any(m => m.otherPawn == b && m.CurStageIndex == 1) && kept.Any(m => m.otherPawn == c),
                    "with MLRTest_Stacked's opinion limit at 1, a colonist keeps one memory about each person across both stages, the newest, as the game groups stages that stack",
                    Stages(kept));

                Settings.SetMoodLimit(stacked, 2);
                Settings.SetOpinionLimit(stacked, 10);
                RomanceThoughts.Apply(Settings);
                GainInOrder((0, b), (1, c), (0, d));
                kept = Memories(a, def);
                Check(kept.Count == 2 && kept.All(m => m.otherPawn != b), "its mood limit counts the whole thought too: at 2, the oldest of three goes", Stages(kept));

                // The game averages a group's mood effects and stacks them: (-4 + -10) / 2 * (1 + 0.75).
                Settings.SetMoodLimit(stacked, 10);
                Settings.SetMoodStrength(stacked, 100);
                Settings.SetOpinionStrength(stacked, 50);
                RomanceThoughts.Apply(Settings);
                GainInOrder((0, b), (1, b));
                List<Thought> groups = new List<Thought>();
                a.needs.mood.thoughts.GetDistinctMoodThoughtGroups(groups);
                int groupCount = groups.Count(g => g.def == def);
                float full = MoodOffsetOf(a, def);
                Settings.SetMoodStrength(stacked, 50);
                RomanceThoughts.Apply(Settings);
                float half = MoodOffsetOf(a, def);
                Check(groupCount == 1 && Mathf.Approximately(full, -12.25f) && Mathf.Approximately(half, -6.125f),
                    "a colonist with both of its stages about the same person has them in one group, which stacks their mood effects: -12.25 at 100%, and with a mood strength of 50%, which scales both stages, half that",
                    groupCount + " group(s), " + full + " at 100%, " + half + " at 50%");
                float[] opinions = Memories(a, def, b).OrderBy(m => m.CurStageIndex).Select(m => ((Thought_MemorySocial)m).opinionOffset).ToArray();
                Check(opinions.Length == 2 && Mathf.Approximately(opinions[0], -5f) && Mathf.Approximately(opinions[1], -12f),
                    "gained with an opinion strength of 50%, its opinion penalties have half their stage's: -5 and -12", "[" + string.Join(", ", opinions) + "]");

                string perStage = "MoreOrLessRebuff_LimitPerStage_Desc".Translate().Resolve();
                string firstStage = "MoreOrLessRebuff_FirstStage_Desc".Translate(2).Resolve();
                string limitTip = SettingsWindow.CellTip(stacked, Settings, true, SettingsWindow.Limit) ?? "";
                string strengthTip = SettingsWindow.CellTip(stacked, Settings, true, SettingsWindow.Strength) ?? "";
                Check(!limitTip.Contains(perStage) && strengthTip.Contains(firstStage),
                    "its opinion limit's tooltip doesn't say the game counts it for each stage, as the stages stack, and its strength's still says it gives the first of two",
                    "limit: " + limitTip + " | strength: " + strengthTip);
            }
            finally
            {
                ClearAll();
                RestoreStored(saved);
                RomanceThoughts.Apply(Settings);
            }
        }

        // addon: a preset sets only what the page shows, the penalties whose thoughts the game has and the durations they
        // set, as CurrentPreset checks only those. Values saved for the others, as from a version of the add-on that had
        // such a thought, stay for when it is back; with each preset, the page still recognizes it. These are
        // `MLRTest_Snubbed`'s opinion side, which it has none of, both sides of `MLRTest_Copycat`, which leaves its mood
        // thought to BrokeUp and names an opinion thought the game doesn't have, and the opinion duration of
        // `MLRTest_Spurned`, which its mood side sets. Each preset starts from the same values.
        private void PresetSideChecks()
        {
            RomanceThought snubbed = RomanceThoughts.Named("MLRTest_Snubbed"), copycat = RomanceThoughts.Named("MLRTest_Copycat");
            RomanceThought spurned = RomanceThoughts.Named("MLRTest_Spurned");
            (string Field, string Key, int Value)[] hidden =
            {
                ("opinionLimits", snubbed.key, 3), ("opinionStrengths", snubbed.key, 50), ("opinionDurations", snubbed.key, 150),
                ("moodLimits", copycat.key, 2), ("moodStrengths", copycat.key, 50), ("moodDurations", copycat.key, 150),
                ("opinionLimits", copycat.key, 4), ("opinionStrengths", copycat.key, 150), ("opinionDurations", copycat.key, 50),
                ("opinionDurations", spurned.key, 200)
            };
            // Shown on the page, so Vanilla sets them to 100%, and the other presets leave them.
            (string Field, string Key, int Value)[] shown =
            {
                ("moodStrengths", snubbed.key, 50), ("moodDurations", snubbed.key, 150),
                ("moodDurations", spurned.key, 50), ("opinionStrengths", spurned.key, 150)
            };
            static string Value((string Field, string Key, int Value) v) =>
                Stored(Settings, v.Field).TryGetValue(v.Key, out int value) ? value.ToString(CultureInfo.InvariantCulture) : "none";
            static string Described((string Field, string Key, int Value) v) => v.Field + " of " + v.Key + " " + Value(v) + " (was " + v.Value + ")";
            static string Name(MoreOrLessRebuffSettings.Preset? preset) => preset == null ? "Custom" : ("MoreOrLessRebuff_Preset_" + preset).Translate().Resolve();
            Dictionary<string, int>[] saved = SaveStored();
            try
            {
                foreach (MoreOrLessRebuffSettings.Preset preset in MoreOrLessRebuffSettings.AllPresets)
                {
                    foreach ((string field, string key, int value) in hidden.Concat(shown))
                    {
                        Stored(Settings, field)[key] = value;
                    }
                    Settings.ApplyPreset(preset);
                    bool vanilla = preset == MoreOrLessRebuffSettings.Preset.Vanilla;
                    string[] changed = hidden.Where(v => Value(v) != v.Value.ToString(CultureInfo.InvariantCulture)).Select(Described).ToArray();
                    string[] wrong = shown.Where(v => Value(v) != (vanilla ? "none" : v.Value.ToString(CultureInfo.InvariantCulture))).Select(Described).ToArray();
                    string snubbedMood = Value(("moodLimits", snubbed.key, 0)), spurnedOpinion = Value(("opinionLimits", spurned.key, 0));
                    string moodWanted = vanilla ? "-1" : "1", opinionWanted = preset == MoreOrLessRebuffSettings.Preset.LessRebuffOpinion ? "1" : "-1";
                    MoreOrLessRebuffSettings.Preset? current = Settings.CurrentPreset();
                    Check(changed.Length == 0 && wrong.Length == 0 && snubbedMood == moodWanted && spurnedOpinion == opinionWanted && current == preset,
                        "the " + Name(preset) + " preset sets only the values on the page, and leaves those of a thought an event has none of, one the game doesn't have and a duration another value sets",
                        "changed " + (changed.Length == 0 ? "none" : string.Join(", ", changed)) + "; on the page, " + (wrong.Length == 0 ? "as expected" : string.Join(", ", wrong))
                            + ", " + snubbed.key + "'s mood limit " + snubbedMood + " (" + moodWanted + "), " + spurned.key + "'s opinion limit " + spurnedOpinion + " (" + opinionWanted
                            + "); the page shows " + Name(current));
                }
            }
            finally
            {
                RestoreStored(saved);
                RomanceThoughts.Apply(Settings);
            }
        }

        // addon: a strength's tooltip gives the penalty from the thought's first stage, which is the one the game's own
        // romance thoughts have, so for a thought with more stages, as `MLRTest_Spurned`'s, it says which it is. The game
        // counts opinion in whole numbers, rounding the penalties a colonist has from one thought about the same person
        // together, but never to less than 1, so an opinion penalty that isn't whole says so; a mood penalty is never rounded.
        private void StrengthTipChecks()
        {
            RomanceThought spurned = RomanceThoughts.Named("MLRTest_Spurned"), jilted = RomanceThoughts.Named("MLRTest_Jilted");
            RomanceThought hadToRebuff = RomanceThoughts.Penalties[HadToRebuff], rebuffed = RomanceThoughts.Penalties[Rebuffed];
            string firstStage = "MoreOrLessRebuff_FirstStage_Desc".Translate(2).Resolve(), rounded = "MoreOrLessRebuff_OpinionRounded_Desc".Translate().Resolve();
            string Tip(RomanceThought t, bool opinion) => SettingsWindow.CellTip(t, Settings, opinion, SettingsWindow.Strength) ?? "";
            Dictionary<string, int>[] saved = SaveStored();
            try
            {
                Check(Tip(spurned, false).Contains(firstStage) && Tip(spurned, true).Contains(firstStage) && !Tip(jilted, false).Contains(firstStage)
                    && !Tip(jilted, true).Contains(firstStage) && !Tip(rebuffed, false).Contains(firstStage),
                    "a strength's tooltip says it gives the first of the thought's stages where the thought has more than one, as MLRTest_Spurned's has two, and only there",
                    "MLRTest_Spurned's mood: " + Tip(spurned, false) + " | its opinion: " + Tip(spurned, true) + " | MLRTest_Jilted's opinion: " + Tip(jilted, true));
                Settings.SetOpinionStrength(hadToRebuff, 50);
                Settings.SetMoodStrength(hadToRebuff, 50);
                string half = Tip(hadToRebuff, true), halfMood = Tip(hadToRebuff, false);
                Settings.SetOpinionStrength(hadToRebuff, 60);
                string whole = Tip(hadToRebuff, true);
                Check(half.Contains(rounded) && !whole.Contains(rounded) && !halfMood.Contains(rounded),
                    "the tooltip mentions rounding for the fractional opinion penalty at 50%, and omits it for the whole one at 60% and for mood",
                    "50%: " + half + " | 60%: " + whole + " | mood at 50%: " + halfMood);

                // AddOnChecks left this event's opinion limit at 0, which would keep a colonist from getting the penalty.
                Settings.SetOpinionLimit(jilted, 1);
                RomanceThoughts.Apply(Settings);
                ClearAll();
                Gain(jilted.OpinionDef, b);
                Thought_MemorySocial small = (Thought_MemorySocial)Memories(a, jilted.OpinionDef, b).First();
                small.opinionOffset = -0.3f;
                int counted = a.needs.mood.thoughts.OpinionOffsetOfGroup(small, b);
                Check(counted == -1 && rounded.Contains("never to less than 1 point"), "the game counts an opinion penalty of -0.3 as -1, as that text says",
                    "counted " + counted + "; " + rounded);
            }
            finally
            {
                ClearAll();
                RestoreStored(saved);
                RomanceThoughts.Apply(Settings);
            }
        }

        // addon, last, with a window: dev mode's hot reload reads every def again into the one the game has, which stays
        // loaded. Armed here, HotReloadProbe applies settings from a def's resolver during it, once the game has given the
        // thoughts their values from the XML again and before More or Less Rebuff hears of the load from its own def, as another
        // mod's resolver can. Those settings must wait, as during any load, and then be applied once, to the game's own
        // values. A headless game never runs the hot reload: it waits until its loading screen is drawn. Before it, the
        // harness makes two thoughts and an event in code, as another mod can (see CodeMadeChecks).
        private void StartHotReload()
        {
            RomanceThought rebuffed = RomanceThoughts.Penalties[Rebuffed];
            MoreOrLessRebuffSettings settings = new MoreOrLessRebuffSettings();
            settings.SetMoodStrength(rebuffed, HotReloadProbe.MoodStrength);
            settings.SetMoodDuration(rebuffed, HotReloadProbe.MoodDuration);
            HotReloadProbe.Armed = settings;
            MakeCodeMadeEvent();
            Log.Message(P + "reloading every def, as dev mode's hot reload does, with a def resolver that applies settings during it");
            HotReload();
        }

        // Starts dev mode's hot reload; step 30 waits for it, and for the mod's work after it.
        private void HotReload()
        {
            beforeHotReload = RomanceThoughts.Penalties[Rebuffed];
            hotReloads++;
            hotReloadDeadline = Time.realtimeSinceStartup + 60f;
            PlayDataLoader.HotReloadDefs();
        }

        // addon: a mood and an opinion thought that another mod's code makes, rather than its XML, and an event that names
        // them, which the harness adds to the game's defs before the first hot reload. With each thought's own limit, days
        // and effect.
        private const string CodeMadeEvent = "MLRTest_CodeMade", CodeMadeMood = "MLRTest_CodeMadeMood", CodeMadeOpinion = "MLRTest_CodeMadeOpinion";
        private const int CodeMadeLimit = 5, CodeMadeOpinionLimit = 4;
        private const float CodeMadeDays = 10f, CodeMadeEffect = -6f, CodeMadeOpinionDays = 20f, CodeMadeOffset = -12f;
        // The settings CodeMadeChecks gives that event: a mood and an opinion limit, and strengths and durations in percent.
        private const int CodeMadeSetLimit = 2, CodeMadeSetOpinionLimit = 3, CodeMadePercent = 50;

        private static void MakeCodeMadeEvent()
        {
            ThoughtDef mood = new ThoughtDef
            {
                defName = CodeMadeMood,
                label = "code-made test thought",
                thoughtClass = typeof(Thought_Memory),
                durationDays = CodeMadeDays,
                stackLimit = CodeMadeLimit,
                stages = new List<ThoughtStage> { new ThoughtStage { label = "code-made test thought", baseMoodEffect = CodeMadeEffect } }
            };
            ThoughtDef opinion = new ThoughtDef
            {
                defName = CodeMadeOpinion,
                label = "code-made test opinion",
                thoughtClass = typeof(Thought_MemorySocial),
                durationDays = CodeMadeOpinionDays,
                stackLimit = 300,
                stackLimitForSameOtherPawn = CodeMadeOpinionLimit,
                stages = new List<ThoughtStage> { new ThoughtStage { label = "code-made test opinion", baseOpinionOffset = CodeMadeOffset } }
            };
            foreach (ThoughtDef thought in new[] { mood, opinion })
            {
                thought.ResolveDefNameHash();
                DefDatabase<ThoughtDef>.Add(thought);
            }
            RomanceEventDef romance = new RomanceEventDef { defName = CodeMadeEvent, label = "code-made test event" };
            // The game fills the event's fields from XML, so they are private.
            typeof(RomanceEventDef).GetField("moodThought", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(romance, CodeMadeMood);
            typeof(RomanceEventDef).GetField("opinionThought", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(romance, CodeMadeOpinion);
            romance.ResolveDefNameHash();
            DefDatabase<RomanceEventDef>.Add(romance);
        }

        // addon, after each hot reload: the event that names two thoughts another mod's code made (see MakeCodeMadeEvent).
        // A hot reload gives the thoughts from the XML their values again, but not those, so More or Less Rebuff must give
        // them the game's own back first, or it would record the values it gave as the game's own, and apply the settings
        // to them again. The first reload, which follows the event's making, records their values; each of the next two
        // must keep them, and settings applied after each reload give a share of the thoughts' own values, not of the
        // last ones. After the third, the Vanilla preset gives the thoughts' own back. Returns whether it started
        // another hot reload.
        private bool CodeMadeChecks()
        {
            RomanceThought t = RomanceThoughts.Named(CodeMadeEvent);
            string when = hotReloads == 1 ? "after the hot reload that followed their making" : "after hot reload " + hotReloads + ", which doesn't give them values from the XML";
            Check(t != null && t.MoodDef?.defName == CodeMadeMood && t.OpinionDef?.defName == CodeMadeOpinion && CodeMadeHas(CodeMadeLimit, CodeMadeOpinionLimit, 100)
                && t.VanillaMoodLimit == CodeMadeLimit && Mathf.Approximately(t.VanillaMoodDays, CodeMadeDays) && t.VanillaMoodEffects.SequenceEqual(new[] { CodeMadeEffect })
                && t.VanillaOpinionLimit == CodeMadeOpinionLimit && Mathf.Approximately(t.VanillaOpinionDays, CodeMadeOpinionDays)
                && t.VanillaOpinionOffsets.SequenceEqual(new[] { CodeMadeOffset }),
                when + ", the mod recorded the own values of two thoughts another mod's code made, for mood 5, 10 days and -6 and for opinion 4, 20 days and -12, and the player's settings, which follow the game for their event, give them those",
                CodeMadeDetail(t));
            if (t == null)
            {
                return false;
            }
            MoreOrLessRebuffSettings settings = new MoreOrLessRebuffSettings();
            settings.SetMoodLimit(t, CodeMadeSetLimit);
            settings.SetMoodStrength(t, CodeMadePercent);
            settings.SetMoodDuration(t, CodeMadePercent);
            settings.SetOpinionLimit(t, CodeMadeSetOpinionLimit);
            settings.SetOpinionStrength(t, CodeMadePercent);
            settings.SetOpinionDuration(t, CodeMadePercent);
            RomanceThoughts.Apply(settings);
            Check(CodeMadeHas(CodeMadeSetLimit, CodeMadeSetOpinionLimit, CodeMadePercent),
                when + ", limits of 2 and 3 and strengths and durations of 50% give those thoughts 2, 5 days and -3, and 3, 10 days and -6, a share of their own values",
                CodeMadeDetail(t));
            if (hotReloads < 3)
            {
                Log.Message(P + "reloading every def again, with the thoughts another mod's code made at those settings");
                HotReload();
                return true;
            }
            settings.ApplyPreset(MoreOrLessRebuffSettings.Preset.Vanilla);
            RomanceThoughts.Apply(settings);
            Check(CodeMadeHas(CodeMadeLimit, CodeMadeOpinionLimit, 100), "after three hot reloads, the Vanilla preset gives the thoughts another mod's code made their own values back",
                CodeMadeDetail(t));
            RomanceThoughts.Apply(Settings);
            return false;
        }

        // Whether the thoughts another mod's code made have these limits, and this share of their own days and effects.
        private static bool CodeMadeHas(int moodLimit, int opinionLimit, int percent)
        {
            ThoughtDef mood = DefDatabase<ThoughtDef>.GetNamed(CodeMadeMood), opinion = DefDatabase<ThoughtDef>.GetNamed(CodeMadeOpinion);
            return mood.stackLimit == moodLimit && Mathf.Approximately(mood.durationDays, CodeMadeDays * percent / 100f)
                && Mathf.Approximately(mood.stages[0].baseMoodEffect, CodeMadeEffect * percent / 100f)
                && opinion.stackLimitForSameOtherPawn == opinionLimit && Mathf.Approximately(opinion.durationDays, CodeMadeOpinionDays * percent / 100f)
                && Mathf.Approximately(opinion.stages[0].baseOpinionOffset, CodeMadeOffset * percent / 100f);
        }

        private static string CodeMadeDetail(RomanceThought t)
        {
            ThoughtDef mood = DefDatabase<ThoughtDef>.GetNamed(CodeMadeMood), opinion = DefDatabase<ThoughtDef>.GetNamed(CodeMadeOpinion);
            return (t == null ? "no event" : "recorded " + t.VanillaMoodLimit + ", " + t.VanillaMoodDays + " days and [" + string.Join(", ", t.VanillaMoodEffects) + "] for mood, "
                    + t.VanillaOpinionLimit + ", " + t.VanillaOpinionDays + " days and [" + string.Join(", ", t.VanillaOpinionOffsets) + "] for opinion")
                + "; they have " + mood.stackLimit + ", " + mood.durationDays + " days and " + mood.stages[0].baseMoodEffect + ", and " + opinion.stackLimitForSameOtherPawn + ", "
                + opinion.durationDays + " days and " + opinion.stages[0].baseOpinionOffset;
        }

        private void HotReloadChecks()
        {
            RomanceThought rebuffed = RomanceThoughts.Penalties[Rebuffed];
            float game = VanillaMoodDays[Rebuffed];
            Check(HotReloadProbe.Ran && HotReloadProbe.GameLoaded && Mathf.Approximately(HotReloadProbe.DaysBefore, game) && Mathf.Approximately(HotReloadProbe.DaysAfter, game),
                "during a hot reload, settings applied from a def's resolver, after the game has given the thoughts their values from the XML again, wait",
                "ran " + HotReloadProbe.Ran + ", game loaded " + HotReloadProbe.GameLoaded + ", days before " + HotReloadProbe.DaysBefore + ", after " + HotReloadProbe.DaysAfter);
            float days = rebuffed.MoodDef.durationDays, effect = rebuffed.MoodDef.stages[0].baseMoodEffect;
            Check(Mathf.Approximately(rebuffed.VanillaMoodDays, game) && rebuffed.VanillaMoodEffects.SequenceEqual(new[] { VanillaMoodEffect[Rebuffed] })
                && Mathf.Approximately(days, RomanceThoughts.Scaled(game, HotReloadProbe.MoodDuration))
                && Mathf.Approximately(effect, RomanceThoughts.Scaled(VanillaMoodEffect[Rebuffed], HotReloadProbe.MoodStrength)),
                "after it, the mod recorded the game's own values, and the thought has those settings, applied once",
                "recorded " + rebuffed.VanillaMoodDays + " days and [" + string.Join(", ", rebuffed.VanillaMoodEffects) + "], has " + days + " days and " + effect);
            RomanceThoughts.Apply(Settings);
            days = rebuffed.MoodDef.durationDays;
            Check(Mathf.Approximately(days, RomanceThoughts.Scaled(game, Settings.MoodDuration(rebuffed))),
                "the player's settings then apply to the game's own values", days + " days, " + Settings.MoodDuration(rebuffed) + "% of " + game);
        }

        // addon: the game keeps a memory only while both its thought's limits allow it. Where no event on the page sets the
        // other one, as for `MLRTest_Jilted`, whose mood and opinion thoughts are two, it is the thought's own, as the game
        // or another mod sets it: at 0, colonists keep none of the penalty, and the page must show it as off.
        private void OwnLimitChecks()
        {
            RomanceThought jilted = RomanceThoughts.Named("MLRTest_Jilted");
            ThoughtDef mood = jilted.MoodDef, opinion = jilted.OpinionDef;
            int fromAnyone = opinion.stackLimit, perPerson = mood.stackLimitForSameOtherPawn;
            string anyoneTip = "MoreOrLessRebuff_ThoughtOffAnyone_Desc".Translate().Resolve(), perPersonTip = "MoreOrLessRebuff_ThoughtOffPerPerson_Desc".Translate().Resolve();
            Dictionary<string, int>[] saved = SaveStored();
            try
            {
                Settings.SetMoodLimit(jilted, 2);
                Settings.SetOpinionLimit(jilted, 1);
                RomanceThoughts.Apply(Settings);
                Check(!SettingsWindow.EffectOff(jilted, Settings, false) && !SettingsWindow.EffectOff(jilted, Settings, true),
                    "with MLRTest_Jilted's limits above 0, and its thoughts' own other limits as the add-on gives them, neither of its penalties shows as off",
                    "from anyone " + fromAnyone + ", per person " + perPerson);

                opinion.stackLimit = 0;
                ClearAll();
                Gain(opinion, b);
                int kept = Memories(a, opinion).Count;
                bool off = SettingsWindow.EffectOff(jilted, Settings, true), strength = SettingsWindow.ValueApplies(jilted, Settings, true, SettingsWindow.Strength);
                string tip = SettingsWindow.CellTip(jilted, Settings, true, SettingsWindow.Limit) ?? "";
                Check(kept == 0 && off && !strength && tip.Contains(anyoneTip),
                    "with its opinion thought's own limit from anyone, which no event sets, at 0, a colonist keeps none of it, and the page shows the opinion penalty as off, its strength inactive, with a limit tooltip that says why",
                    "kept " + kept + ", off " + off + ", strength active " + strength + ", tooltip: " + tip);
                opinion.stackLimit = fromAnyone;

                mood.stackLimitForSameOtherPawn = 0;
                ClearAll();
                Gain(mood, b);
                kept = Memories(a, mood).Count;
                off = SettingsWindow.EffectOff(jilted, Settings, false);
                strength = SettingsWindow.ValueApplies(jilted, Settings, false, SettingsWindow.Strength);
                tip = SettingsWindow.CellTip(jilted, Settings, false, SettingsWindow.Limit) ?? "";
                Check(kept == 0 && off && strength && tip.Contains(perPersonTip),
                    "with its mood thought's own per-person limit at 0, a colonist keeps none of it either, and the page shows the mood penalty as off, its strength, which still applies to the penalties colonists have, active, with a limit tooltip that says why",
                    "kept " + kept + ", off " + off + ", strength active " + strength + ", tooltip: " + tip);
            }
            finally
            {
                opinion.stackLimit = fromAnyone;
                mood.stackLimitForSameOtherPawn = perPerson;
                ClearAll();
                RestoreStored(saved);
                RomanceThoughts.Apply(Settings);
            }
        }

        // addon: `MLRTest_Spurned`'s one thought lasts as long for both its penalties, and its mood row sets that, so its
        // opinion row's own duration does nothing. Another mod must be able to read the duration in effect, and which row
        // sets it.
        private void DurationInEffectChecks()
        {
            RomanceThought spurned = RomanceThoughts.Named("MLRTest_Spurned"), jilted = RomanceThoughts.Named("MLRTest_Jilted");
            Dictionary<string, int>[] saved = SaveStored();
            try
            {
                Settings.SetMoodDuration(spurned, 50);
                Settings.SetOpinionDuration(spurned, 200);
                Settings.SetMoodDuration(jilted, 70);
                Settings.SetOpinionDuration(jilted, 150);
                RomanceThoughts.Apply(Settings);
                float days = spurned.MoodDef.durationDays;
                int mood = Settings.MoodDurationInEffect(spurned), opinion = Settings.OpinionDurationInEffect(spurned);
                Check(Mathf.Approximately(days, 6f) && mood == 50 && opinion == 50 && Settings.OpinionDuration(spurned) == 200,
                    "with MLRTest_Spurned's mood duration at 50% and its opinion duration at 200%, its thought lasts 6 days, and the duration in effect for both its penalties is 50%, while its opinion row keeps its own",
                    days + " days, in effect " + mood + "%/" + opinion + "%, opinion row " + Settings.OpinionDuration(spurned) + "%");
                Check(Settings.MoodDurationInEffect(jilted) == 70 && Settings.OpinionDurationInEffect(jilted) == 150 && Mathf.Approximately(jilted.MoodDef.durationDays, 7f)
                    && Mathf.Approximately(jilted.OpinionDef.durationDays, 30f),
                    "an event whose penalties come from two thoughts has its own durations in effect",
                    "in effect " + Settings.MoodDurationInEffect(jilted) + "%/" + Settings.OpinionDurationInEffect(jilted) + "%, " + jilted.MoodDef.durationDays + "/"
                        + jilted.OpinionDef.durationDays + " days");
                PropertyInfo[] sets = { typeof(RomanceThought).GetProperty("SetsMoodDuration"), typeof(RomanceThought).GetProperty("SetsOpinionDuration") };
                Check(sets.All(p => p != null && p.GetGetMethod() != null && p.GetSetMethod() == null) && spurned.SetsMoodDuration && !spurned.SetsOpinionDuration,
                    "another mod can read which of an event's penalties sets its thought's duration, and can't change it",
                    string.Join(", ", sets.Select(p => p == null ? "not public" : p.Name + (p.GetSetMethod() == null ? " read-only" : " writable"))));
            }
            finally
            {
                RestoreStored(saved);
                RomanceThoughts.Apply(Settings);
            }
        }

        // addon-off: MLRTestMod's constructor applied settings of its own, as another mod's constructor can, before the game
        // had loaded any def. The mod must have kept them, given them once it had recorded the game's values, and recorded
        // the game's own, not those. Then the player's settings go back.
        private void ConstructorApplyChecks()
        {
            RomanceThought t = RomanceThoughts.Penalties[Rebuffed];
            float effect = t.MoodDef.stages[0].baseMoodEffect;
            Check(t.MoodDef.stackLimit == MLRTestMod.MoodLimit && t.OpinionDef.stackLimitForSameOtherPawn == MLRTestMod.OpinionLimit
                && Mathf.Approximately(effect, RomanceThoughts.Scaled(VanillaMoodEffect[Rebuffed], MLRTestMod.MoodStrength)),
                "settings another mod applied from its constructor, before the game had loaded its defs, apply once the game has",
                "Rebuffed: limits " + t.MoodDef.stackLimit + "/" + t.OpinionDef.stackLimitForSameOtherPawn + ", mood " + effect);
            Check(t.VanillaMoodLimit == VanillaMood[Rebuffed] && t.VanillaOpinionLimit == VanillaOpinion[Rebuffed] && t.VanillaMoodEffects.SequenceEqual(new[] { VanillaMoodEffect[Rebuffed] }),
                "the mod recorded the game's own values, not those settings'",
                "recorded limits " + t.VanillaMoodLimit + "/" + t.VanillaOpinionLimit + ", mood [" + string.Join(", ", t.VanillaMoodEffects) + "]");
            RomanceThoughts.Apply(Settings);
            Check(t.MoodDef.stackLimit == Settings.MoodLimit(t) && t.OpinionDef.stackLimitForSameOtherPawn == Settings.OpinionLimit(t),
                "applying the player's settings then gives theirs", "limits " + t.MoodDef.stackLimit + "/" + t.OpinionDef.stackLimitForSameOtherPawn);
        }

        // addon-language: with the add-on loaded, the language was changed at the main menu, as a player can, which
        // loads every def again. The game then makes new content packs for the mods, while it keeps More or Less Rebuff's mod
        // object, made with the old one. The add-on's events must still follow More or Less Rebuff's own, which keep their
        // thoughts: AddOnChecks follows, as for addon-on, which left the settings file this starts with.
        private void AddOnLanguageChecks()
        {
            Check(MLRLanguageSwitch.Switched, "the game was started after the change of language");
            Check(MLRLanguageSwitch.NoGameAtMenu, "the change of language came at the main menu, with no game running");
            Check(MLRLanguageSwitch.ReadyAtMenu, "at the main menu, once startup was done, the mod held the thoughts the game had loaded, with the settings' limits, strengths and durations",
                MLRLanguageSwitch.MenuDetail);
            ThoughtDef[] now = GameThoughts();
            Check(MLRLanguageSwitch.DefsAtMenu != null && now.Length > 0 && now.All(def => !MLRLanguageSwitch.DefsAtMenu.Contains(def)),
                "the change of language made the game load new thoughts");
            List<(bool Current, string Detail)> loads = HotReloadProbe.LoadEnds;
            Check(loads.Count == 2 && loads[1].Current,
                "as the change of language's load ended, before the mod applied its settings, the events it gave held the thoughts the game had just loaded, not the last load's",
                string.Join("; ", loads.Select((l, i) => "load " + (i + 1) + ": " + l.Detail)));
            ModContentPack kept = LoadedModManager.GetMod<MoreOrLessRebuffMod>().Content;
            ModContentPack running = LoadedModManager.RunningModsListForReading.FirstOrDefault(m => m.PackageId == "githubcreaker.moreorlessrebuff");
            Check(running != null && running != kept,
                "the game made new content packs for the mods, and More or Less Rebuff's mod object kept the one it was made with",
                "running " + running + ", the mod object's " + kept);
            StaleDefChecks();
        }

        // The test add-on's events, through a round trip. With the add-on (addon), they follow the mod's own events, with
        // their defaults, and get limits of their own, which are saved. Without it (addon-off), they are gone from the
        // page, but their settings stay in the file through a preset and a change to another limit. With it again
        // (addon-on), they have those limits back, and the game uses them. With the add-on, its patch also gives the
        // mod's ProposalRejected event another thought, which the game gives colonists in place of its own, and its
        // mistakes are left alone.
        private void AddOnChecks()
        {
            MoreOrLessRebuffMod mod = LoadedModManager.GetMod<MoreOrLessRebuffMod>();
            string path = SettingsPath();
            static bool AddOnSaved(string xml) => new[]
            {
                "<mood_MLRTest_Jilted>2</mood_MLRTest_Jilted>", "<opinion_MLRTest_Jilted>0</opinion_MLRTest_Jilted>",
                "<moodStrength_MLRTest_Jilted>50</moodStrength_MLRTest_Jilted>", "<opinionDuration_MLRTest_Jilted>150</opinionDuration_MLRTest_Jilted>"
            }.Concat(AdmiredLines).All(xml.Contains);
            ThoughtDef gameProposalMood = DefDatabase<ThoughtDef>.GetNamed("RejectedMyProposalMood");

            if (scenario == "addon-off")
            {
                Check(RomanceThoughts.Named("MLRTest_Jilted") == null && RomanceThoughts.Penalties[ProposalRejected].MoodDef == gameProposalMood,
                    "without the add-on, its events are gone, and ProposalRejected has the game's thought again");
                string xml = File.ReadAllText(path);
                Check(AddOnSaved(xml), "the settings file still has the limits, strength and duration of the add-on's event, and its buff's", xml);
                Dictionary<string, int>[] saved = SaveStored();
                Settings.ApplyPreset(MoreOrLessRebuffSettings.Preset.Vanilla);
                mod.WriteSettings();
                string afterPreset = File.ReadAllText(path);
                RestoreStored(saved);
                // The Buffs tab's Vanilla. It saves that the limits follow the game (-1), and nothing for the rest.
                Settings.ResetBuffs();
                mod.WriteSettings();
                string afterBuffs = File.ReadAllText(path);
                CheckBuffs("after the Buffs tab's Vanilla", BuffsLike());
                RestoreStored(saved);
                Settings.SetMoodLimit(BrokeUp, 4);
                mod.WriteSettings();
                string afterChange = File.ReadAllText(path);
                Check(AddOnSaved(afterBuffs) && !SavedBuffLines.Any(afterBuffs.Contains) && afterBuffs.Contains("<mood_GotMarried>-1</mood_GotMarried>"),
                    "the Buffs tab's Vanilla sets the buffs in the game, and leaves the settings of the add-on's in the file", afterBuffs);
                Check(SavedBuffLines.All(afterPreset.Contains), "the Vanilla preset leaves the buffs' settings in the file as they were", afterPreset);
                Check(AddOnSaved(afterPreset) && afterPreset.Contains("<mood_Divorced>-1</mood_Divorced>") && !afterPreset.Contains("moodStrength_Rebuffed"),
                    "the Vanilla preset sets the events in the game, their strengths and durations included, and leaves the add-on event's settings in the file", afterPreset);
                Check(AddOnSaved(afterChange) && SavedBuffLines.All(afterChange.Contains) && afterChange.Contains("<mood_BrokeUp>4</mood_BrokeUp>"),
                    "changing another limit and saving keeps them in the file too", afterChange);
                CheckLimits("after that", AddOnMoodLimits, MainOpinionLimits);
                CheckValues("after that", SavedPercents);
                CheckBuffs("after that", SavedBuffs);
                return;
            }

            List<ModContentPack> mods = LoadedModManager.RunningModsListForReading;
            int addOn = mods.FindIndex(m => m.PackageId == "mlrtest.addon"), moreOrLessRebuff = mods.FindIndex(m => m.PackageId == "githubcreaker.moreorlessrebuff");
            Check(addOn >= 0 && moreOrLessRebuff >= 0 && (addOnLast ? addOn > moreOrLessRebuff : addOn < moreOrLessRebuff), "the test add-on is loaded, " + (addOnLast ? "after" : "before") + " More or Less Rebuff, as the runner asked",
                "add-on at " + addOn + ", More or Less Rebuff at " + moreOrLessRebuff);
            if (addOn >= 0)
            {
                AddOnTypesCheck(mods[addOn]);
            }
            string[] keys = RomanceThoughts.Penalties.Select(t => t.key).ToArray();
            string[] addOnKeys = { "MLRTest_Jilted", "MLRTest_Snubbed", "MLRTest_Copycat", "MLRTest_Spurned", "MLRTest_Stacked", "MLRTest_Shunned", "MLRTest_ShunnedOpinion" };
            Check(keys.SequenceEqual(BuiltIns.Concat(addOnKeys)),
                "the add-on's events follow More or Less Rebuff's own, in the order it declares them, without the three that have no thought to set and the one whose name the settings file can't hold",
                "events: " + string.Join(", ", keys));
            RomanceThought admired = RomanceThoughts.Named("MLRTest_Admired");
            // Its def's default, until addon changes it below.
            int admiredLimit = scenario == "addon" ? 1 : AdmiredLimit;
            Check(admired != null && RomanceThoughts.Buffs.Select(t => t.key).SequenceEqual(BuiltInBuffs.Append("MLRTest_Admired")) && admired.IsBuff && admired.moodDefName == null
                && admired.OpinionDef?.defName == "MLRTest_Admired" && admired.VanillaOpinionLimit == 2 && admired.DefaultOpinionLimit == 1 && Settings.OpinionLimit(admired) == admiredLimit
                && admired.OpinionDef.stackLimitForSameOtherPawn == admiredLimit,
                "the add-on's buff follows More or Less Rebuff's own on the Buffs tab, with " + (scenario == "addon" ? "its default limit" : "the limit saved for it") + ", and leaves the thought that a penalty names to that one",
                "buffs: " + string.Join(", ", RomanceThoughts.Buffs.Select(t => t.key)) + (admired == null ? "" : "; mood " + (admired.moodDefName ?? "none") + ", opinion " + admired.OpinionDef + " "
                    + admired.OpinionDef?.stackLimitForSameOtherPawn));
            // The checks below find the add-on's events by key; one more on the page fails the check above, not those.
            if (addOnKeys.Any(k => RomanceThoughts.Named(k) == null))
            {
                throw new Exception("the add-on's events aren't the ones the tests know");
            }
            RomanceThought jilted = RomanceThoughts.Named("MLRTest_Jilted"), snubbed = RomanceThoughts.Named("MLRTest_Snubbed"), copycat = RomanceThoughts.Named("MLRTest_Copycat");
            RomanceThought spurned = RomanceThoughts.Named("MLRTest_Spurned");
            ThoughtDef spurnedDef = DefDatabase<ThoughtDef>.GetNamed("MLRTest_Spurned");
            RomanceThought proposal = RomanceThoughts.Penalties[ProposalRejected];
            ThoughtDef jiltedMood = DefDatabase<ThoughtDef>.GetNamed("MLRTest_JiltedMood"), jiltedOpinion = DefDatabase<ThoughtDef>.GetNamed("MLRTest_Jilted");
            ThoughtDef proposalMood = DefDatabase<ThoughtDef>.GetNamed("MLRTest_RejectedMood"), naked = DefDatabase<ThoughtDef>.GetNamed("Naked");

            Check(proposal.moodDefName == "MLRTest_RejectedMood" && proposal.MoodDef == proposalMood && proposalMood.stackLimit == Settings.MoodLimit(ProposalRejected)
                && gameProposalMood.stackLimit == VanillaMood[ProposalRejected],
                "with the add-on's patch, ProposalRejected's setting applies to the add-on's thought, and the game's own keeps its limit",
                "ProposalRejected sets " + proposal.moodDefName + ", " + proposalMood.stackLimit + " (setting " + Settings.MoodLimit(ProposalRejected) + "); the game's own "
                    + gameProposalMood.stackLimit);
            ProposalInGame(proposal, proposalMood, gameProposalMood);
            Check(naked.stackLimit == 1, "a thought that isn't a memory keeps its limit, though an event names it", "Naked: " + naked.stackLimit);
            ThoughtDef snubbedMood = DefDatabase<ThoughtDef>.GetNamed("MLRTest_SnubbedMood");
            ClearAll();
            Gain(snubbedMood, b);
            int snubbedKept = Memories(a, snubbedMood).Count;
            ClearAll();
            Check(RomanceThoughts.Named("MLRTest_NotSocial") == null && snubbedMood.stackLimitForSameOtherPawn == -1 && snubbedKept == 1,
                "a mood thought that an event names as its opinion thought, which it can't be, keeps its per-person limit, and colonists keep its mood penalty",
                "MLRTest_NotSocial " + (RomanceThoughts.Named("MLRTest_NotSocial") == null ? "left out" : "on the page") + ", per-person limit " + snubbedMood.stackLimitForSameOtherPawn
                    + ", kept " + snubbedKept);
            Check(copycat.moodDefName == null && copycat.MoodDef == null && RomanceThoughts.Penalties[BrokeUp].MoodDef.stackLimit == Settings.MoodLimit(BrokeUp)
                && copycat.opinionDefName == "MLRTest_Missing" && copycat.OpinionDef == null && copycat.DefaultOpinionLimit == MoreOrLessRebuffSettings.Vanilla,
                "an event that names another event's mood thought leaves it to that event, keeps a thought the game doesn't have as \"not in this game\", and follows the game for a default below -1",
                "mood " + (copycat.moodDefName ?? "none") + ", BrokeUp's thought " + RomanceThoughts.Penalties[BrokeUp].MoodDef.stackLimit + " (setting " + Settings.MoodLimit(BrokeUp)
                    + "), opinion " + (copycat.opinionDefName ?? "none") + ", default " + copycat.DefaultOpinionLimit);
            Check(spurned.MoodDef == spurnedDef && spurned.OpinionDef == spurnedDef && spurned.SetsMoodDuration && !spurned.SetsOpinionDuration
                && spurned.VanillaMoodEffects.SequenceEqual(new[] { -6f, -8f }) && spurned.VanillaOpinionOffsets.SequenceEqual(new[] { -20f, -30f })
                && Mathf.Approximately(spurned.VanillaMoodDays, 12f) && Mathf.Approximately(spurned.VanillaOpinionDays, 12f),
                "an event whose mood and opinion thought are one thought, in two stages, records each stage's values, and its mood side alone sets the thought's duration",
                "mood " + spurned.MoodDef + ", opinion " + spurned.OpinionDef + ", sets durations " + spurned.SetsMoodDuration + "/" + spurned.SetsOpinionDuration + ", mood ["
                    + string.Join(", ", spurned.VanillaMoodEffects) + "], opinion [" + string.Join(", ", spurned.VanillaOpinionOffsets) + "], " + spurned.VanillaMoodDays + "/"
                    + spurned.VanillaOpinionDays + " days");

            if (scenario == "addon-on" || scenario == "addon-language")
            {
                Check(Settings.MoodStrength(jilted) == 50 && Settings.OpinionDuration(jilted) == 150 && Mathf.Approximately(jiltedMood.stages[0].baseMoodEffect, -2f)
                    && Mathf.Approximately(jiltedOpinion.durationDays, 30f),
                    "with the add-on back, its event has the strength and duration saved before it was turned off, and the game has them",
                    "settings " + Settings.MoodStrength(jilted) + "%/" + Settings.OpinionDuration(jilted) + "%, game " + jiltedMood.stages[0].baseMoodEffect + " and "
                        + jiltedOpinion.durationDays + " days");
                CheckAdmired(admired, "with the add-on back, its buff has the limit, strength and duration saved before it was turned off, and the game has them");
                CheckValues("More or Less Rebuff's own events, as saved in main", SavedPercents);
                CheckBuffs("More or Less Rebuff's own buffs, as saved in main", SavedBuffs);
                Check(Settings.MoodLimit(jilted) == 2 && Settings.OpinionLimit(jilted) == 0 && jiltedMood.stackLimit == 2 && jiltedOpinion.stackLimitForSameOtherPawn == 0,
                    "with the add-on back, its event has the limits saved before it was turned off, and the game has them",
                    "settings " + Settings.MoodLimit(jilted) + "/" + Settings.OpinionLimit(jilted) + ", game " + jiltedMood.stackLimit + "/" + jiltedOpinion.stackLimitForSameOtherPawn);
                JiltedInGame("as saved before the add-on was turned off", jiltedMood, jiltedOpinion);
                CheckLimits("More or Less Rebuff's own events, with the change made while the add-on was off", AddOnMoodLimits, MainOpinionLimits);
                return;
            }

            string snubbedTip = SettingsWindow.EventTip(snubbed);
            Check(jilted.Label == "Jilted (test)" && jilted.Description == "A test event from More or Less Rebuff's test add-on." && snubbed.Description == null
                && snubbedTip.Split('\n')[0].Quotes(snubbedMood.stages[0].label.Replace("{0}", "...")),
                "an add-on event's name and description come from its def's label and description; with no description, the tooltip starts with its thought",
                jilted.Label + " / " + jilted.Description + " / " + snubbedTip);
            Check(jilted.MoodDef == jiltedMood && jilted.OpinionDef == jiltedOpinion && jilted.VanillaMoodLimit == 5 && jilted.VanillaOpinionLimit == 4
                && Settings.MoodLimit(jilted) == 5 && Settings.OpinionLimit(jilted) == 4 && jiltedMood.stackLimit == 5 && jiltedOpinion.stackLimitForSameOtherPawn == 4,
                "an add-on event with no limits saved, and no defaults in its def, follows the game's own limits",
                "settings " + Settings.MoodLimit(jilted) + "/" + Settings.OpinionLimit(jilted) + ", game " + jiltedMood.stackLimit + "/" + jiltedOpinion.stackLimitForSameOtherPawn);
            Check(snubbed.MoodDef == snubbedMood && snubbed.opinionDefName == null && snubbed.OpinionDef == null && snubbed.VanillaMoodLimit == 6
                && Settings.MoodLimit(snubbed) == 1 && snubbedMood.stackLimit == 1,
                "a mood-only event works, with the default its def gives: 1, where the game's own is 6",
                "setting " + Settings.MoodLimit(snubbed) + ", game " + snubbedMood.stackLimit);
            ClearAll();
            Gain(snubbedMood, b, c);
            Check(Memories(a, snubbedMood).Count == 1, "with that default, two of its mood penalties from two people leave 1", Describe(Memories(a, snubbedMood)));

            RomanceThought stacked = RomanceThoughts.Named("MLRTest_Stacked");
            Check(stacked.DefaultOpinionLimit == 2 && stacked.VanillaOpinionLimit == 3 && Settings.OpinionLimit(stacked) == 2 && stacked.OpinionDef.stackLimitForSameOtherPawn == 2
                && Settings.MoodLimit(stacked) == 4 && stacked.MoodDef.stackLimit == 4,
                "an event whose def gives an opinion default has that: 2, where the game's own is 3, while its mood limit, with no default, follows the game",
                "settings " + Settings.MoodLimit(stacked) + "/" + Settings.OpinionLimit(stacked) + ", game " + stacked.MoodDef.stackLimit + "/" + stacked.OpinionDef.stackLimitForSameOtherPawn);

            // Copycat names a missing opinion thought. Use a copy of Jilted with its thoughts missing for the mood side.
            RomanceThought missing = new RomanceThought(jilted.Def, jilted.moodDefName, jilted.opinionDefName, jilted.DefaultMoodLimit, jilted.DefaultOpinionLimit);
            MoreOrLessRebuffSettings separate = new MoreOrLessRebuffSettings();
            separate.SetMoodLimit(missing, 0);
            separate.SetOpinionLimit(copycat, 0);
            bool moodKept = Stored(separate, "moodLimits").TryGetValue(missing.key, out int moodLimit);
            bool opinionKept = Stored(separate, "opinionLimits").TryGetValue(copycat.key, out int opinionLimit);
            Check(moodKept && moodLimit == 0, "a limit of 0 for a missing mood thought stays 0 until the thought is back", "stored " + (moodKept ? moodLimit : "nothing"));
            Check(opinionKept && opinionLimit == 0, "a limit of 0 for a missing opinion thought stays 0 until the thought is back", "stored " + (opinionKept ? opinionLimit : "nothing"));

            // ProposalRejected's strength, like its limit, applies to the thought the add-on's patch gives it.
            Settings.SetMoodStrength(ProposalRejected, 50);
            RomanceThoughts.Apply(Settings);
            float addOnEffect = proposalMood.stages[0].baseMoodEffect, gameEffect = gameProposalMood.stages[0].baseMoodEffect;
            Settings.SetMoodStrength(ProposalRejected, MoreOrLessRebuffSettings.DefaultPercent);
            RomanceThoughts.Apply(Settings);
            Check(Mathf.Approximately(addOnEffect, -9f) && Mathf.Approximately(gameEffect, GameProposalEffect) && Mathf.Approximately(proposalMood.stages[0].baseMoodEffect, -18f),
                "with the add-on's patch, ProposalRejected's mood strength applies to the add-on's thought, and the game's own keeps its effect",
                "the add-on's " + addOnEffect + ", the game's own " + gameEffect);

            // One thought for both sides: each side's strength scales its own effect in every stage, and the duration
            // follows the mood side.
            Settings.SetMoodStrength(spurned, 50);
            Settings.SetOpinionStrength(spurned, 150);
            Settings.SetMoodDuration(spurned, 50);
            Settings.SetOpinionDuration(spurned, 200);
            RomanceThoughts.Apply(Settings);
            float[] moodEffects = spurnedDef.stages.Select(s => s.baseMoodEffect).ToArray(), opinionOffsets = spurnedDef.stages.Select(s => s.baseOpinionOffset).ToArray();
            float days = spurnedDef.durationDays;
            string sharedTip = SettingsWindow.CellTip(spurned, Settings, true, SettingsWindow.Duration);
            Settings.SetMoodStrength(spurned, MoreOrLessRebuffSettings.DefaultPercent);
            Settings.SetOpinionStrength(spurned, MoreOrLessRebuffSettings.DefaultPercent);
            Settings.SetMoodDuration(spurned, MoreOrLessRebuffSettings.DefaultPercent);
            Settings.SetOpinionDuration(spurned, MoreOrLessRebuffSettings.DefaultPercent);
            RomanceThoughts.Apply(Settings);
            Check(moodEffects.SequenceEqual(new[] { -3f, -4f }) && opinionOffsets.SequenceEqual(new[] { -30f, -45f }) && Mathf.Approximately(days, 6f)
                && sharedTip == "MoreOrLessRebuff_DurationShared_Desc".Translate().Resolve(),
                "for that event, each side's strength scales its own effect in every stage, and the mood side's duration applies while the opinion side's, whose tooltip says why, does nothing",
                "mood [" + string.Join(", ", moodEffects) + "], opinion [" + string.Join(", ", opinionOffsets) + "], " + days + " days; tooltip: " + sharedTip);
            Check(spurnedDef.stages.Select(s => s.baseMoodEffect).SequenceEqual(new[] { -6f, -8f }) && spurnedDef.stages.Select(s => s.baseOpinionOffset).SequenceEqual(new[] { -20f, -30f })
                && Mathf.Approximately(spurnedDef.durationDays, 12f), "at 100%, that thought has the game's own values again");

            Settings.SetMoodLimit(jilted, 2);
            Settings.SetOpinionLimit(jilted, 0);
            Settings.SetMoodStrength(jilted, 50);
            Settings.SetOpinionDuration(jilted, 150);
            Settings.SetOpinionLimit(admired, AdmiredLimit);
            Settings.SetOpinionStrength(admired, AdmiredStrength);
            Settings.SetOpinionDuration(admired, AdmiredDuration);
            RomanceThoughts.Apply(Settings);
            CheckAdmired(admired, "the limit, strength and duration set for the add-on's buff apply to its thought");
            JiltedInGame("with limits of 2 and 0", jiltedMood, jiltedOpinion);
            Check(Mathf.Approximately(jiltedMood.stages[0].baseMoodEffect, -2f) && Mathf.Approximately(jiltedOpinion.durationDays, 30f),
                "the add-on's event's strength and duration apply to its thoughts", jiltedMood.stages[0].baseMoodEffect + " and " + jiltedOpinion.durationDays + " days");
            mod.WriteSettings();
            string file = File.ReadAllText(path);
            Check(AddOnSaved(file) && !file.Contains("MLRTest_Snubbed") && !file.Contains("MLRTest_Copycat") && !file.Contains("MLRTest_Spurned")
                && !file.Contains("MLRTest_Stacked") && !file.Contains("MLRTest_Shunned"),
                "the limits, strength and duration of the add-on's event, and its buff's, are saved under their defNames, and the other add-on events' defaults aren't written", file);
        }

        // The add-on's patch also has the game give its thought in place of its own. For a rejected proposal, the game
        // gives the opinion thought RejectedMyProposal, whose thoughtToMake gives the mood thought. More or Less Rebuff only
        // sets the thought an event names, so without that, the colonist would get the game's thought, at the game's
        // values. Proposals that three people reject, as the game gives them, leave 2 of the add-on's mood penalties at
        // a limit of 2, and none of the game's own.
        private void ProposalInGame(RomanceThought proposal, ThoughtDef addOnMood, ThoughtDef gameMood)
        {
            ThoughtDef rejected = DefDatabase<ThoughtDef>.GetNamed("RejectedMyProposal");
            Dictionary<string, int>[] saved = SaveStored();
            try
            {
                Settings.SetMoodLimit(proposal, 2);
                RomanceThoughts.Apply(Settings);
                ClearAll();
                a.needs.mood.thoughts.memories.RemoveMemoriesOfDef(gameMood);
                Gain(rejected, b, c, d);
                int addOnKept = Memories(a, addOnMood).Count, gameKept = Memories(a, gameMood).Count;
                Check(rejected.thoughtToMake == addOnMood && addOnKept == 2 && gameKept == 0,
                    "with the add-on's patch, which also has the game give its thought for a rejected proposal, a colonist whose proposals three people rejected keeps 2 of its mood penalties at a mood limit of 2, and none of the game's own",
                    "RejectedMyProposal gives " + (rejected.thoughtToMake?.defName ?? "no mood thought") + "; kept " + addOnKept + " of the add-on's and " + gameKept
                        + " of the game's own, with " + Memories(a, rejected).Count + " opinion penalties");
            }
            finally
            {
                RestoreStored(saved);
                RomanceThoughts.Apply(Settings);
                ClearAll();
                a.needs.mood.thoughts.memories.RemoveMemoriesOfDef(gameMood);
            }
        }

        // The test add-on must load without the harness, as another mod would, so its XML names no type from the
        // harness's DLL. The defs' types, their `thoughtClass` and every `Class` in its defs and patches, including the
        // values its patches add to other defs, must be the game's or More or Less Rebuff's. A patch that gave a def the
        // harness's HotReloadProbe once made the game fail to load the root category without the harness, with
        // thousands of errors.
        private void AddOnTypesCheck(ModContentPack addOn)
        {
            Assembly harness = typeof(HotReloadProbe).Assembly;
            List<string> named = new List<string>();
            foreach (LoadableXmlAsset asset in DirectXmlLoader.XmlAssetsInModFolder(addOn, "Defs/").Concat(DirectXmlLoader.XmlAssetsInModFolder(addOn, "Patches/")))
            {
                XmlElement root = asset.xmlDoc.DocumentElement;
                if (root.Name == "Defs")
                {
                    named.AddRange(root.ChildNodes.OfType<XmlElement>().Select(def => def.Name));
                }
                foreach (XmlElement element in root.GetElementsByTagName("*").OfType<XmlElement>())
                {
                    if (element.HasAttribute("Class"))
                    {
                        named.Add(element.GetAttribute("Class"));
                    }
                    if (element.Name.EndsWith("Class", StringComparison.Ordinal) && !element.ChildNodes.OfType<XmlElement>().Any())
                    {
                        named.Add(element.InnerText.Trim());
                    }
                }
            }
            string[] types = named.Distinct().ToArray();
            string[] wrong = types.Where(name => GenTypes.GetTypeInAnyAssembly(name) is not Type type || type.Assembly == harness).ToArray();
            Check(types.Length > 0 && wrong.Length == 0,
                "the test add-on's defs and patches name only the game's types and More or Less Rebuff's, none from the harness, so the add-on loads without it, as another mod would",
                "names " + string.Join(", ", types) + (wrong.Length > 0 ? "; from the harness, or from no loaded mod: " + string.Join(", ", wrong) : ""));
        }

        private void JiltedInGame(string when, ThoughtDef mood, ThoughtDef opinion)
        {
            ClearAll();
            Gain(mood, b, c, d);
            Gain(opinion, b, b, b);
            Check(Memories(a, mood).Count == 2 && Memories(a, opinion).Count == 0,
                "the add-on's event, " + when + ": three mood penalties from three people leave 2, and its opinion penalty is off",
                "mood: " + Describe(Memories(a, mood)) + "; opinion: " + Describe(Memories(a, opinion)));
            ClearAll();
        }

        // A page shorter than the settings window, too short for all the add-on scenario's events.
        private const float ShortPageHeight = 340f;

        // From GameComponentOnGUI, in addon with a window: the page with the add-on's events, in the settings window's
        // space, then in a shorter one.
        private void AddOnPageDraws()
        {
            addOnHeight = SettingsWindow.Draw(SettingsRect, Settings);
            addOnFitted = SettingsWindow.LastDrawFitted;
            addOnScrolled = SettingsWindow.LastDrawScrolled;
            addOnButtons = SettingsWindow.LastButtons.ToList();
            shortHeight = SettingsWindow.Draw(new Rect(SettingsRect.x, SettingsRect.y, SettingsRect.width, ShortPageHeight), Settings);
            shortFitted = SettingsWindow.LastDrawFitted;
            shortScrolled = SettingsWindow.LastDrawScrolled;
            shortButtons = SettingsWindow.LastButtons.ToList();
            AddOnBuffPageDraw();

            // The tooltip of the duration that the opinion side of `MLRTest_Spurned` leaves to its mood side, offered with the
            // game's debug view that shows every tooltip, as in TooltipChecks.
            string tip = SettingsWindow.CellTip(RomanceThoughts.Named("MLRTest_Spurned"), Settings, true, SettingsWindow.Duration) ?? "";
            int id = new TipSignal(tip).uniqueId;
            IDictionary activeTips = ActiveTips();
            activeTips.Remove(id);
            bool edges = DebugViewSettings.drawTooltipEdges;
            try
            {
                DebugViewSettings.drawTooltipEdges = true;
                SettingsWindow.Draw(SettingsRect, Settings);
                sharedTipShown = tip.Length > 0 && activeTips.Contains(id) ? 1 : 0;
            }
            finally
            {
                DebugViewSettings.drawTooltipEdges = edges;
            }

            // `MLRTest_Copycat` has no description and no thought the game has, so its name has no tooltip of its own. With
            // the name too long for the page, the tooltip gives the full name, and nothing after it.
            RomanceThought copycat = RomanceThoughts.Named("MLRTest_Copycat");
            string label = copycat.Def.label;
            try
            {
                copycat.Def.label = Repeated(label, 120);
                copycat.Def.ClearCachedData();
                string name = copycat.Label;
                int alone = new TipSignal(name).uniqueId, withBlankLines = new TipSignal(name + "\n\n").uniqueId;
                activeTips.Remove(alone);
                activeTips.Remove(withBlankLines);
                DebugViewSettings.drawTooltipEdges = true;
                SettingsWindow.Draw(SettingsRect, Settings);
                bareNameTip = "tooltip " + (SettingsWindow.EventTip(copycat).Length == 0 ? "empty" : "\"" + SettingsWindow.EventTip(copycat) + "\"") + ", page fitted "
                    + SettingsWindow.LastDrawFitted + ", the full name alone " + activeTips.Contains(alone) + ", with blank lines after " + activeTips.Contains(withBlankLines);
                bareNameTipShown = SettingsWindow.EventTip(copycat).Length == 0 && !SettingsWindow.LastDrawFitted && activeTips.Contains(alone) && !activeTips.Contains(withBlankLines);
            }
            finally
            {
                copycat.Def.label = label;
                copycat.Def.ClearCachedData();
                DebugViewSettings.drawTooltipEdges = edges;
            }
        }

        private void AddOnPageChecks()
        {
            int count = RomanceThoughts.Penalties.Count;
            int buttons = MoreOrLessRebuffSettings.AllPresets.Count + ButtonsPerEvent * count;
            List<string> keys = RomanceThoughts.Penalties.Select(t => t.key).ToList();
            int jilted = keys.IndexOf("MLRTest_Jilted"), snubbed = keys.IndexOf("MLRTest_Snubbed"), copycat = keys.IndexOf("MLRTest_Copycat"), spurned = keys.IndexOf("MLRTest_Spurned");
            static bool Drawn(List<Rect> drawn, int row, bool opinion, int column) =>
                drawn[ValueButton(row, opinion, column, false)] != default && drawn[ValueButton(row, opinion, column, true)] != default;
            static bool AllDrawn(List<Rect> drawn, int row, bool opinion) =>
                Drawn(drawn, row, opinion, SettingsWindow.Limit) && Drawn(drawn, row, opinion, SettingsWindow.Strength) && Drawn(drawn, row, opinion, SettingsWindow.Duration);
            static bool NoneDrawn(List<Rect> drawn, int row, bool opinion) =>
                Enumerable.Range(0, ButtonsPerEvent / 2).All(i => drawn[ValueButton(row, opinion, 0, false) + i] == default);
            if (!Check(drawException == null && addOnButtons != null && addOnButtons.Count == buttons && shortButtons != null && shortButtons.Count == buttons,
                "the page drew the presets' buttons and " + ButtonsPerEvent + " for each of the " + count + " events, in both sizes",
                drawException ?? (addOnButtons == null ? "not drawn" : addOnButtons.Count + " and " + (shortButtons?.Count ?? 0) + " buttons, not " + buttons)))
            {
                return;
            }
            // Rows that scroll can be out of sight below; across, every button must be in the page, and the rows' clear of the
            // scrollbar beside them.
            int presets = MoreOrLessRebuffSettings.AllPresets.Count;
            Rect[] outside = addOnButtons.Where((r, i) => r != default
                && !(r.xMin >= 0f && r.yMin >= 0f && r.xMax <= SettingsRect.width - (i < presets ? 0f : GenUI.ScrollBarWidth))).ToArray();
            Check(addOnHeight > 0f && addOnHeight <= SettingsRect.height && addOnFitted && addOnScrolled && outside.Length == 0,
                "with the add-on's " + (count - BuiltIns.Length) + " events, the page still fits the settings window, with every text in it, and its rows scroll, with every button clear of the scrollbar",
                "used " + addOnHeight + " of " + SettingsRect.height + ", fitted " + addOnFitted + ", scrolled " + addOnScrolled + ", buttons outside: " + string.Join(", ", outside));
            Check(AllDrawn(addOnButtons, jilted, false) && AllDrawn(addOnButtons, jilted, true) && AllDrawn(addOnButtons, snubbed, false) && NoneDrawn(addOnButtons, snubbed, true)
                && NoneDrawn(addOnButtons, copycat, false) && NoneDrawn(addOnButtons, copycat, true) && AllDrawn(addOnButtons, spurned, false)
                && Drawn(addOnButtons, spurned, true, SettingsWindow.Limit) && Drawn(addOnButtons, spurned, true, SettingsWindow.Strength)
                && addOnButtons[ValueButton(spurned, true, SettingsWindow.Duration, false)] == default && addOnButtons[ValueButton(spurned, true, SettingsWindow.Duration, true)] == default,
                "the page has [-] and [+] for each value of each thought an event sets, but for a duration another of its values sets, and none for a thought it has none of, leaves to another event, or the game doesn't have");
            Check(sharedTipShown == 1, "a duration that another value sets offers a tooltip that says so");
            Check(bareNameTipShown, "an event name cut short, with no description and no thought the game has, has the full name alone as its tooltip", bareNameTip);
            float[] moodX = Enumerable.Range(0, count).Where(row => Drawn(shortButtons, row, false, SettingsWindow.Limit)).Select(row => shortButtons[LimitButton(row, false, false)].x).Distinct().ToArray();
            Rect below = shortButtons[LimitButton(snubbed, false, false)];
            Check(shortHeight > 0f && shortHeight <= ShortPageHeight && shortFitted && shortScrolled && moodX.Length == 1 && below.yMin > ShortPageHeight,
                "in a space too short for every event, the page keeps to it, and its rows scroll in one column, the last ones out of sight",
                "used " + shortHeight + " of " + ShortPageHeight + ", fitted " + shortFitted + ", scrolled " + shortScrolled + ", mood [-] at x " + string.Join(", ", moodX) + ", "
                    + keys[snubbed] + "'s at y " + below.yMin);
            AddOnBuffPageChecks();
            if (addOnShot != null)
            {
                Check(File.Exists(addOnShot), "the screenshot of the settings window with the add-on's events was saved", addOnShot);
            }
        }

        // The limits of More or Less Rebuff's own six events' thoughts in the game.
        private void CheckLimits(string what, int[] mood, int[] opinion)
        {
            int[] gotMood = Enumerable.Range(0, BuiltIns.Length).Select(i => LiveMood(i).stackLimit).ToArray();
            int[] gotOpinion = Enumerable.Range(0, BuiltIns.Length).Select(i => LiveOpinion(i).stackLimitForSameOtherPawn).ToArray();
            Check(gotMood.SequenceEqual(mood) && gotOpinion.SequenceEqual(opinion), what + ": the thoughts' limits",
                "mood [" + string.Join(",", gotMood) + "], opinion [" + string.Join(",", gotOpinion) + "]");
        }

        // The strengths and durations of More or Less Rebuff's own events, as the checks list them: by event index, its mood strength,
        // mood duration, opinion strength and opinion duration (see MoodStrengthPart), each 100% but the ones given.
        private static int[][] Percents(params (int row, int part, int percent)[] changes)
        {
            int[][] percents = BuiltIns.Select(_ => Enumerable.Repeat(MoreOrLessRebuffSettings.DefaultPercent, PartNames.Length).ToArray()).ToArray();
            foreach ((int row, int part, int percent) in changes)
            {
                percents[row][part] = percent;
            }
            return percents;
        }

        // The strengths and durations PersistenceChecks saves, which the scenarios after main load.
        private static int[][] SavedPercents => Percents((Rebuffed, MoodStrengthPart, 50), (HadToRebuff, OpinionStrengthPart, 10), (BrokeUp, OpinionDurationPart, 150),
            (Divorced, MoodDurationPart, 10), (CheatedOn, MoodStrengthPart, 200));

        // The settings' strengths and durations of More or Less Rebuff's own events, as Percents lists them.
        internal static int[][] SettingsPercents(MoreOrLessRebuffSettings settings) => Enumerable.Range(0, BuiltIns.Length)
            .Select(i => new[] { settings.MoodStrength(i), settings.MoodDuration(i), settings.OpinionStrength(i), settings.OpinionDuration(i) }).ToArray();

        private static bool SamePercents(int[][] x, int[][] y) => x.Length == y.Length && x.Zip(y, (p, q) => p.SequenceEqual(q)).All(same => same);

        private static string PercentsText(int[][] percents)
        {
            string text = string.Join(", ", percents.SelectMany((p, i) => p.Select((percent, part) => (i, part, percent)))
                .Where(x => x.percent != MoreOrLessRebuffSettings.DefaultPercent).Select(x => BuiltIns[x.i] + " " + PartNames[x.part] + " " + x.percent + "%"));
            return text.Length > 0 ? text : "every strength and duration at 100%";
        }

        // What differs, in the thoughts the game uses now for More or Less Rebuff's own events, from the game's own values scaled by
        // the percentages; empty if nothing does.
        internal static string GameValuesWrong(int[][] percents)
        {
            List<string> wrong = new List<string>();
            for (int i = 0; i < BuiltIns.Length; i++)
            {
                ThoughtDef mood = LiveMood(i), opinion = LiveOpinion(i);
                Compare(BuiltIns[i] + "'s mood effect", mood.stages[0].baseMoodEffect, VanillaMoodEffect[i] * percents[i][MoodStrengthPart] / 100f);
                Compare(BuiltIns[i] + "'s mood days", mood.durationDays, VanillaMoodDays[i] * percents[i][MoodDurationPart] / 100f);
                Compare(BuiltIns[i] + "'s opinion offset", opinion.stages[0].baseOpinionOffset, VanillaOpinionOffset[i] * percents[i][OpinionStrengthPart] / 100f);
                Compare(BuiltIns[i] + "'s opinion days", opinion.durationDays, VanillaOpinionDays[i] * percents[i][OpinionDurationPart] / 100f);
            }
            return string.Join(", ", wrong);

            void Compare(string what, float value, float expected)
            {
                if (!Mathf.Approximately(value, expected))
                {
                    wrong.Add(what + " " + value + ", not " + expected);
                }
            }
        }

        // The strengths and durations of More or Less Rebuff's own events, in the settings and in the game's thoughts.
        private void CheckValues(string what, int[][] percents)
        {
            int[][] got = SettingsPercents(Settings);
            string wrong = GameValuesWrong(percents);
            Check(SamePercents(got, percents) && wrong.Length == 0, what + ": the strengths and durations, in the settings and the game",
                "settings: " + PercentsText(got) + "; expected " + PercentsText(percents) + (wrong.Length > 0 ? "; in the game: " + wrong : ""));
        }

        // The colonist gains the event's opinion penalty about b `times` times, each a tick after the one before; `expected` of
        // them should stay, the newest, and the opinion they add up to should follow the game's stacking.
        private void OpinionStacking(string when, int index, int times, int expected)
        {
            ThoughtDef def = LiveOpinion(index);
            ClearAll();
            Gain(def, b);
            float one = ((ISocialThought)Memories(a, def, b)[0]).OpinionOffset();
            ClearAll();
            for (int i = 0; i < times; i++)
            {
                foreach (Thought_Memory memory in Memories(a, def, b))
                {
                    memory.age++;
                }
                Gain(def, b);
            }
            List<Thought_Memory> left = Memories(a, def, b);
            int[] ages = left.Select(memory => memory.age).OrderBy(age => age).ToArray();
            float sum = 0f, factor = 1f;
            for (int i = 0; i < expected; i++)
            {
                sum += one * factor;
                factor *= def.stackedEffectMultiplier;
            }
            int opinion = left.Count > 0 ? a.needs.mood.thoughts.OpinionOffsetOfGroup((ISocialThought)left[0], b) : 0;
            Check(ages.SequenceEqual(Enumerable.Range(0, expected)) && opinion == Mathf.RoundToInt(sum),
                RomanceThoughts.Penalties[index].key + ": " + when + ", " + times + " opinion penalties about the same person leave " + expected + (expected < times ? ", the newest" : ""),
                "left " + left.Count + ", of ages " + string.Join(", ", ages) + ", opinion " + opinion + ", expected " + Mathf.RoundToInt(sum));
        }

        private void MakePawns()
        {
            Map map = Find.CurrentMap;
            List<ThoughtDef> defs = RomanceThoughts.All.SelectMany(t => new[] { t.MoodDef, t.OpinionDef }).Where(def => def != null).ToList();
            Pawn Make()
            {
                for (int attempt = 0; attempt < 20; attempt++)
                {
                    PawnGenerationRequest request = new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer,
                        forceGenerateNewPawn: true, canGeneratePawnRelations: false, allowPregnant: false, allowAddictions: false,
                        fixedBiologicalAge: 30f, fixedChronologicalAge: 30f);
                    Pawn p = PawnGenerator.GeneratePawn(request);
                    // A trait or gene can stop a pawn from getting a thought; such a pawn can't take part. With Way Better
                    // Romance, being asexual does for lovin'. The game looks at those only when asked to.
                    ThoughtDef missing = defs.FirstOrDefault(def => !ThoughtUtility.CanGetThought(p, def, checkIfNullified: true));
                    if (missing != null)
                    {
                        Log.Message(P + "skipped a colonist who can't get " + missing.defName + ": " + ThoughtUtility.ThoughtNullifiedMessage(p, missing));
                    }
                    else
                    {
                        GenSpawn.Spawn(p, CellFinder.RandomClosewalkCellNear(map.Center, map, 10), map);
                        return p;
                    }
                }
                throw new Exception("no generated colonist could get all the events' thoughts");
            }
            a = Make();
            b = Make();
            c = Make();
            d = Make();
            // Nicknames that load finds them by in the colony that save saves.
            Pawn[] pawns = { a, b, c, d };
            for (int i = 0; i < pawns.Length; i++)
            {
                NameTriple name = (NameTriple)pawns[i].Name;
                pawns[i].Name = new NameTriple(name.First, PawnNick(i), name.Last);
            }
            Log.Message(P + "pawns: " + string.Join(", ", pawns.Select(p => p.LabelShort)));
        }

        private static string PawnNick(int i) => "MLRTest" + (char)('A' + i);

        // load: the colonists that save made, in the colony it loaded.
        private void FindPawns()
        {
            Pawn[] pawns = Enumerable.Range(0, 4).Select(i => Find.CurrentMap.mapPawns.AllPawns.FirstOrDefault(p => p.Name is NameTriple name && name.Nick == PawnNick(i))).ToArray();
            if (!Check(pawns.All(p => p != null), "the loaded colony has the four colonists the save scenario made",
                "found " + string.Join(", ", pawns.Select((p, i) => PawnNick(i) + (p == null ? " missing" : "")))))
            {
                throw new Exception("the loaded colony doesn't have the save scenario's colonists");
            }
            a = pawns[0];
            b = pawns[1];
            c = pawns[2];
            d = pawns[3];
        }

        // The colonist gains the Rebuffed event's opinion penalty from b twice, which as in the game also gives its
        // mood penalty about b each time, then its mood penalty from c and d, at a strength of 50%, with limits of 3
        // and 2. So they keep three mood penalties, one about each person, and two opinion ones about b. Then the
        // strengths change, to 200% for mood and 150% for opinion, the settings are written, and the colony is saved,
        // with each penalty at an age of its own. load checks it.
        private void SaveChecks()
        {
            RomanceThought t = RomanceThoughts.Penalties[Rebuffed];
            RestoreStored(NoneStored());
            Settings.SetMoodLimit(Rebuffed, SaveMoodLimit);
            Settings.SetOpinionLimit(Rebuffed, SaveOpinionLimit);
            Settings.SetMoodStrength(Rebuffed, GainStrength);
            Settings.SetOpinionStrength(Rebuffed, GainStrength);
            RomanceThought lovin = RomanceThoughts.Buffs[GotSomeLovin];
            Settings.SetOpinionLimit(lovin, SaveLovinLimit);
            Settings.SetMoodStrength(lovin, GainStrength);
            Settings.SetOpinionStrength(lovin, GainStrength);
            RomanceThoughts.Apply(Settings);
            ClearAll();
            Gain(t.OpinionDef, b, b);
            Gain(t.MoodDef, c, d);
            GainLovin(b, true);
            GainLovin(c, false);
            List<Thought_Memory> mood = Memories(a, t.MoodDef), opinion = Memories(a, t.OpinionDef, b);
            Pawn[] about = { b, c, d };
            bool gained = mood.Count == 3 && about.All(p => mood.Count(m => m.otherPawn == p) == 1) && opinion.Count == 2
                && opinion.All(m => Mathf.Approximately(((Thought_MemorySocial)m).opinionOffset, RomanceThoughts.Scaled(VanillaOpinionOffset[Rebuffed], GainStrength)));
            Check(gained, "before saving, the colonist has three mood penalties, from three people, and two opinion penalties about b, at 50%",
                "mood: " + Describe(mood) + "; opinion: " + string.Join(", ", opinion.Select(m => ((Thought_MemorySocial)m).opinionOffset)));
            Thought_Memory[] buffs = new[] { b, c }.Select(p => Memories(a, lovin.MoodDef, p).SingleOrDefault()).ToArray();
            bool buffsGained = buffs.All(m => m is Thought_MemorySocial social && Mathf.Approximately(social.opinionOffset, RomanceThoughts.Scaled(GameBuffs[GotSomeLovin].Opinion, GainStrength)));
            Check(buffsGained, "and the buff of lovin' with b, who took a love enhancer, and with c, who didn't, at 50%", Describe(Memories(a, lovin.MoodDef)));
            if (!gained || !buffsGained)
            {
                return;
            }
            for (int i = 0; i < about.Length; i++)
            {
                mood.First(m => m.otherPawn == about[i]).age = SavedMoodAges[i];
            }
            for (int i = 0; i < opinion.Count; i++)
            {
                opinion[i].age = SavedOpinionAges[i];
            }
            for (int i = 0; i < buffs.Length; i++)
            {
                buffs[i].age = SavedLovinAges[i];
            }

            Settings.SetMoodStrength(Rebuffed, SavedMoodStrength);
            Settings.SetOpinionStrength(Rebuffed, SavedOpinionStrength);
            Settings.SetMoodStrength(lovin, SavedMoodStrength);
            Settings.SetOpinionStrength(lovin, SavedOpinionStrength);
            RomanceThoughts.Apply(Settings);
            LoadedModManager.GetMod<MoreOrLessRebuffMod>().WriteSettings();
            string path = GenFilePaths.FilePathForSavedGame(SaveName);
            GameDataSaveLoader.SaveGame(SaveName);
            Check(File.Exists(path), "the colony is saved, with the strengths changed after the colonist gained the penalties and buffs", path);
        }

        // After a restart, with the colony that save saved loaded, the settings it wrote apply, and the colonist has
        // the same penalties, about the same people and as old as when saved. The mood penalties follow the strength
        // set after the colonist gained them, but the opinion penalties keep the strength they were gained with, which
        // the save holds. A new one gets the current strengths, and the limits hold.
        private void LoadChecks()
        {
            Check(MLRSaveLoad.LoadedAtMenu, "the colony was loaded from the main menu, with no game running");
            RomanceThought t = RomanceThoughts.Penalties[Rebuffed];
            ThoughtDef moodDef = t.MoodDef, opinionDef = t.OpinionDef;
            float moodEffect = RomanceThoughts.Scaled(VanillaMoodEffect[Rebuffed], SavedMoodStrength);
            float opinionNow = RomanceThoughts.Scaled(VanillaOpinionOffset[Rebuffed], SavedOpinionStrength);
            float opinionGained = RomanceThoughts.Scaled(VanillaOpinionOffset[Rebuffed], GainStrength);
            Check(Settings.MoodLimit(Rebuffed) == SaveMoodLimit && Settings.OpinionLimit(Rebuffed) == SaveOpinionLimit && Settings.MoodStrength(Rebuffed) == SavedMoodStrength
                && Settings.OpinionStrength(Rebuffed) == SavedOpinionStrength && moodDef.stackLimit == SaveMoodLimit && opinionDef.stackLimitForSameOtherPawn == SaveOpinionLimit
                && Mathf.Approximately(moodDef.stages[0].baseMoodEffect, moodEffect) && Mathf.Approximately(opinionDef.stages[0].baseOpinionOffset, opinionNow),
                "after a restart, with the colony loaded, the settings that the save scenario wrote apply: limits of 3 and 2, a mood strength of 200% and an opinion strength of 150%",
                "settings " + Settings.MoodLimit(Rebuffed) + "/" + Settings.OpinionLimit(Rebuffed) + ", " + Settings.MoodStrength(Rebuffed) + "%/" + Settings.OpinionStrength(Rebuffed)
                    + "%; game " + moodDef.stackLimit + "/" + opinionDef.stackLimitForSameOtherPawn + ", " + moodDef.stages[0].baseMoodEffect + "/" + opinionDef.stages[0].baseOpinionOffset);

            Pawn[] about = { b, c, d };
            List<Thought_Memory> mood = Memories(a, moodDef);
            Thought_Memory[] byPerson = about.Select(p => mood.FirstOrDefault(m => m.otherPawn == p)).ToArray();
            Check(mood.Count == 3 && byPerson.All(m => m != null) && byPerson.Select((m, i) => AgeKept(m, SavedMoodAges[i])).All(x => x),
                "the loaded colonist has the three mood penalties, about the same people, as old as when saved",
                Describe(mood) + "; ages " + string.Join(", ", mood.Select(m => m.age)));
            float[] moodOffsets = mood.Select(m => m.MoodOffset()).ToArray();
            Check(moodOffsets.Length == 3 && moodOffsets.All(x => Mathf.Approximately(x, moodEffect)),
                "they follow the mood strength set after the colonist gained them, 200%: " + moodEffect + " each",
                "[" + string.Join(", ", moodOffsets) + "]");

            List<Thought_Memory> opinion = Memories(a, opinionDef, b).OrderBy(m => m.age).ToList();
            float[] opinionOffsets = opinion.Select(m => ((Thought_MemorySocial)m).opinionOffset).ToArray();
            Check(opinion.Count == 2 && opinionOffsets.All(x => Mathf.Approximately(x, opinionGained)) && AgeKept(opinion[0], SavedOpinionAges[0]) && AgeKept(opinion[1], SavedOpinionAges[1]),
                "the two opinion penalties about b keep the strength they were gained with, 50%: -5 each, though the setting is now 150%, and their ages",
                "[" + string.Join(", ", opinionOffsets) + "]; ages " + string.Join(", ", opinion.Select(m => m.age)));

            // Another rebuff by b: its opinion penalty, which also gives its mood penalty about b.
            Gain(opinionDef, b);
            opinion = Memories(a, opinionDef, b).OrderBy(m => m.age).ToList();
            opinionOffsets = opinion.Select(m => ((Thought_MemorySocial)m).opinionOffset).ToArray();
            mood = Memories(a, moodDef);
            Check(opinion.Count == 2 && Mathf.Approximately(opinionOffsets[0], opinionNow) && Mathf.Approximately(opinionOffsets[1], opinionGained)
                && mood.Count == 3 && mood.Count(m => m.otherPawn == b) == 2 && mood.All(m => m.otherPawn != d),
                "another rebuff by b gives an opinion penalty at the current strength, 150%: -15, and a mood penalty, and with the limits of 2 and 3, the oldest of each goes, for mood the one about d",
                "opinion, newest first: [" + string.Join(", ", opinionOffsets) + "]; mood: " + Describe(mood));
            LoadedBuffChecks();
        }

        private static bool AgeKept(Thought_Memory m, int saved) => m.age >= saved && m.age <= saved + LoadTicksAllowed;

        // The same for the buff of lovin', whose one thought gives mood and opinion. The save also keeps how much stronger a love
        // enhancer made the mood about b.
        private void LoadedBuffChecks()
        {
            RomanceThought lovin = RomanceThoughts.Buffs[GotSomeLovin];
            GameBuff game = GameBuffs[GotSomeLovin];
            CheckBuffs("as the save scenario wrote them", BuffsLike((GotSomeLovin,
                s => s with { OpinionLimit = SaveLovinLimit, MoodStrength = SavedMoodStrength, OpinionStrength = SavedOpinionStrength })));
            float mood = RomanceThoughts.Scaled(game.Mood, SavedMoodStrength), opinionNow = RomanceThoughts.Scaled(game.Opinion, SavedOpinionStrength);
            float opinionGained = RomanceThoughts.Scaled(game.Opinion, GainStrength);
            // Whether the colonist has one such buff about each of the two, with this opinion and mood.
            bool Has(Pawn about, float opinion, float moodFactor, int age, out string detail)
            {
                List<Thought_Memory> memories = Memories(a, lovin.MoodDef, about);
                detail = "about " + about.LabelShort + ": " + string.Join(", ", memories.Select(m => "mood " + m.MoodOffset() + ", opinion " + (m as Thought_MemorySocial)?.opinionOffset + ", age " + m.age));
                return memories.Count == 1 && memories[0] is Thought_MemorySocial only && Mathf.Approximately(only.MoodOffset(), mood * moodFactor)
                    && Mathf.Approximately(only.opinionOffset, opinion) && AgeKept(only, age);
            }
            bool withB = Has(b, opinionGained, EnhancerFactor, SavedLovinAges[0], out string detailB), withC = Has(c, opinionGained, 1f, SavedLovinAges[1], out string detailC);
            Check(withB && withC,
                "the loaded colonist has the buffs of lovin' with b and c, as old as when saved: the mood follows the strength set after, 200%, b's with the love enhancer's half more, and the opinion keeps the 50% it was gained with",
                detailB + "; " + detailC);
            GainLovin(b, false);
            bool newB = Has(b, opinionNow, 1f, 0, out detailB), sameC = Has(c, opinionGained, 1f, SavedLovinAges[1], out detailC);
            Check(newB && sameC, "lovin' with b again gives the buff at the current strengths, and with a limit of 1 about the same person, the older one about b goes, while c's stays",
                detailB + "; " + detailC);
        }

        private void ClearAll()
        {
            foreach (ThoughtDef def in RomanceThoughts.All.SelectMany(t => new[] { t.MoodDef, t.OpinionDef }).Where(def => def != null))
            {
                a.needs.mood.thoughts.memories.RemoveMemoriesOfDef(def);
            }
        }

        // A memory of the thought in the given stage, about the other pawn.
        private void GainStage(ThoughtDef def, int stage, Pawn other) => a.needs.mood.thoughts.memories.TryGainMemory(ThoughtMaker.MakeThought(def, stage), other);

        private void Gain(ThoughtDef def, params Pawn[] others)
        {
            foreach (Pawn other in others)
            {
                a.needs.mood.thoughts.memories.TryGainMemory(def, other);
            }
        }

        private static List<Thought_Memory> Memories(Pawn p, ThoughtDef def, Pawn about = null) =>
            p.needs.mood.thoughts.memories.Memories.Where(m => m.def == def && (about == null || m.otherPawn == about)).ToList();

        private static float MoodOffsetOf(Pawn p, ThoughtDef def)
        {
            List<Thought> groups = new List<Thought>();
            p.needs.mood.thoughts.GetDistinctMoodThoughtGroups(groups);
            return groups.Where(g => g.def == def).Sum(g => p.needs.mood.thoughts.MoodOffsetOfGroup(g));
        }

        private static string Describe(List<Thought_Memory> memories) =>
            memories.Count + " left: " + string.Join(", ", memories.Select(m => "about " + (m.otherPawn?.LabelShort ?? "nobody")));

        internal static string SettingsPath()
        {
            MoreOrLessRebuffMod mod = LoadedModManager.GetMod<MoreOrLessRebuffMod>();
            return Path.Combine(GenFilePaths.ConfigFolderPath, GenText.SanitizeFilename("Mod_" + mod.Content.FolderName + "_" + mod.GetType().Name + ".xml"));
        }

        private bool Check(bool ok, string what, string detail = null) =>
            testChecks.Check(ok, what, string.IsNullOrEmpty(detail) ? null : detail);

        // For the shared checks, which return what is wrong.
        private void CheckNone(List<string> problems, string what) => Check(problems.Count == 0, what, string.Join("; ", problems));

        private void Finish(string abortReason)
        {
            testChecks.Finish(scenario, abortReason, runLog.ErrorCount, pass => TestBatch.ResultId("mlrtest", pass));
            step = 10;
            frames = 0;
        }
    }

    /// <summary>
    /// For the add-on scenarios: a def extension that the harness's own patch gives the root ThingCategoryDef, whose
    /// resolver the game runs before any other def's in a load, More or Less Rebuff's own included. The patch is the harness's,
    /// not the test add-on's, which must load without the harness. In every load with -mlrtest, it looks at More or Less
    /// Rebuff's events once the load is done, before More or Less Rebuff's own work after it (see <see cref="LoadEnds"/>). For
    /// -mlrtest=addon, armed by MLRTestComponent.StartHotReload, it also applies the settings it is given in the hot
    /// reload that follows, and records what it saw: MLRTestComponent.HotReloadChecks checks them.
    /// </summary>
    public class HotReloadProbe : DefModExtension
    {
        /// <summary>
        /// For each load, startup's first: whether the events that More or Less Rebuff gave as the load ended, before it applied
        /// its settings, held the thoughts the game had just loaded, as another mod's code run then would see them, and
        /// what they held. MLRTestComponent.AddOnLanguageChecks checks the one after a change of language.
        /// </summary>
        public static List<(bool Current, string Detail)> LoadEnds { get; } = new List<(bool, string)>();

        /// <summary>The Rebuffed event's mood strength and duration in those settings.</summary>
        public const int MoodStrength = 40, MoodDuration = 50;

        /// <summary>The settings to apply in the next load; cleared once applied.</summary>
        public static MoreOrLessRebuffSettings Armed { get; set; }

        /// <summary>Whether it applied them; whether the game was loaded then, by PlayDataLoader.Loaded.</summary>
        public static bool Ran { get; private set; }
        public static bool GameLoaded { get; private set; }

        /// <summary>How many days the Rebuffed mood thought lasted just before applying them, and just after.</summary>
        public static float DaysBefore { get; private set; }
        public static float DaysAfter { get; private set; }

        public override void ResolveReferences(Def parentDef)
        {
            base.ResolveReferences(parentDef);
            // Like the rest of the harness, nothing without -mlrtest.
            if (!GenCommandLine.TryGetCommandLineArg("mlrtest", out _))
            {
                return;
            }
            // Once the load is done, with the game loaded, and before More or Less Rebuff's own work after it, which comes from a
            // callback that its def's resolver, after this one, queues behind this.
            LongEventHandler.ExecuteWhenFinished(() => LoadEnds.Add(EventsCurrent()));
            MoreOrLessRebuffSettings settings = Armed;
            if (settings == null)
            {
                return;
            }
            Armed = null;
            ThoughtDef mood = DefDatabase<ThoughtDef>.GetNamed("RebuffedMyRomanceAttemptMood");
            GameLoaded = PlayDataLoader.Loaded;
            DaysBefore = mood.durationDays;
            Log.Message("[MLRTEST] applying settings from a def's resolver during the hot reload");
            RomanceThoughts.Apply(settings);
            DaysAfter = mood.durationDays;
            Ran = true;
        }

        // Whether More or Less Rebuff's events hold the thoughts the game has now: for a side the event sets, the one it names,
        // or none if the game has none.
        private static (bool, string) EventsCurrent()
        {
            static ThoughtDef Live(string name) => name == null ? null : DefDatabase<ThoughtDef>.GetNamedSilentFail(name);
            IReadOnlyList<RomanceThought> events = RomanceThoughts.All;
            string[] old = events.Where(t => t.MoodDef != Live(t.moodDefName) || t.OpinionDef != Live(t.opinionDefName)).Select(t => t.key).ToArray();
            return (events.Count > 0 && old.Length == 0, events.Count + " events" + (old.Length == 0 ? "" : ", with old thoughts: " + string.Join(", ", old)));
        }
    }

    /// <summary>
    /// The harness's first code in a launch, and an early caller, as another mod could be. First it logs the start line,
    /// "[MLRTEST] start scenario=... run=... mods=... moreorlessrebuff=...", with the -mlrtestrun ID, the mods the game
    /// runs and where it loaded More or Less Rebuff's DLL from: the runner waits for it to know that the harness started, and
    /// checks the rest. Then it asks More or Less Rebuff for the thoughts while the game creates mods, before it has
    /// loaded any defs. The startup checks then find the thoughts and no warnings from More or Less Rebuff. In addon-off,
    /// it also applies settings of its own then: MLRTestComponent.ConstructorApplyChecks checks what More or Less Rebuff
    /// makes of them.
    /// </summary>
    public class MLRTestMod : Mod
    {
        /// <summary>The limits and mood strength of the Rebuffed event in those settings: none is the game's own or the default.</summary>
        public const int MoodLimit = 8, OpinionLimit = 3, MoodStrength = 30;

        internal static void LogStart(string scenario)
        {
            TestLog.Start("[MLRTEST] ", scenario, TestBatch.RunId("mlrtest"), "moreorlessrebuff", "MoreOrLessRebuff");
        }

        public MLRTestMod(ModContentPack content) : base(content)
        {
            if (!GenCommandLine.TryGetCommandLineArg("mlrtest", out string scenario))
            {
                return;
            }
            LogStart(scenario);
            Log.Message("[MLRTEST] asking More or Less Rebuff for the thoughts before the game has loaded its defs");
            RomanceThoughts.FindDefs();
            if (scenario == "addon-off")
            {
                // The events aren't made yet, so the settings name Rebuffed through one made here, with its key.
                MoreOrLessRebuffSettings settings = new MoreOrLessRebuffSettings();
                RomanceThought rebuffed = new RomanceThought(new RomanceEventDef { defName = "Rebuffed" }, null, null, MoreOrLessRebuffSettings.Vanilla, MoreOrLessRebuffSettings.Vanilla);
                settings.SetMoodLimit(rebuffed, MoodLimit);
                settings.SetOpinionLimit(rebuffed, OpinionLimit);
                settings.SetMoodStrength(rebuffed, MoodStrength);
                Log.Message("[MLRTEST] applying settings of its own before the game has loaded its defs, as another mod's constructor can");
                RomanceThoughts.Apply(settings);
            }
        }
    }

    /// <summary>
    /// For -mlrtest=main: changes the Rebuffed thoughts late in startup, as another mod's startup code can: the mood
    /// thought's limit and effect in a callback it defers with ExecuteWhenFinished, the opinion thought's limit and
    /// duration in a long event it queues. Both run after every mod's startup code. MLRTestComponent.LateChangeChecks
    /// checks what More or Less Rebuff makes of them.
    /// </summary>
    [StaticConstructorOnStartup]
    public static class MLRLateChange
    {
        /// <summary>Limits that are neither the game's own nor ones the default settings give.</summary>
        public const int Mood = 7, Opinion = 6;

        /// <summary>A mood effect and an opinion duration that aren't the game's own.</summary>
        public const float MoodEffect = -7f, OpinionDays = 12f;

        static MLRLateChange()
        {
            if (!GenCommandLine.TryGetCommandLineArg("mlrtest", out string scenario) || scenario != "main")
            {
                return;
            }
            RomanceThought t = RomanceThoughts.Penalties[MLRTestComponent.Rebuffed];
            ThoughtDef mood = DefDatabase<ThoughtDef>.GetNamed(t.moodDefName), opinion = DefDatabase<ThoughtDef>.GetNamed(t.opinionDefName);
            Log.Message("[MLRTEST] changing " + t.key + "'s thoughts late in startup, as another mod's startup code can");
            LongEventHandler.ExecuteWhenFinished(() =>
            {
                mood.stackLimit = Mood;
                mood.stages[0].baseMoodEffect = MoodEffect;
            });
            LongEventHandler.QueueLongEvent(() =>
            {
                opinion.stackLimitForSameOtherPawn = Opinion;
                opinion.durationDays = OpinionDays;
            }, null, false, null);
        }
    }

    /// <summary>
    /// For -mlrtest=reload: applies More or Less Rebuff's settings during startup, as an add-on's startup code can, before the mod
    /// has recorded the game's values for this load. The saved settings from main, whose strengths and durations aren't
    /// all 100%, must still be applied once, to the game's own values: see MLRTestComponent.StartupApplyChecks.
    /// </summary>
    [StaticConstructorOnStartup]
    public static class MLRStartupApply
    {
        static MLRStartupApply()
        {
            if (!GenCommandLine.TryGetCommandLineArg("mlrtest", out string scenario) || scenario != "reload")
            {
                return;
            }
            Log.Message("[MLRTEST] applying More or Less Rebuff's settings during startup, as an add-on's startup code can");
            RomanceThoughts.Apply(MoreOrLessRebuffMod.Settings);
        }
    }

    /// <summary>
    /// For -mlrtest=language, which starts the game without -quicktest, so it stops at the main menu. It changes the
    /// language to the one in use twice, as choosing it in the options would: the game clears all its defs and loads them
    /// again, without restarting. First as the game finishes loading, before More or Less Rebuff has applied its settings, then at
    /// the main menu once it has, as a player can (the game allows it only there). A few seconds later it starts a quick
    /// test game, where MLRTestComponent checks.
    /// </summary>
    [StaticConstructorOnStartup]
    public static class MLRLanguageSwitch
    {
        /// <summary>The penalties' and buffs' thoughts that the game loaded at startup.</summary>
        public static ThoughtDef[] DefsBefore { get; }

        /// <summary>The thoughts the mod held at the main menu, before the second change of language.</summary>
        public static ThoughtDef[] DefsAtMenu { get; private set; }

        /// <summary>
        /// Whether, at the main menu before the second change, the mod held the thoughts the game had loaded, with the
        /// settings' limits, strengths and durations; <see cref="MenuDetail"/> says what it held.
        /// </summary>
        public static bool ReadyAtMenu { get; private set; }

        public static string MenuDetail { get; private set; } = "not checked";

        /// <summary>Whether the game in progress was started after the changes of language.</summary>
        public static bool Switched { get; private set; }

        /// <summary>
        /// german: the labels of the mod's own penalties' and buffs' thoughts (see <see cref="MLRTestComponent.OwnLabels"/>),
        /// before the change.
        /// </summary>
        public static string[] LabelsBefore { get; private set; }

        private static string scenario;

        /// <summary>
        /// Whether the change at the main menu came with no game running, as a player's must: with -quicktest, the game
        /// would have started one first.
        /// </summary>
        public static bool NoGameAtMenu { get; private set; }

        private static int menuChecks;

        private static byte[] originalSettings;

        internal static void BeginGerman()
        {
            scenario = "german";
            MLRTestMod.LogStart(scenario);
            if (LanguageDatabase.activeLanguage != LanguageDatabase.defaultLanguage
                || !File.ReadAllBytes(MLRTestComponent.SettingsPath()).SequenceEqual(originalSettings))
                throw new InvalidOperationException("Expected English and the unchanged settings from main");
            menuChecks = 0;
            Switched = ReadyAtMenu = NoGameAtMenu = false;
            DefsAtMenu = null;
            LabelsBefore = null;
            LongEventHandler.QueueLongEvent(Wait(5f), "LoadingLongEvent");
            LongEventHandler.QueueLongEvent(SwitchAtMenu, "LoadingLongEvent", false, null);
        }

        static MLRLanguageSwitch()
        {
            if (!GenCommandLine.TryGetCommandLineArg("mlrtest", out scenario) || (scenario != "language" && scenario != "addon-language" && scenario != "german"))
            {
                return;
            }
            if (scenario == "addon-language" || scenario == "german")
            {
                // Only the change at the main menu, once startup is done: for german, to German.
                LongEventHandler.QueueLongEvent(Wait(5f), "LoadingLongEvent");
                LongEventHandler.QueueLongEvent(SwitchAtMenu, "LoadingLongEvent", false, null);
                return;
            }
            if (GenCommandLine.TryGetCommandLineArg("mlrtestnext", out _))
            {
                originalSettings = File.ReadAllBytes(MLRTestComponent.SettingsPath());
            }
            DefsBefore = MLRTestComponent.GameThoughts();
            Log.Message("[MLRTEST] changing the language to " + LanguageDatabase.activeLanguage.folderName + " again during startup, which reloads the game's defs");
            // Queues the reload. The game runs events in order, so the ones below wait for it.
            LanguageDatabase.SelectLanguage(LanguageDatabase.activeLanguage);
            // Starting the game the moment the reload ended once stopped RimWorld 1.7's engine with a fatal error ("stalled
            // cross-thread pipe"). A player can't start one that quickly, and a few seconds at the menu avoided it.
            LongEventHandler.QueueLongEvent(Wait(5f), "LoadingLongEvent");
            LongEventHandler.QueueLongEvent(SwitchAtMenu, "LoadingLongEvent", false, null);
        }

        // At the main menu, once startup is done: More or Less Rebuff applies its settings in a long event it queues after the
        // ones above, so until it has, this queues itself again, behind it. Then this changes the language once more,
        // and starts the game a few seconds later.
        private static void SwitchAtMenu()
        {
            menuChecks++;
            bool ready = ModReady(out string held);
            if (!ready && menuChecks < 20)
            {
                LongEventHandler.QueueLongEvent(SwitchAtMenu, "LoadingLongEvent", false, null);
                return;
            }
            ReadyAtMenu = ready;
            NoGameAtMenu = GenScene.InEntryScene && Current.Game == null;
            MenuDetail = "on check " + menuChecks + ", mood/opinion limits: " + held;
            DefsAtMenu = RomanceThoughts.All.SelectMany(t => new[] { t.MoodDef, t.OpinionDef }).Where(def => def != null).ToArray();
            LabelsBefore = MLRTestComponent.OwnLabels();
            Log.Message("[MLRTEST] at the main menu, the mod holds the thoughts " + MenuDetail);
            LoadedLanguage language = LanguageDatabase.activeLanguage;
            if (scenario == "german")
            {
                // GermanChecks fails if the game has no German.
                language = LanguageDatabase.AllLoadedLanguages.FirstOrDefault(l => l.LegacyFolderName == "German") ?? language;
            }
            Log.Message("[MLRTEST] changing the language to " + language.folderName + (language == LanguageDatabase.activeLanguage ? " again" : "")
                + " at the main menu, which reloads the game's defs");
            LanguageDatabase.SelectLanguage(language);
            LongEventHandler.QueueLongEvent(Wait(5f), "LoadingLongEvent");
            LongEventHandler.QueueLongEvent(() =>
            {
                Switched = true;
                Root_Play.SetupForQuickTestPlay();
                PageUtility.InitGameStart();
            }, "GeneratingMap", doAsynchronously: true, StartFailed);
        }

        // A failed quick start never reaches the GameComponent. The game logs the exception on the worker thread.
        // Report the failure and quit on the main thread instead of waiting at the menu for the runner's timeout.
        private static void StartFailed(Exception error)
        {
            LongEventHandler.ExecuteWhenFinished(() =>
            {
                MethodBase site = error.TargetSite;
                string where = site?.DeclaringType == null ? "" : " in " + site.DeclaringType.FullName + "." + site.Name;
                Log.Message(TestChecks.Abort("[MLRTEST] ", scenario,
                    "starting the game after the language change threw " + error.GetType().Name + where, TestLogMark.FromStart.ErrorCount));
                Root.Shutdown();
            });
            GameAndMapInitExceptionHandlers.ErrorWhileGeneratingMap(error);
        }

        // Whether the mod holds the thoughts the game has loaded, and has given them the settings' limits, strengths and
        // durations.
        internal static bool ModReady(out string held)
        {
            MoreOrLessRebuffSettings settings = MoreOrLessRebuffMod.Settings;
            bool ready = settings != null;
            StringBuilder text = new StringBuilder();
            for (int i = 0; i < RomanceThoughts.All.Count; i++)
            {
                // The add-on's events can name no thought, or one the game doesn't have: then the event must hold none.
                RomanceThought t = RomanceThoughts.All[i];
                ThoughtDef mood = t.moodDefName == null ? null : DefDatabase<ThoughtDef>.GetNamedSilentFail(t.moodDefName);
                ThoughtDef opinion = t.opinionDefName == null ? null : DefDatabase<ThoughtDef>.GetNamedSilentFail(t.opinionDefName);
                bool current = t.MoodDef == mood && t.OpinionDef == opinion;
                ready &= current && settings != null && (mood == null || mood.stackLimit == settings.MoodLimit(t))
                    && (opinion == null || opinion.stackLimitForSameOtherPawn == settings.OpinionLimit(t));
                text.Append(i == 0 ? "" : ", ").Append(t.key)
                    .Append(current ? " " + (mood?.stackLimit.ToString(CultureInfo.InvariantCulture) ?? "-") + "/" + (opinion?.stackLimitForSameOtherPawn.ToString(CultureInfo.InvariantCulture) ?? "-") : " not the game's thoughts");
            }
            if (ready)
            {
                string wrong = string.Join("; ", new[] { MLRTestComponent.GameValuesWrong(MLRTestComponent.SettingsPercents(settings)), MLRTestComponent.GameBuffsWrong() }
                    .Where(problem => problem.Length > 0));
                ready = wrong.Length == 0;
                text.Append(ready ? "; strengths and durations as the settings give them" : "; " + wrong);
            }
            held = text.ToString();
            return ready;
        }

        private static IEnumerable Wait(float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until)
            {
                yield return null;
            }
        }
    }

    /// <summary>
    /// For -mlrtest=load, which starts the game without -quicktest, so it stops at the main menu. Once More or Less Rebuff has
    /// applied the settings file that the save scenario wrote, it loads the colony that scenario saved, as a player
    /// would after a restart, where MLRTestComponent checks.
    /// </summary>
    [StaticConstructorOnStartup]
    public static class MLRSaveLoad
    {
        /// <summary>
        /// Whether the harness loaded the colony from the main menu, with no game running, as after a restart: with
        /// -quicktest, the game would have started one first.
        /// </summary>
        public static bool LoadedAtMenu { get; private set; }

        private static int menuChecks;

        static MLRSaveLoad()
        {
            if (GenCommandLine.TryGetCommandLineArg("mlrtest", out string scenario) && scenario == "load")
            {
                LongEventHandler.QueueLongEvent(LoadAtMenu, "LoadingLongEvent", false, null);
            }
        }

        // At the main menu: More or Less Rebuff applies its settings in a long event of its own, so until it has, this queues
        // itself again, behind it.
        private static void LoadAtMenu()
        {
            menuChecks++;
            if (!MLRLanguageSwitch.ModReady(out string held) && menuChecks < 20)
            {
                LongEventHandler.QueueLongEvent(LoadAtMenu, "LoadingLongEvent", false, null);
                return;
            }
            string path = GenFilePaths.FilePathForSavedGame(MLRTestComponent.SaveName);
            if (!File.Exists(path))
            {
                Log.Error(TestChecks.Abort("[MLRTEST] ", "load", "no colony saved at " + path + "; the save scenario saves it", 1));
                Root.Shutdown();
                return;
            }
            LoadedAtMenu = GenScene.InEntryScene && Current.Game == null;
            Log.Message("[MLRTEST] at the main menu, the mod holds " + held + "; loading the colony " + MLRTestComponent.SaveName);
            GameDataSaveLoader.LoadGame(MLRTestComponent.SaveName);
        }
    }

    /// <summary>
    /// For the add-on scenarios: reads the mod's events as the game starts, as another mod's startup code can, before More or
    /// Less Rebuff applies its settings. The mod must still warn of each of the add-on's mistakes only once.
    /// </summary>
    [StaticConstructorOnStartup]
    public static class MLREarlyReader
    {
        static MLREarlyReader()
        {
            if (GenCommandLine.TryGetCommandLineArg("mlrtest", out string scenario) && scenario.StartsWith("addon", StringComparison.Ordinal))
            {
                Log.Message("[MLRTEST] reading More or Less Rebuff's events during startup: " + RomanceThoughts.All.Count + " events");
            }
        }
    }

    /// <summary>
    /// The settings by an event's index in RomanceThoughts.Penalties, as the checks name events. The mod's own methods take the
    /// event: its index can change when the game loads its defs again.
    /// </summary>
    internal static class SettingsByIndex
    {
        public static int MoodLimit(this MoreOrLessRebuffSettings settings, int i) => settings.MoodLimit(RomanceThoughts.Penalties[i]);

        public static int OpinionLimit(this MoreOrLessRebuffSettings settings, int i) => settings.OpinionLimit(RomanceThoughts.Penalties[i]);

        public static void SetMoodLimit(this MoreOrLessRebuffSettings settings, int i, int limit) => settings.SetMoodLimit(RomanceThoughts.Penalties[i], limit);

        public static void SetOpinionLimit(this MoreOrLessRebuffSettings settings, int i, int limit) => settings.SetOpinionLimit(RomanceThoughts.Penalties[i], limit);

        public static int MoodStrength(this MoreOrLessRebuffSettings settings, int i) => settings.MoodStrength(RomanceThoughts.Penalties[i]);

        public static int OpinionStrength(this MoreOrLessRebuffSettings settings, int i) => settings.OpinionStrength(RomanceThoughts.Penalties[i]);

        public static int MoodDuration(this MoreOrLessRebuffSettings settings, int i) => settings.MoodDuration(RomanceThoughts.Penalties[i]);

        public static int OpinionDuration(this MoreOrLessRebuffSettings settings, int i) => settings.OpinionDuration(RomanceThoughts.Penalties[i]);

        public static void SetMoodStrength(this MoreOrLessRebuffSettings settings, int i, int percent) => settings.SetMoodStrength(RomanceThoughts.Penalties[i], percent);

        public static void SetOpinionStrength(this MoreOrLessRebuffSettings settings, int i, int percent) => settings.SetOpinionStrength(RomanceThoughts.Penalties[i], percent);

        public static void SetMoodDuration(this MoreOrLessRebuffSettings settings, int i, int percent) => settings.SetMoodDuration(RomanceThoughts.Penalties[i], percent);

        public static void SetOpinionDuration(this MoreOrLessRebuffSettings settings, int i, int percent) => settings.SetOpinionDuration(RomanceThoughts.Penalties[i], percent);
    }

    internal static class TipText
    {
        /// <summary>
        /// Whether a tooltip line quotes the label as it is, its capitals included: the game starts a sentence after some
        /// characters when it fills in a translated line, which the mod keeps from changing the label.
        /// </summary>
        public static bool Quotes(this string line, string label) => line.Contains("\"" + label + "\"", StringComparison.Ordinal);
    }
}
