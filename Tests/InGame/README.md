# In-game tests

These tests run the mod in RimWorld 1.7 itself. The game starts a quick-test colony, as the runner passes `-quicktest` (for `language`, `german`, `addon-language` and `addon-last-language`, the harness starts it from the main menu, and for `load`, it loads the colony that `save` saved instead). A small test mod, the harness (`Harness/`, `packageId` `mlrtest.harness`), then generates four adult colonists and checks the mod's settings and the game's stacking. For the `addon` scenarios, a second, XML-only test mod, the add-on (`AddOn/`, `packageId` `mlrtest.addon`), adds romance events of its own, as another mod would, and changes one of More or Less Rebuff's with a patch. Like another mod, it names nothing from the harness, so it loads without it. For `remove`, a third, the remover (`Remover/`, `packageId` `mlrtest.remover`), takes one of More or Less Rebuff's own events out with a patch. The def extension that watches each load comes from the harness's own patch (`Harness/Patches/`). It logs each check to the game's log and quits after the last scenario in that process. The shared runner reads [runner.toml](runner.toml) for the launch settings and [release.toml](../Release/release.toml) for the scenarios and expansion configurations.

World generation can queue an `Ideo` for removal and then give it to a faction. Before the first tick of a new test game, the harness calls `TestWorldIdeos.CheckRemovalQueue` from `rimworld-common`. It removes only entries a faction holds and logs each correction with `[MLRTEST]`. Loading a save leaves its queue untouched.

The harness uses the [shared reporting helpers](https://github.com/githubcreaker/rimworld-common/blob/main/Tests/InGame/README.md#report-checks-from-c)
for startup, checks and results.

The language checks come from `rimworld-common` too, in `TestLanguage`. Each scenario logs the language the game really runs in, and the runner fails it if that isn't the one [runner.toml](runner.toml) names. With a name it doesn't know, the game would start in English without a warning.

## Running them

Use macOS, Git, Python 3.14 or later, the .NET 10 SDK or later and RimWorld 1.7.5031 or later from Steam. The `all` configuration needs every expansion. Set `RIMWORLD_DIR` if the game is outside the default Steam folder. Close RimWorld first and run one suite at a time.

The [launcher](../run.py) gets the pinned version of `rimworld-common` on first use. Run `python3 -I Tests/run.py game --plan` to see the planned launches without starting the game.

From the repository root:

```bash
python3 -I Tests/run.py game
```

By default, `language` and `german` share one process with Core alone. After both English reloads, the harness returns to the menu, checks the settings from `main` and changes to German before starting a new colony. With all expansions, the fourth load of game data in one process caused audio errors in RimWorld 1.7.5041. Those two scenarios start separately there. The full run takes 31 launches for 32 results. Settings, save and add-on tests keep their separate starts.

Use `python3 -I Tests/run.py game --standalone` for a fresh process per scenario (32 launches for the full run). Explicit `--batch` still selects the default behavior.

Both `--window` and `--headless` start a separate process for each scenario. With `--with-mod`, sharing requires the extra mods to match exactly one release group in both membership and load order. Use `--plan-json` with the same options to check the launch count.

Preview the process boundaries with `python3 -I Tests/run.py game --plan-json --config core language german`. Omit `--plan-json` to run that selection. Each scenario keeps its log, standard output and result row. The complete process logs and timing index are in `results/batch-*`. For a pair, each scenario has its own timeout and the game has 15 seconds to quit after `BATCH END`.

With `--standalone`, the game starts sixteen times per configuration. On RimWorld 1.7.5041, these 32 launches took about nine minutes. Each took about 10 to 35 seconds, with all five expansions adding about half again as much time. `language`, `german`, `addon-language` and `addon-last-language`, which load the game's data three or two times, take the longest. It draws offscreen, in a 1280 × 800 window that never comes up, through the engine's own offscreen window system (`WAYLITH_BACKEND=offscreen`). Every check runs and the screenshots are taken, but the game never comes to the front or takes your keyboard or mouse while you work. To watch it, add `--window`, and it opens in that window at each launch, which comes to the front:

```bash
python3 -I Tests/run.py game --window
```

To start it with no drawing at all, add `--headless`. That skips the screenshots and the 108 checks that need the game to draw. They are those of the settings window and its page in [`main`](#main), [`german`](#german), [`addon`](#addon) and [`addon-last`](#the-addon-last-scenarios), and of dev mode's hot reload in the last two, which runs only once its loading screen is drawn.

```bash
python3 -I Tests/run.py game --headless
```

By default every scenario runs in two configurations of the game's expansions, one after the other: `core`, with none, then `all`, with Royalty, Ideology, Biotech, Anomaly and Odyssey, each from a fresh save-data folder. Neither the mod nor its tests need an expansion, so these are the two ends to cover. `--config core` or `--config all` runs one of them. A configuration whose expansions aren't all installed isn't run, and the run fails. Before each launch, the runner writes the mods it needs, in their order, into the `ModsConfig.xml` of the game's throwaway save-data folder (see below), as `-mod=` would load every installed expansion too.

`--with-mod DIR`, given once for each, loads other mods in every launch, in the order given, before More or Less Rebuff and the add-on, from copies in `Mods` (`MLRTest_Extra1` and so on, with `MLRTest_Harmony` for Harmony). Each must be a mod's folder, with `About/About.xml`, and not More or Less Rebuff, a test mod, or the game's Core or an expansion, which `--config` picks.

**The Way Better Romance compatibility tests are optional.** Only Way Better Romance requires Harmony.
More or Less Rebuff and its default tests run without either Workshop mod.

With Way Better Romance active, the Vanilla preset, and the Buffs tab's Vanilla, follow that mod's patched thoughts. The harness checks against
the values in its Workshop patches, including the one-rebuff mood limit. It raises that limit to three for the
stacking comparison. The test add-on still supplies its own proposal mood thought in either load order.

To run these optional tests with the shared runner, install both Workshop mods and run this command from the mod root.

```bash
workshop="$HOME/Library/Application Support/Steam/steamapps/workshop/content/294100"
python3 -I Tests/run.py game --with-mod "$workshop/2009463077" --with-mod "$workshop/2877731755"
```

On RimWorld 1.7.5041 with the 4 November 2026 Workshop build of Way Better Romance, changing the language replaces
the Human definition and loses its `WBR_SettingsComp`. Starting a colony then fails in `BetterRomance.SettingsUtilities.ChildAge`.
The four language scenarios report this as a failed start. The player log retains the original exception.

### Reading the results

The runner prints each check and a summary with launch times. Exit status 0 means the run passed, 1 means a test failed and 2 means the runner could not run the suite. Apart from `main` and `save`, each scenario inherits the settings left by its parent in [runner.toml](runner.toml). The `load` scenario also needs the colony from `save`.

A pass requires the expected launch ID, mods in their planned order, the DLL from the test copy, at least one check, a single successful `RESULT` and a clean game exit. The runner reports errors before the game logs its command line separately. These early errors block release qualification. An error, fatal error or critical error after that point fails the launch.

Find the logs in `$TMPDIR/moreorlessrebuff-ingame-tests/results/<config>/player-<scenario>.log`. The [results table](https://github.com/githubcreaker/rimworld-common/blob/main/Tests/Release/RELEASE.md#the-test-runner) in `results/outcomes.tsv` records each scenario. On a retry the runner moves the previous tables and only the logs, standard output and screenshots it will replace to a new `previous-*` folder beside `results`. It prints that folder's path. Files for other scenarios stay in place.

Unless the game is headless, `main` also saves three screenshots of the settings window in the configuration's folder, `addon` a fourth and `german` a fifth, for things no check can see: `settings-window.png`, with the default settings but one event's mood and opinion limits at 0 ("off") and another mood limit at 10, a mood strength of 50% and an opinion duration of 150%, shows each event's mood and opinion rows, values that differ from the game's in white and the others in gray, and how a [-] or [+] that can't change its value is dimmed, as is the opinion strength of a penalty that is off, while its mood strength and both durations, which still apply to the penalties colonists have, aren't. `settings-window-long-texts.png` shows the page with its tab names, event names, column headers, row names, preset names, "no limit" and "off" made too long for their space, as a translation might make them. `settings-window-buffs.png` shows the Buffs tab, with one limit above the game's, one at 0, a mood strength of 50%, a mood duration of 150%, and "shared" for the duration that lovin's mood sets. `settings-window-addon.png` shows the page with its rows scrolled to the end, where the add-on's events are, with no row for a thought an event doesn't set, "not in this game" for one the game doesn't have, and "shared" for a duration another value sets. `settings-window-german.png` shows the page in German, with the window's title, "off" and the first event's name from the harness's translation, and the other texts as the mod's own German translation has them, or in English, accented as the game marks them in dev mode. The runner prints the paths.

The runner stops a launch early if RimWorld loads the wrong mods or the harness misses its start deadline. If the first launch never starts the harness, the run stops with status 2. In a separate process, the game has up to 15 seconds to quit after `RESULT`, within the overall timeout.

## The Workshop preview

`About/Preview.png`, the image the game's mod list and the Steam Workshop show, has the title on the left and `settings-window.png`, from `main`, on the right, over generated stars. `compose_starfield_preview.py` makes it, in the style of Old Wounds' preview. The title needs a TrueType font, which isn't in the repository. The current image uses RimWordFont.

```bash
python3 -I Tests/run.py game main --config core --work DIR
uv run Tests/InGame/compose_starfield_preview.py DIR/results/core/settings-window.png TITLE_FONT.ttf "More or Less Rebuff/About/Preview.png"
```

Then run the image through ImageOptim, as [the release guide](../Release/README.md) asks for every PNG file.

The stars come from a fixed seed, so the same screenshot and font give the same image each time. `--seed N` gives another sky. Each line of the title fades toward its foot, as the titles on RimWorld's own previews do. The white lines fade to gray, and the amber line to about three quarters of its color, as the name of an expansion does. The script stops if it can't find the settings window in the screenshot, or if the title runs into it. `compose_preview.py`, given the same three paths, makes the image with a plain title over the screenshot, blurred and darkened, as the previous preview had.

## Testing a release's download

[Release qualification](../Release/README.md) runs the same scenarios against the extracted package. To repeat them directly, supply the package, inventory and a separate work folder.

```bash
python3 -I Tests/run.py game --package DIR --inventory FILE --work DIR [--config NAME ...] [--with-mod DIR ...]
```

Before anything else, it checks that `--package` holds exactly the files `--inventory` lists, each with its size and SHA-256, and it tests that folder in place of the mod in the repository: its copy in `Mods` is checked against the inventory before each launch and after the last. The harness reads the mod's internals, so it must be built against the package's DLL: the run stops with 2 if the DLL built from this checkout isn't it. `--work` is the tests' folder, in place of `MLR_TEST_DIR`. A change to the staged copy stops the group. A change to the game or a dependency during a packaged run fails it.

## The versions of the game and the mods

Steam updates the game, and each Workshop mod, whenever a new version comes out, and a run that passes doesn't say which versions it tested. So before anything else, the runner lists the game and the `--with-mod` mods, as installed now, and compares each with the version last tested, which `tested-mods.tsv` here lists. The tests load no Workshop mod of their own, so without `--with-mod` the list is the game alone, which still shows when Steam has updated it between two runs.

A mod is the version last tested when it has the same files. The runner compares a SHA-256 of a list of its files, each with its own SHA-256, which leaves out `About/PublishedFileId.txt` and the `.DS_Store` files the Finder adds. It also shows the mod's `modVersion` from `About/About.xml`, but many mods don't give one, and some don't change it. The game is the version last tested when it has the same Steam build and the same `Assembly-CSharp.dll`. A Workshop item that Steam republished with the same files is the version last tested too.

A local run warns if Steam has an update pending, a version differs from the record, an item is new or a mod changes during the run. Use `--check-mods` to find missing items before starting. The runner lists local folders supplied with `--with-mod` and compares and records only Steam items and the game.

The list is kept as `mods.tsv` in `results`, beside `outcomes.tsv`, so the results that `release qualify` keeps for a release say what it was tested with. It has a line for the game, then one for each mod in the order of their package IDs, with these fields, separated by tabs, then a seventh, `status`, which says how it compares:

| Field | What it holds |
| --- | --- |
| `package_id` | The package ID; `ludeon.rimworld` for the game. |
| `source` | `steam 294100` for the game, `workshop <item ID>` for a folder directly in the Workshop folder, or `folder <path>` for any other. |
| `version` | The game's version, the first line of `RimWorld.app/Version.txt`, or the mod's `modVersion`. Empty when a mod gives none. |
| `updated` | In UTC, when Steam installed the game's build, or when the Workshop item's version was published. |
| `steam_version` | Steam's ID for that version: the game's build ID, or the Workshop item's content manifest ID. |
| `sha256` | The SHA-256 of the game's `RimWorld.app/Contents/MacOS/Assembly-CSharp.dll`, or of the mod's files, as above. |

A mod that isn't installed has only its package ID and source. `tested-mods.tsv` has the same six fields, without `status`. Mods are matched by package ID, whatever its case.

To check without running anything, as after Steam has updated the game:

```bash
python3 -I Tests/run.py game --check-mods
```

It lists the game and every mod that `tested-mods.tsv` lists, each from its folder in the Workshop folder, so that a mod tested earlier with `--with-mod` is still checked. With `--with-mod`, it lists only the game and those mods. It changes nothing and takes no lock, so it can run at any time. Exit status 0 means the versions match. The runner returns 1 for differences and 2 for an invalid option.

Once a run has passed, it can record the versions it tested:

```bash
python3 -I Tests/run.py game --record-mods
```

After a run that passed (exit status 0), that writes the game's line, and the line of each Workshop mod that a launch which passed loaded, into `tested-mods.tsv`, in place of their earlier lines, and says which are new there or at another version. A mod that changed during the run isn't recorded, and the lines of mods the run didn't load stay as they were. A run that didn't pass records nothing, and says so in its summary. `--record-mods` doesn't go with `--check-mods`. Commit `tested-mods.tsv` afterward, so that its history shows when the versions tested changed.

## Scenarios

Each scenario starts the game in one state and checks it from there. Its settings file is the one its parent left, so a failed parent stops the scenarios after it. The counts are for a run that draws, then for one with `--headless`.

| Scenario | Starts with | Checks | Headless |
| --- | --- | --- | --- |
| [`main`](#main) | No settings file | 283 | 223 |
| [`reload`](#reload) | The settings from `main` | 53 | 53 |
| [`language`](#language) | The settings from `main`, at the main menu | 58 | 58 |
| [`german`](#german) | The settings from `main`, at the main menu | 65 | 62 |
| [`addon`](#addon) | The settings from `main`, with the add-on | 113 | 90 |
| [`addon-off`](#addon-off) | The settings from `addon`, without the add-on | 54 | 54 |
| [`addon-on`](#addon-on) | The settings from `addon-off`, with the add-on again | 56 | 56 |
| [`addon-language`](#addon-language) | The settings from `addon-on`, with the add-on, at the main menu | 63 | 63 |
| [`addon-last`](#the-addon-last-scenarios) | As `addon`, with the add-on loaded last | 112 | 90 |
| [`addon-last-off`](#the-addon-last-scenarios) | The settings from `addon-last`, without the add-on | 54 | 54 |
| [`addon-last-on`](#the-addon-last-scenarios) | The settings from `addon-last-off`, with the add-on last again | 56 | 56 |
| [`addon-last-language`](#the-addon-last-scenarios) | The settings from `addon-last-on`, with the add-on last, at the main menu | 63 | 63 |
| [`remove`](#remove) | The settings from `main`, with the remover | 12 | 12 |
| [`restore`](#restore) | The settings from `remove`, without the remover | 50 | 50 |
| [`save`](#save) | No settings file | 44 | 44 |
| [`load`](#load) | The settings and the colony from `save`, at the main menu | 51 | 51 |

### `main`

The startup checks, which other scenarios repeat:

- The game kept the harness's dependency on the mod, which it drops without a download link. The mod is loaded with its DLL.
- The mod lists its own six penalties and three buffs, from its defs, with their names and descriptions, and no others. The penalties are on the Rebuffs tab and the buffs on the Buffs tab, each in the order of the whole list. It finds each by its key.
- It found the penalties' twelve thoughts, with the game's limits, effects and durations, and each penalty sets both its thoughts' durations.
- It found the buffs' four thoughts likewise. A wedding has no opinion thought, and lovin's one thought takes its duration from the mood side.
- It logged no warnings, though the harness asked it for the events while the game was still creating mods, before any defs were loaded.
- The game runs in the scenario's language and has its own texts in it.
- English has exactly the expected keys, and the settings title is in English.
- None of the mod's public types exposes state that other code can change. That covers a public field that can be written, a public setter, a public array, and an array, list or dictionary that a cast would give back from behind a read-only type such as `IReadOnlyList`. The harness itself sets a thought's recorded game limits through the mod's `InternalsVisibleTo`, to act as another mod changing them.

Changes another mod makes late in startup:

- The harness changes the Rebuffed thoughts' limits as another mod's startup code can, the mood limit in a callback it defers and the opinion limit in a long event it queues. The mod counts both as the game's own limits, applies the settings' limits after them, and the Vanilla preset then gives the changed ones.
- The same goes for a mood thought's effect and an opinion thought's duration. The mod keeps them at 100% and halves them at 50%.
- Afterward the settings and the limits the mod set at startup are put back, apart from the other mod's change, so the later checks still test the mod's work at startup.

Limits and presets:

- New settings have a limit for every thought, at the defaults, and every strength and duration at 100%. Each of the mod's own buffs is as in the game.
- The defaults, the Less Rebuff preset, are applied at startup. The newest of three mood penalties replaces the others, a repeat from the same person doesn't stack, and opinion stacks as in the game.
- Vanilla restores every limit. Mood penalties from three people count in full, and three from the same person count less.
- Less Rebuff + opinion keeps one opinion penalty per person, without removing one about someone else.
- Presets keep their values when the game's own limits change. Vanilla follows the game, and a preset's 1 stays 1, also in the settings file. A limit set one at a time to the game's own value follows the game too.
- A limit of 0 is stored as 0, -1 follows the game, and another negative limit gives the default, as loading one does.
- A custom mood limit of 3 lets three break-ups stack, where the game allows two.
- For each event whose opinion penalty the game allows once per person, a custom opinion limit of 3 lets three about the same person stack, at the game's lower strength for each repeat. Of four, the three newest stay.
- Limits of 0 turn the Rebuffed penalties off. A rebuff takes away the mood penalty the colonist had, and their opinion penalty about that person but not one about someone else, and rebuffs by two people leave none.
- A limit the player sets stays as set when the event's default changes, also one that was the default. One never set, or set to a negative value other than -1, follows the new default.
- The [-] and [+] buttons step through the limits from 0, including a game limit of 0 or no limit, and an event's default above 10 and above the game's own limit. Every limit they offer leads back to the game's own and to such a default. A step of 0 leaves the limit.
- The page and the limit's tooltip show 0 as "off" and a negative limit as "no limit".

Strengths and durations:

- A mood strength of 50% halves a colonist's mood penalty at once. An opinion strength of 50% leaves their opinion penalty as it is and halves a new one.
- A duration of 50% ends a mood and an opinion penalty already older than it, and one of 150% keeps them. An opinion penalty fades by the duration in effect.
- With both limits at 0, the Rebuffed penalties a colonist already has stay. A mood strength and both durations still apply to them, and an opinion strength doesn't. The page keeps those three pairs of buttons, dims the opinion strength's, and the tooltips say so until the limits are above 0 again, also with the thoughts' first stages null.
- With a stage another mod puts first in a thought after startup, a strength of 50% halves each stage's own value, once however often it is applied, and 100% then gives the game's own back.
- At 100%, each value with up to three decimals from -100 to 100 is the game's own exactly, and a thought recorded with 0.041 days lasts its 2460 ticks.
- The tooltips give the penalty and the days with the settings, then in the game, and the limit's the game's own.
- The Less Rebuff presets keep the strengths and durations, and are still recognized. Vanilla sets them all to 100%, and with one at 90%, the settings aren't Vanilla.
- A strength or duration of 10% to 200% is kept, also between the page's steps, and any other value gives 100%, as loading one does. The buttons step it by 10%, from a value between the steps to the next one, and reach every step.
- The game formats the page's percentages, so a translation can put the sign first or use one of the game's functions, and they follow a change of language.

A game limit of "no limit" (-1):

- Rebuffs by three people, twice each, still leave one about each person, which the second renewed, as for any ordinary mood thought. The limit's tooltip says so, or that a colonist keeps only one where the label doesn't name the person. An opinion limit's or a social mood thought's tooltip doesn't.
- With two stages, whose labels name the person or don't, and which stack or don't, rebuffs by three people at both stages, twice each, leave as many as the tooltip says, also when two of them go by the same name. Where the labels make that more than a count of people and stages, the tooltip gives the rule instead.
- A rebuff by someone who goes by another's name renews only the memory about that other, and one that matches a memory by person and another by label renews the older of the two.

The buffs:

- No preset of the Rebuffs tab changes a buff, and each is still recognized with buffs changed. The Buffs tab's Vanilla puts every buff back and leaves the penalties as they were. Any one value changed makes the buffs' settings custom.
- At the game's limit of 1, a second marriage's mood buff replaces the first's. At 3, those of marriages to three people each count in full. The game's own code for a divorce then takes away all three, and the opinion buff about that spouse alone, as the tooltips of the two limits say.
- With two spouses, the game's own code for the sale, the kidnapping and the death of one takes away the mood and opinion buffs of both marriages, as those tooltips say too. The spouse lost is a pawn of no faction who was never on the map.
- Lovin' with two people counts in full for each, and twice with the same person, less the second time. Its opinion limit counts each person on their own and its mood limit everyone, and with either at 0, both buffs are off. Its mood and opinion each have a strength and share the duration. The mood strength applies to the stronger mood after a love enhancer too, which leaves the opinion alone. The harness gives that thought as the game's job does, without running the job.
- With two people who go by the same name, the second's mood buff or penalty counts for less. At a limit of 1, a marriage to someone with the first spouse's name renews the first's buff.
- Where the honeymoon phase gives mood too, as Way Better Romance has it, the event's tooltip lists that and each value's says what changes it. The opinion limit turns that mood off, and the mood limit and the strengths don't change it. The harness adds that mood for this, so the check needs no other mod. With a second stage that gives different mood, also with the first one null, the tooltips give each stage's, and a colonist gets that of the memory's own stage. Of three stages, they give all three, also where two give the same.
- Where a thought's label is missing or empty, the event's tooltip names it by the next text it has: the stage's other label, the def's own label, another stage's label, then the `defName`.
- Three weddings attended stack, each extra one counting for less, and at a limit of 1, one is left.
- The tooltips give a buff's effect with a plus sign and a penalty's with a minus sign.
- In English, no text of the Buffs tab names a penalty and none of the Rebuffs tab a buff, except the two Vanilla buttons', which say what they leave alone. The texts both tabs show name neither.

Texts:

- The English texts are checked for what they say.
- The Rebuffed event's tooltip reads right, also when another mod has changed its thoughts to have a null first stage, a `labelSocial` or no mood thought.
- A label shows as it is, with no capital added after "...", a colon or the end of a sentence.
- In one tooltip a translation can replace the three dots in a label with an ellipsis and also show the original label. In a limit's tooltip the game can choose a word form from the number.
- The game's own rules for a language see the label in a tooltip. Korean gets the particle that fits the label's last letter, and French shortens "de" before a label that starts with a vowel.
- Many translated texts and labels, with the rules of every language in the game, come out as the game makes them, without the capitals it adds. The expected text comes from the game's own steps, not from the mod's code. After a closing brace in the text itself the game adds capitals again, which no translation needs, so the test records it.
- Where a word in a label depends on a person's gender, the tooltip shows each form, and where a placeholder has another inside it, it shows none of the game's symbols.
- It says "1 day" for one day, and gives the game's own values whatever the strengths and durations.

The mod's public methods, given null, throw an `ArgumentNullException` that names the argument and change nothing.

The settings window, only when the game draws:

- It opens and fits the game's window whole, and is saved as three screenshots, the second with its texts made too long and the third with its Buffs tab.
- The harness clicks as a player's mouse would, through the engine's own input. It clicks [-] and [+] buttons of limits, strengths and durations, for mood and for opinion, among them the mood strength and both durations of penalties that are off, which still work. It also clicks a dimmed [+], which changes nothing, and each preset. After each click, the settings, and the game's limits, strengths and durations, are as they should be while the window is still open.
- Then it clicks the Buffs tab, which shows the buffs as they were set before the clicks on the penalties, and the same kinds of buttons there. Its Vanilla leaves the penalties at the defaults, and a click on the Rebuffs tab goes back.

Its page, drawn in the same space:

- It draws without an exception and fits, shows the mod's own six penalties without scrolling, and shows every one-line text in full, also with game limits below 1.
- With a thought's first stage null, it still draws, and builds that event's tooltip.
- With the event names, column headers, row names and preset names far too long, it keeps its height, cuts each short with "...", and starts each one's tooltip with its full text. The language's own texts come back after. When the UI scale changes, it cuts a long text again, and also when the language changes, as the game draws Chinese and Japanese in a narrower font in Korean.
- With "no limit" far too long, the [-] and [+] buttons and the number between them stay within their column. With "off" far too long, the page cuts it short, keeps its [+] clear of the next column, and starts the tooltip with the full text.
- "off" fits also when a translation makes it wider than "no limit".
- With the mouse off the page, it builds none of the event tooltips. With their descriptions made very long, drawing it allocates less than building one does, and the log gives both figures. This engine takes the mouse position inside the page from the real cursor, so for this the page is drawn in a GUI group far off the screen.
- With the game's debug view "draw tooltip edges" on, it still offers each event's tooltip, the first preset's, and a strength's and a duration's.
- With another text alignment, color and font than the game's defaults, and word wrap off, it draws with the game's defaults, at the same height, and puts all four back.
- Its list of presets has every preset once.
- The Buffs tab fits too, without scrolling and with every text in full, and has every button but those of a wedding's opinion and lovin's opinion duration. With texts far too long, it keeps its height and cuts them short.
- Each tab offers every one of its tooltips, and none names the other tab's kind but its Vanilla button's.
- A tab's name cut short has its full name as a tooltip, with the mouse over the tab. In a page so narrow that the game draws narrower tabs, that goes for a name that would fit in the settings window too.
- Each tab keeps its own scroll position.

The settings file:

- Written from settings as new, it holds only the limits set, those of 0 included, with a limit equal to the game's own saved as vanilla, and the strengths and durations other than 100%. The game then has them, and they load back.
- The buffs' changed values are saved and load back the same way.
- In a hand-edited file, a limit of -5 loads as the default, and a strength or duration out of range, or not a number, as 100%. One between the steps loads as it is.

### `reload`

- The game applied the settings file at startup, with its strengths and durations and the buffs' values, and colonists stack as it says, with its mood and opinion limits of 0 giving no penalty.
- During startup, the harness applies the settings itself, as an add-on's startup code can, before the mod has recorded the game's values. They are still applied once, the mod records the game's own values, not those it gave, and each tab's Vanilla then gives those back.
- The startup checks pass.

### `language`

- The harness changes the language to English again twice, as choosing it in the options would, so the game clears every def and loads new ones without restarting. The first change comes as the game finishes loading, before the mod has applied its settings for the first time. The second comes at the main menu once it has, with no game running, as a player can.
- A few seconds later the harness starts a quick-test colony. Starting it the moment the reload ended once stopped the engine with a fatal error ("stalled cross-thread pipe"), which a player can't do.
- The game loaded new thoughts each time, for the penalties and the buffs. The mod's events, which its settings page shows, hold the last ones, and the mod recorded the game's own values from them again.
- No field of the mod, its settings or its own objects still holds a def from before.
- The `reload` checks pass on them.

### `german`

- Once startup is done, the harness changes the language to German, one of the game's own translations, with no game running, as a player can. A few seconds later it starts a quick-test colony.
- The mod holds the thoughts of its penalties and buffs as the game loaded them then, each label translated and naming the person where the English one does.
- The tooltip of each penalty and buff keeps the German labels in their original case, including lower case after the person's name. The test translation uses German quotation marks around the mood label and leaves the opinion label unquoted.
- With a game limit of "no limit", the tooltip still finds the person in a German label.
- The harness's partial German translation of the mod gives its first event a German name and description, which the page takes from its def, and the page shows the translated settings title and two translated values. Each name and description in the test translation reached its def, and the mod holds no def from before the change. For a text with no translation, the game falls back to English, which in dev mode it marks with accents.
- The harness loads after the mod, so its German texts replace the mod's own, and the checks of the fallback and of every text's fit set the mod's other German texts aside. A German translation of the mod, whole or in part, can't fail these checks.
- The startup checks and the `reload` checks pass.
- When the game draws, the settings window opens in German and is saved as a screenshot. Both tabs of the page draw in its space with every button they should have, with all the German texts there are and then with the harness's translation alone, which must fit whole.

### `addon`

The add-on is loaded before More or Less Rebuff here, and after it in the [`addon-last` scenarios](#the-addon-last-scenarios), as a mod loaded either way must work. It declares twelve events and patches More or Less Rebuff's `ProposalRejected` to use its own mood thought. Another mod's startup code, which the harness stands for, also reads the events before the mod applies its settings.

The events the mod takes:

- It warned once each about the add-on's ten mistakes, and about nothing else. They are an event naming a mood thought that one of More or Less Rebuff's own already sets, an opinion thought the game doesn't have, a default below -1, a thought that isn't a memory, an opinion thought that isn't social, three events left with no thought to set, an event whose `defName` the settings file can't hold, and a buff whose mood thought is a penalty's opinion thought.
- That last event comes first and names the next one's thought, which the next one still gets.
- The add-on's seven usable penalties follow More or Less Rebuff's own, in their order.
- Its buff follows More or Less Rebuff's own on the Buffs tab, with the opinion limit its def gives, so new settings aren't those of the tab's Vanilla. It leaves the penalty's thought to the penalty.
- An event's name and description come from its def, and with no description its tooltip starts with its thought.
- A thought that isn't a memory keeps its limit. The event that names another's thought leaves it to that one, and shows the missing thought as "not in this game".

A replaced thought:

- `ProposalRejected`'s limit and mood strength apply to the add-on's thought, and the game's own keeps its values.
- The add-on's patch also has the game give its thought for a rejected proposal, as a mod that replaces a thought must. Proposals that three people reject then leave 2 of the add-on's mood penalties at a limit of 2, and none of the game's.

One thought for both of an event's penalties:

- Each side's strength scales its own values in both of the thought's stages. The mood side sets the duration, and the opinion side's does nothing, as its tooltip says.
- With either limit at 0 and the other at 2, a colonist keeps none of it. The page shows the other penalty as off too, dims its opinion strength but not its mood strength, and has a tooltip on each limit that says they go together.
- Those tooltips give the event's name as the page does, with no capital added after "...", a colon or the end of a sentence.
- With its mood duration at 50% and its opinion duration at 200%, the thought lasts 6 days, the duration in effect for both penalties is 50%, and another mod can read which penalty sets it.

One thought for the penalties of two events:

- With 0 in either event's limit, a colonist keeps none of it, and the page shows the other event's penalty as off, with a limit tooltip that names the event.
- The first of the two on the page sets the duration for both.

Stages and other limits:

- With an opinion limit of 1, a colonist keeps one memory of each of a thought's two stages about the same person, as the game counts that limit for each stage. The limit's tooltip says so, unlike a mood limit's or that of a thought with one stage.
- Where the two stages stack, the game groups memories of either stage about the same person. With an opinion limit of 1 a colonist keeps only the newest about each person, and the tooltip doesn't say it counts each stage. A mood strength of 50% halves what the group gives, and an opinion strength of 50% gives each opinion penalty half its stage's.
- With an opinion thought's own limit from anyone at 0, or a mood thought's own per-person limit, a colonist keeps none of that thought. The page shows that penalty as off, with a limit tooltip that says why.
- A strength's tooltip says it gives the first stage where the thought has more than one. An opinion strength's says how the game rounds a penalty that isn't a whole number, and the game counts one of -0.3 as -1.

Defaults and settings:

- An event with no defaults in its def, and no limits saved, follows the game's limits. One whose def gives a mood default of 1 has it, and one whose def gives an opinion default of 2 has that, where the game's own is 3.
- A mood limit and an opinion limit set to 0 for missing thoughts are each stored as 0.
- Given limits of 2 and 0, the add-on's event holds three mood penalties from three people to 2 and has no opinion penalty, and with a mood strength of 50% and an opinion duration of 150%, the game has those. Its settings are saved under its `defName`, with no line for events at their defaults.
- The add-on's buff gets an opinion limit of 3, a strength of 150% and a duration of 50%, which the game then has, and which are saved under its `defName` too.
- Each preset sets only what the page shows. It leaves alone the values saved for a thought an event doesn't set or the game doesn't have, and for a duration another value sets, and the page still recognizes it.

The page, only when the game draws:

- The settings window opens with the add-on's events, its rows scrolled to their end, and is saved as a screenshot. Clicking a [-] and a [+] there changes the setting and the game's value while the window is open.
- The page keeps to its space, its rows scrolling, with every button clear of the scrollbar. It has [-] and [+] only for the thoughts an event sets, and none for a duration another value sets, whose tooltip says so.
- An event name cut short, with no description and no thought the game has, has the full name alone as its tooltip.
- In a space too short for every event, the page keeps to that space, and its rows scroll in one column.
- The Buffs tab fits with the add-on's buff, without scrolling. It has [-] and [+] for that buff's opinion and none for a mood, which it doesn't have, and it gives the current settings as Custom.

Dev mode's hot reload, only when the game draws, as it waits for its loading screen:

- The game reloads every def, and a def resolver that runs before More or Less Rebuff's own applies settings once the thoughts have their values from the XML again. The settings wait, the mod records the game's own values and gives them those settings once, and the player's settings then apply again.
- Before that reload, the harness makes a mood thought, an opinion thought and an event that names them in code, as another mod can. After it, the game reloads every def twice more. A hot reload doesn't give those thoughts values from the XML, yet after each one the mod has their own values, not those the settings gave them, and the settings give a share of those, however many reloads came before. After the last, the Vanilla preset gives them their own values back.

### `addon-off`

- Before the game loaded any def, the harness applied settings of its own, as another mod's constructor can. The game has them once it has loaded its defs, the mod recorded the game's own values, not theirs, and the player's settings then apply again.
- The add-on's events are gone, and `ProposalRejected` has the game's thought again. The startup checks pass, with no warnings.
- The settings file still has the limits, strength and duration of the add-on's event, and its buff's. It keeps them when the Vanilla preset is applied and saved, which sets More or Less Rebuff's own penalties and leaves the buffs' values in the file. It also keeps them when the Buffs tab's Vanilla is, which puts More or Less Rebuff's own buffs back, and when another limit is changed and saved.

### `addon-on`

- The add-on's event has the limits, strength and duration saved before the add-on was turned off, and the game uses them. Three mood penalties from three people leave 2, the opinion penalty is off, the mood penalty is halved, and the opinion one lasts half as long again. Its buff has the limit, strength and duration saved for it too.
- More or Less Rebuff's own events keep the change made while the add-on was off, and their strengths and durations from `main`, as do its buffs.
- Rejected proposals give the add-on's mood thought again, not the game's.

### `addon-language`

- Once startup is done, the harness changes the language to English again, with no game running, which loads every def again. A few seconds later it starts a quick-test colony.
- The game made new content packs for the mods and loaded new thoughts, while it kept More or Less Rebuff's mod object, made with the first packs.
- As that load ended, before the mod applied its settings, the events it gave held the thoughts the game had just loaded, not the last load's, as another mod's code run then would see them.
- More or Less Rebuff's own events still come first, with their thoughts. The mod warned twice about each of the add-on's mistakes, once a load.
- The mod holds no def from before the change.
- The `addon-on` checks pass.

### The `addon-last` scenarios

`addon-last`, `addon-last-off`, `addon-last-on` and `addon-last-language` run the four scenarios above again, with the add-on loaded after More or Less Rebuff and the harness. The same checks pass, More or Less Rebuff's own events still first. `addon-last` saves no screenshot, which would show the same page as `addon`'s.

### `remove`

- The remover's patch takes More or Less Rebuff's `Divorced` event out, as another mod could. The settings list the other five penalties, in their order, with the limits, strengths and durations from `main`'s file, and the buffs with theirs.
- `Divorced`'s thoughts keep the game's own limits, effects and durations, as nothing names them, though the file has settings for `Divorced`. Three divorces leave as many mood penalties as the game's limit, not the 0 `main` saved.
- Saving the settings keeps `Divorced`'s in the file.
- The first startup checks pass, up to those that need all six penalties.

### `restore`

- `Divorced` is back, and every event has the settings `main` saved.
- The startup checks and the `reload` checks pass.

### `save`

- A colonist gains the Rebuffed event's opinion penalty from one person twice, which as in the game also gives its mood penalty, then its mood penalty from two others, at a strength of 50%, with limits of 3 and 2. That leaves three mood penalties, one about each person, and two opinion penalties.
- The colonist also gains the buff of lovin' with two people, at a strength of 50%, one of them with a love enhancer.
- The strengths then change to 200% for mood and 150% for opinion, the settings are written, and the colony is saved, with each penalty and buff at an age of its own.
- The startup checks pass.

### `load`

- The harness loads the colony from the main menu once the mod has applied the settings, with no game running, as after a restart. The startup checks pass, and the settings that `save` wrote apply.
- The colonist has the same penalties, about the same people and as old as when saved. The mood penalties follow the mood strength set after they were gained, but the opinion penalties keep the strength they were gained with, which the save holds.
- Another rebuff gives an opinion penalty at the current strength, and with the limits, the oldest opinion and mood penalties go.
- The buffs of lovin' behave the same way, and the one with the love enhancer keeps its stronger mood. Lovin' with that person again gives a buff at the current strengths in its place, as its limit is 1 for each person.

## What it changes, and puts back

The runner builds the harness and the mod against the selected game's DLLs. It stages copies in `RimWorld.app/Mods` as `MLRTest_MoreOrLessRebuff`, `MLRTest_Harness`, `MLRTest_AddOn` and `MLRTest_Remover`. It copies the German test translation from `Languages` into the harness. It sets aside installed copies with matching package IDs for the run and restores them and both player logs afterward.

Each configuration starts with fresh save data under the work folder. The runner writes `ModsConfig.xml` and `Prefs.xml` there for each launch and keeps inherited settings in memory. The game runs in the background with a UI scale of 1, developer mode on and the learning helper off.

Ctrl-C stops the game and restores the original files. After a crash, close any remaining game process and run the game tests again. The shared runner checks the pending backup and restores it before building. If recovery stops, preserve the backup and inspect the reported conflict. See [files and recovery](https://github.com/githubcreaker/rimworld-common/blob/main/Tests/InGame/README.md#files-and-recovery).

Use `RIMWORLD_DIR`, `WORKSHOP_DIR` and `LOG_DIR` for alternate locations. Use `MLR_TESTED_MODS` to select another list of tested versions. Set `MLR_TEST_DIR` or pass `--work DIR` for a separate work folder. Its path cannot contain `=`. The defaults for `MLR_TEST_TIMEOUT` and `MLR_TEST_START_TIMEOUT` are 300 seconds per launch and 120 seconds for the harness to start.
