# More or Less Rebuff

A RimWorld mod that tones down or turns up the mood and opinion penalties of failed romance, with settings for each penalty. The same settings are there for three romance buffs, which stay as in the game until you change them.

By default, each of these mood penalties applies once at most, instead of stacking:

- Failed to romance someone.
- Someone failed to romance me.
- Someone broke up with me.
- Someone cheated on me.
- Someone divorced me.
- Someone rejected my marriage proposal.

The three buffs are for getting married, getting some lovin' and attending a wedding.

More or Less Rebuff was inspired by [Less Rebuff](https://github.com/DingoDjango/Less-Rebuff) by KapTaiN_KaVerN and Dingo ([Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=774543761)), an XML patch with no settings that sets the stack limit of each of these mood penalties to 1, as the Less Rebuff preset here does. Don't run both. The game loads that mod (`Dingo.LessRebuff`) alongside this one with only a warning, but this mod reads each limit after other mods' patches, so the Vanilla preset would keep that mod's limit of 1 on mood penalties instead of the game's own.

## Settings

Options > Mod options > More or Less Rebuff has two tabs, Rebuffs for the penalties and Buffs for the buffs. Each lists its events, and those another mod adds (see [For mod authors](#for-mod-authors)), with a row for the event's mood effect and one for its opinion effect. Each row has three settings:

- **Stack limit**: how many of the penalty or buff a colonist can have at once, from anyone for mood and about the same person for opinion.
- **Strength**: how strong it is, from 10% to 200% of the game's own, in steps of 10%.
- **Duration**: how long it lasts, from 10% to 200% of the game's own, in steps of 10%.

The two tabs work the same way. What follows says "penalty" for the Rebuffs tab, and holds for a buff on the Buffs tab too, unless it says otherwise. [The buffs](#the-buffs) has what differs.

Each limit goes from 0, which turns the penalty off, to 10, or to the game's own limit, or the event's default, if that is higher. A limit of 0 keeps colonists from getting the penalty, but not the ones they have, which wear off as usual. The row's mood strength and duration still apply to those; only an opinion strength, which each penalty keeps from when the colonist got it, does nothing then, and is dimmed. Where one thought gives both of an event's penalties, both limits apply to it, so 0 in either turns both off. The other limit is then dimmed, and each limit's tooltip says why. A thought's other limit, which the page doesn't set (for an opinion thought, how many of it a colonist can have from anyone; for a mood thought, about the same person), counts too, so if another mod sets it to 0, the page shows the penalty as off in the same way. For the first two events, the opinion penalties also hold back repeated romance attempts. A colonist tries on their own to romance someone only while each has an opinion of at least 5 of the other, and with Biotech, you can order an attempt only while the other's opinion of the colonist is above 5, which only the second event's opinion penalty holds back. With those opinion limits at 0, only the colonists' other opinions do. The "Someone failed to romance me" mood penalty comes only when the colonist's opinion of that person, counting this attempt's opinion penalty, is 0 or lower, so with that opinion penalty off, it comes less often. Where another mod has removed the game's own mood limit, the page shows "no limit". A colonist then still has at most one of the penalty about each person. Another about that person, or with the same label, such as one about someone else with the same name, renews that one instead, so it lasts its full time again.

A value is white where it differs from the game's own, and gray where it is the same. Its tooltip gives the game's own value, and for a strength or duration, the penalty or days it gives, such as "-2.5 mood, where the game has -5". A strength's is from the thought's first stage, the only one the game's own romance thoughts have. The tooltip says so where another mod's thought has more, and where an opinion penalty isn't a whole number, it says how the game rounds it, never to less than 1 point. Each event name's tooltip lists the event's mood and opinion effects as the game defines them. Another mod can have an event's opinion thought give mood too, as Way Better Romance does with +15 for the honeymoon phase of "Got married". That mood has no row of its own, so the event's tooltip lists it, and each of the event's values says that only the opinion row's limit and duration change it. Where that thought's stages give different mood, the tooltips give each stage's, such as "0 / +15". A name or header too long for its space, as a translation might have, is cut short with "...", and its tooltip starts with it in full. If the rows don't all fit, they scroll. On the Rebuffs tab, three presets set every penalty's limits, and Vanilla also every strength and duration. None of them changes a buff:

| Preset | Mood | Opinion | Strength and duration |
| --- | --- | --- | --- |
| Vanilla | as in the game | as in the game | 100% |
| Less Rebuff (the default) | 1 | as in the game | as they are |
| Less Rebuff + opinion | 1 | 1 | as they are |

In the game, the mood limits are 5, 5, 2, 2, 2 and 5 (in the order above). Only the first two events stack opinion, up to 5 times each about the same person (−10 and −15 each, up to −41 and −61). The others already allow one per person. These are the penalties and how long they last:

| Event | Mood | Opinion |
| --- | --- | --- |
| Failed to romance someone | −5 for 3 days | −10 for 10 days |
| Someone failed to romance me | −3 for 3 days | −15 for 10 days |
| Someone broke up with me | −15 for 25 days | −50 for 60 days |
| Someone cheated on me | −20 for 25 days | −70 for 120 days |
| Someone divorced me | −20 for 30 days | −70 for 180 days |
| Someone rejected my marriage proposal | −18 for 25 days | −30 for 60 days |

Changes apply at once, in a game in progress too, and reach the penalties colonists already have, except for opinion strength. An opinion penalty keeps the strength it had when the colonist got it, so a change applies to new ones. A shorter duration ends the penalties already older than it, within a few seconds. An opinion penalty fades out over the last 30% of its duration, so a new duration also changes how much one that colonists already have counts. A longer one can bring a fading penalty back to full, and a shorter one makes it fade sooner. Lowering a limit doesn't take away penalties colonists already have. The extra ones go the next time the colonist gets the same penalty (for opinion, about the same person), or when they wear off. The settings are kept in RimWorld's `Config` folder, not in saves, so the mod is safe to add to or remove from a game in progress. The opinion penalties colonists have keep, in the save, the strength they started with, so after you remove the mod, those keep it until they wear off.

### The buffs

By default, each of the three buffs is as in the game. The Buffs tab has one preset, Vanilla, which gives every buff the game's own values again and leaves the penalties alone. A buff another mod adds can have default limits of its own, which Vanilla replaces too. These are the three, how long they last and how many of each the game allows:

| Event | Mood | Opinion |
| --- | --- | --- |
| Got married | +40 for 30 days, 1 at once | +40 for 30 days, 1 per person |
| Got some lovin' | +8 for 3 days, 10 at once | +6 for 3 days, no limit per person |
| Attended a wedding | +20 for 10 days, 10 at once | none |

- **Got married**: each spouse gets the mood buff, and the opinion buff about the other. With Ideology, some colonists can have more than one spouse, and the mood buff from each marriage counts in full, so with a limit of 3, three marriages give +120. If two spouses go by the same name, though, the game counts the second one's buff for less, as if both were about the same person. At 1, as in the game, the newest marriage's buff replaces the one before, or renews it if both spouses go by the same name. A divorce, or a spouse's death, sale or kidnapping, takes away the mood buffs of all the colonist's marriages at once. The opinion limit counts each spouse on their own, and a colonist can normally marry the same person again only after a divorce, which takes the opinion buff about them away. So there, a limit above 1 normally does the same as 1. A spouse's death, sale or kidnapping takes away the opinion buffs about every spouse. The tooltips of both limits say so.
- **Got some lovin'**: one thought gives both the mood and the opinion buff, so both limits apply to it, 0 in either turns both off, and the mood row's duration is for both. More lovin' with the same partner counts for less each time. A love enhancer, in either partner, makes the mood buff half as strong again, on top of the strength set here.
- **Attended a wedding**: the guests within 18 tiles of either spouse as they get married get this one. The couple don't. As it's about no one in particular, each extra one counts for less than the one before.

## How it works

The events are defs, in `1.7/Defs/RomanceEventDefs.xml`, each naming the game's thoughts it sets, and whether it is a buff. The game loads them at startup, and again when you change language in the options, which replaces every def without restarting. The mod finds the new ones then, through a def of its own (`1.7/Defs/MoreOrLessRebuff.xml`) that the game calls on every load, so it needs no Harmony. Each time the game has loaded the thoughts, and again whenever the settings change, the mod changes these fields of them:

- A mood thought's `stackLimit` caps how many of it a colonist can have at once. Another mod can make it negative, which the page shows as "no limit". That removes the cap, but the game still merges a new memory of an ordinary mood thought (`Thought_Memory`, the class of each of the game's six, and of two of the three buffs) into one the colonist has in the same group, and renews that one instead. Two memories of a thought group when they are about the same person or have the same label, and are of the same stage, or of any where the thought's stages stack (`stagesStack`). The game merges once there are as many in that group as the limit, so with a negative limit always, and renews the oldest in the group. Where every stage's label names the person (`{0}`), a colonist then keeps at most one about each person, and people with the same name can share one, as their labels match. Where none does, they keep only one in all, as long as the stages don't stack or all have the same label. Where the stages don't stack, either is for each stage on its own. The page says so, with the rule. For any other thought, such as one with some labels that name the person and some that don't, it gives the rule alone, which always holds, rather than a count. A social memory (`Thought_MemorySocial`) never merges.
- An opinion thought's `stackLimitForSameOtherPawn` caps how many of it a colonist can have about one person, which is all that person's opinion counts. Its `stackLimit` (300) counts across everyone and is left alone, because lowering it would make a colonist forget one person's penalty when another gave the same one. The game counts the per-person limit for each of the thought's stages on its own, unless they stack (`stagesStack`); the game's own romance opinion thoughts have one stage each.
- Strength scales each stage's `baseMoodEffect` of a mood thought, and `baseOpinionOffset` of an opinion thought. The game reads a mood penalty's effect from its stage each time, but a colonist's opinion penalty copies its stage's offset when they gain it, and keeps it in the save. The game counts opinion in whole numbers. It adds up a colonist's penalties from one thought about the same person, those of each stage on their own where the thought's stages don't stack, and rounds each total before adding it to the opinion, but never to less than 1 point. A mood effect that an opinion thought has as well is left alone, unless an event on the page names that thought as its mood thought. Each stage is scaled from the value it had when More or Less Rebuff first saw it, so a stage another mod adds later, before the others or after, is scaled from its own value, and the others keep theirs.
- Duration scales the thought's `durationDays`, which the game reads each time, so a penalty older than a new, shorter duration goes at the colonist's next check of their memories, within a few seconds. The game also works out an opinion penalty's fade each time, from its age as a share of the duration. It counts in full until a point the thought sets (`lerpOpinionToZeroAfterDurationPct`, 70% for each of the game's six, and for the buffs'), then falls evenly to 0 at the end. A colonist's penalty that another mod gave a duration of its own keeps that. A thought that gives two of the page's effects, as the mood and opinion thought of one event, such as lovin's, or of two, has one duration. The first of them on the page sets it, and the other shows "shared".

Past either limit, the oldest goes, so at 0 the thought goes as soon as the colonist gains it. The game reads both each time a colonist gains a new one, but not when another mod renews one the colonist has (`TryGainMemoryFast`), which makes it last longer, also at 0. The mod changes the thoughts once the game has loaded and every mod's startup code has run, along with what that code itself queues to run when loading ends. Before that, it records the values the thoughts have then, which the Vanilla preset, the percentages and the page's tooltips use. Settings another mod's startup code applies sooner wait until then, so the mod never records its own values as the game's. So a change another mod makes as the game starts counts as the game's own value, and your settings still apply after it. A limit you set to the game's own value is saved as "vanilla", so it follows the game if a later version or another mod changes it. The presets save what they say. Vanilla follows the game, as do the Less Rebuff preset's opinion limits, and every 1 stays 1, even where the game's own limit is also 1. Limits are saved by event, under its def's name, once you set them, with a preset or a button, also where they equal the event's default. That way, if a later version or an update to the mod that adds the event changes that default, a limit you set stays as you set it. Only the limits you never set follow the default. Strengths and durations are saved likewise, as percentages, only where they aren't 100%. A percentage outside 10% to 200% in a hand-edited file loads as 100%.

## For mod authors

Another mod can add romance events to the settings page, or change or remove More or Less Rebuff's own, in XML alone. It needs no reference to More or Less Rebuff's DLL, and the mods can load in either order.

### Adding an event

Declare a `MoreOrLessRebuff.RomanceEventDef` in your mod's `Defs`, with `MayRequire` set to More or Less Rebuff's package ID:

```xml
<MoreOrLessRebuff.RomanceEventDef MayRequire="githubcreaker.MoreOrLessRebuff">
  <defName>MyMod_Jilted</defName>
  <label>jilted</label>
  <description>The colonist's lover left them for someone else.</description>
  <moodThought>MyMod_JiltedMood</moodThought>
  <opinionThought>MyMod_Jilted</opinionThought>
</MoreOrLessRebuff.RomanceEventDef>
```

- `MayRequire`: without More or Less Rebuff, the game skips the def before it looks up its type, so it logs no error.
- `defName`: names the event's limits, strengths and durations in the players' settings files, so keep it the same from one version to the next, and start it with something of your own, such as your mod's name. Use only letters, numbers, underscores and dashes, as in any `defName`. More or Less Rebuff's own penalties are `Rebuffed`, `HadToRebuff`, `BrokeUp`, `CheatedOn`, `Divorced` and `ProposalRejected`, and its buffs `GotMarried`, `GotSomeLovin` and `AttendedWedding`.
- `label`: the event's name on the page, which capitalizes it. `description`, if you give one, starts the name's tooltip, before the thoughts' effects. Translate both with `DefInjected`, as any def's.
- `buff`: `true` puts the event on the Buffs tab, in that tab's words, and out of reach of the Rebuffs tab's presets. Without it, the event is a penalty, on the Rebuffs tab.
- `moodThought`, `opinionThought`: the `defName`s of the event's thoughts. Leave either out for an event that has only one. The page sets the mood thought's `stackLimit` and the opinion thought's `stackLimitForSameOtherPawn`, scales each stage's `baseMoodEffect` and `baseOpinionOffset`, and the thoughts' `durationDays`. A memory to which your mod gives a duration of its own (`durationTicksOverride`) keeps it, whatever the page's duration. The opinion thought must be a social memory, whose `thoughtClass` implements `ISocialThought`, as `Thought_MemorySocial` does, since only such a thought gives an opinion of someone. If it gives mood too, name it as the `moodThought` as well, or else the page has no row for that mood, and only says in the tooltips what changes it. Likewise, if the mood thought gives opinion too, name it as the `opinionThought` as well, or else the page has no row for that opinion, which the mood limit and duration still change, and no tooltip says so. An opinion thought that builds up and fades its own way, as `Thought_MemorySocialCumulative` does, ignores its duration, so the page's duration does nothing for it. Where a thought has several stages, a strength's tooltip gives the first's effect, and says so. If the first stage is null, the tooltip gives no effect, and shows only while the penalty is off, to say what the strength still does. If it has several stages that don't stack (no `stagesStack`), the game counts the per-person limit for each stage on its own, so a colonist can have that many of each stage about the same person; the limit's tooltip on the page says so. The page doesn't set a thought's other limit, an opinion thought's `stackLimit` or a mood thought's `stackLimitForSameOtherPawn`, but at 0 the game keeps none of the thought, and the page then shows the penalty as off.
- `defaultMoodLimit`, `defaultOpinionLimit`: the limits for a player who hasn't set them. A player who has, with a preset or a button, keeps their own, also one that equals your default, so a default you change in an update reaches only those who never set that limit. A default above 10, and above the game's own limit, raises the highest the page offers for your event, so the player can always get back to it. Without them, or with -1, they follow the game, so adding More or Less Rebuff changes nothing about your thoughts until the player does. If your event's limits then differ from the current preset's, as a mood thought that the game lets stack does under the Less Rebuff preset, the page shows Custom while the settings match no preset. With a mood default of 1, your event stacks as More or Less Rebuff's own do by default, and the Less Rebuff preset still shows as current. With any default other than the game's own limit, the Buffs tab shows Custom until the player presses its Vanilla.
- `moodLimitNote`, `opinionLimitNote`: what a player should know about that limit in particular, if anything. The limit's tooltip gives it after the game's own limit, in a paragraph of its own. Translate them with `DefInjected` too.

On each tab, your events come after More or Less Rebuff's own, in the order the game loads them, and that tab's presets set them too.

### Changing or removing an event

Patch More or Less Rebuff's defs. A mod that replaces one of the game's romance thoughts gives the event its new thought with the second of these patches. More or Less Rebuff only sets the thought an event names, and doesn't change which thoughts colonists get, so the first patch has the game give the new one. The game gives five of the six penalties' mood thoughts through the opinion thought's `thoughtToMake`, as `BrokeUpWithMe` gives `BrokeUpWithMeMood`. The sixth, `FailedRomanceAttemptOnMeLowOpinionMood`, comes from the game's code, so replacing it takes code of your own.

```xml
<!-- The game gives your thought in place of its own. -->
<Operation Class="PatchOperationReplace">
  <xpath>Defs/ThoughtDef[defName="BrokeUpWithMe"]/thoughtToMake</xpath>
  <value>
    <thoughtToMake>MyMod_BrokeUpMood</thoughtToMake>
  </value>
</Operation>
<!-- More or Less Rebuff sets it. -->
<Operation Class="PatchOperationConditional">
  <xpath>Defs/MoreOrLessRebuff.RomanceEventDef[defName="BrokeUp"]/moodThought</xpath>
  <match Class="PatchOperationReplace">
    <xpath>Defs/MoreOrLessRebuff.RomanceEventDef[defName="BrokeUp"]/moodThought</xpath>
    <value>
      <moodThought>MyMod_BrokeUpMood</moodThought>
    </value>
  </match>
</Operation>
```

Without the first patch, colonists still get the game's thought, which keeps the game's values, while the page sets yours. `PatchOperationConditional` makes the second do nothing, with no error, when More or Less Rebuff isn't loaded. The players' settings stay with the event's `defName`, so they apply to the new thought. Removing the whole def with `PatchOperationRemove` removes the event.

### What More or Less Rebuff checks

Each of these logs a warning starting with `[More or Less Rebuff]`, once each time the game loads its defs:

- **Only memories.** The game reads both limits when a colonist gains a memory, so an event leaves a thought that isn't one alone. Some situational thoughts use `stackLimit` their own way.
- **Social opinion thoughts.** An event leaves an opinion thought that isn't social alone. Such a thought gives no opinion, and the per-person limit applies to any memory about someone, so it would cap the thought's mood penalties about each person instead, and at 0 turn them off.
- **One event per limit.** If two events name the same mood thought, or the same opinion thought, the first on the page sets its limit, strength and duration, and the other leaves it alone. The same goes for a thought that a penalty names as its mood thought and a buff as its opinion thought, or the other way around, as its limits and duration would then go together across the two tabs. The first of the two in the order of `RomanceThoughts.All` sets it, so More or Less Rebuff's own event comes before another mod's.
- **Missing thoughts.** A thought the game doesn't have, as when the mod that adds it isn't loaded, shows as "not in this game".
- **Events with nothing to set.** An event with no thought left to set is left off the page.
- **Names the settings file can't hold.** The settings file is XML and names each value after its event, so an event whose `defName` can't be part of an XML name, as one with a space, is left off the page.
- **Defaults below -1.** They follow the game.

The players' settings are kept by `defName` also for events that aren't in the game, so when your mod is turned off and on again, its events get their settings back. A preset sets only what the page shows. It leaves alone the settings of a thought an event doesn't set or the game doesn't have, and of a duration shown as "shared". A thought that gives both of an event's effects, or effects of two events, takes its duration from the first on the page, with no warning, and the page shows "shared" for the other. Both its limits apply to it, as the game keeps a memory only while both allow it, so while either is 0 the page shows the other effect as off too.

### Reloading

A change of language in the options reloads every def, events included. Dev mode's hot reload only updates the defs already loaded, so it picks up a change to an event, but adding or removing one takes a restart or a change of language. A hot reload gives a thought from the XML its values again, but not one your mod makes in code, so More or Less Rebuff gives every thought it changed the game's own values back as the reload starts, and its settings again once it ends. Such a thought keeps its own values, and the settings never apply to the ones they gave it.

### From C\#

`RomanceThoughts.All` lists the events, penalties and buffs, each kind in the page's order, and `RomanceThoughts.Named(defName)` finds one. An event's `IsBuff` says which it is; `MoreOrLessRebuffMod.Settings.MoodLimit(event)` and `OpinionLimit(event)` give its limits in effect, and `MoodStrength`, `OpinionStrength`, `MoodDuration` and `OpinionDuration` the percentages set for it. A thought lasts as long for every effect it gives, so where one gives two effects on the page, as lovin's does, only the first one's duration applies. The event's `SetsMoodDuration` and `SetsOpinionDuration` say whether its mood or opinion effect sets its thought's duration, and the settings' `MoodDurationInEffect(event)` and `OpinionDurationInEffect(event)` give the duration in effect. The settings' `ApplyPreset` and `CurrentPreset` are for the penalties alone, and `ResetBuffs` and `BuffsAsInGame` do the same for the Buffs tab's Vanilla. `RomanceThoughts.Apply(settings)` gives the thoughts the settings' values. Called before the game has loaded its defs, as from your mod's constructor, or while it loads them, from when it reads More or Less Rebuff's own def, before those of the mods that load after it, until More or Less Rebuff has recorded the game's values for that load, it waits and gives them then, in place of the player's, until settings are applied again, as when the player changes them or the game loads its defs again; the last settings given that way are the ones given. The game's next load of its defs makes new ones, so look an event up again rather than keep it. While a change of language loads new defs, `All` is empty, and once they are loaded it lists the new events, also before More or Less Rebuff has applied its settings.

## Translating

The settings page and its title use one language file. Event names and descriptions come from the events' defs. [TRANSLATING.md](TRANSLATING.md) shows how to translate either part, check the result and send it in.

## Building

The mod's DLL, `More or Less Rebuff/1.7/Assemblies/MoreOrLessRebuff.dll`, is built from `Source/MoreOrLessRebuff` with the .NET 10 SDK or a later one, against RimWorld 1.7's own `Assembly-CSharp.dll` and `UnityStubs.dll`:

```bash
dotnet build Source/MoreOrLessRebuff -c Release
```

The project looks for RimWorld where Steam installs it by default:

- macOS: `~/Library/Application Support/Steam/steamapps/common/RimWorld`
- Windows: `C:\Program Files (x86)\Steam\steamapps\common\RimWorld`
- Linux: `~/.local/share/Steam/steamapps/common/RimWorld`, or else `~/.steam/steam/steamapps/common/RimWorld`

Only the macOS one is tested. RimWorld 1.7 keeps those DLLs beside the game's executable, no longer in a `Managed` folder. They are in `RimWorld.app/Contents/MacOS` on macOS, and in the install folder itself on Windows, where 1.7 mod templates reference them too. Linux is assumed to match Windows. For a game installed elsewhere, such as in another Steam library, pass its folder with `-p:RimWorldInstallDir="/path/to/RimWorld"`, or the folder that holds the DLLs with `-p:RimWorldManagedDir="/path/to/folder"`.

Only a Release build writes the mod's DLL. Any other build, such as a plain `dotnet build` or Rider's Build (Debug by default), goes to `Source/MoreOrLessRebuff/bin/Debug/` and leaves the committed DLL alone.

This also copies the mod into the `Mods` folder of that install (as `Mods/MoreOrLessRebuff`), ready to try or to upload to the Steam Workshop. On macOS that's `RimWorld.app/Mods` in the install folder, where RimWorld 1.7.5031 and later look for local mods; elsewhere it's `Mods` in the install folder:

```bash
dotnet build Source/MoreOrLessRebuff -c Release -p:DeployToRimWorld=true
```

Direct deployment works offline with the usual build tools. In an IDE,
select Release and set `DeployToRimWorld` to `true`. Deployment requires a
Release build. Ordinary builds and design-time checks leave `Mods` alone.

The copy mirrors the `More or Less Rebuff` folder, so a file in the copy that isn't in that folder is deleted. Keep only the mod's files there. The deploy needs `-c Release`, and with any other build it stops with an error. It also stops when the build writes the DLL anywhere but the mod folder's `1.7/Assemblies/MoreOrLessRebuff.dll`, as with `-o` or another `AssemblyName`, which would leave an older DLL there to copy. `-p:RimWorldModsDir="/path/to/Mods"` names another `Mods` folder, and `-p:RimWorldModFolderName=Name` another folder in it. Because of the mirror, the deploy stops before it copies or deletes anything unless that folder is the mod's own. The name must be a single folder name, so the folder is directly in `Mods`, and the folder must be missing, empty or a copy of this mod, whose `About/About.xml` has the same `packageId`. It must also be a real folder, not a link or a file, and hold no links, as the copy and the mirror would write and delete through them, in files outside it. It is compared with the mod folder here with every link in both paths followed, so a `Mods` folder that links to this repository can't pass for another. The destination must also be free of Git checkouts. Each deploy copies every file, so a file in the copy that was changed is always replaced. After the first Workshop upload, RimWorld writes `About/PublishedFileId.txt` into that copy, and the next deploy copies it back here, to be committed.

## Shared development tools

[`rimworld-common`](https://github.com/githubcreaker/rimworld-common) supplies
shared checks and a game test runner. Players can use the mod without these
tools. With Git and Python 3.14 or newer, run these commands from the mod's
repository root without starting RimWorld.

```bash
python3 -I Tests/run.py validate
python3 -I Tests/run.py xml
```

[GitHub Actions](.github/workflows/xml.yml) runs the
[shared workflow](https://github.com/githubcreaker/rimworld-common#check-mods-on-github)
at the pinned `rimworld-common` commit. It checks the pin, XML, game profile
and scenario tests on Python 3.14 and the latest stable Python 3 release
(`3.x`). If `python3 --version` shows an older version, use `python3.14`
in the commands above.

The `Build the C# code` job compiles the mod and its in-game tests without
RimWorld installed. A compiler warning in the mod's code fails the job.
It also rehearses a deploy on temporary copies and checks that the targets of
any Harmony patches exist, though this mod has none.
Release builds still use the installed game.

Direct builds of the mod use [ModBuild.targets](Tests/ModBuild.targets) from this
checkout. They work without a separate copy of `rimworld-common`.
[Directory.Build.targets](Directory.Build.targets) gives CodeQL the RimWorld
and Harmony types from NuGet when the game is absent. Builds with the game
installed use the local DLLs. The mod itself needs no Harmony reference.
[Update the package versions in the shared
project](https://github.com/githubcreaker/rimworld-common#when-rimworld-or-harmony-updates).

The separate `Repository checks` job runs once on Python 3.14. It checks
Python with `ruff check`, `ruff format --check` and `ty check`, Markdown with
`rumdl`, shell scripts with `ShellCheck` and workflows with `actionlint`.
It also parses XML, MSBuild and TOML files and runs the Vale checks.
Vale's review of Python comments and docstrings is informational.

The first run gets the commit in `Tests/Release/common.sha256`
from a neighboring `rimworld-common` checkout or GitHub. The launcher checks
the revision and checksums and shares the cached copy across mods. Later
runs can use it offline. To try local framework edits, use
`python3 -I Tests/run.py --dev validate` with `../rimworld-common` checked out.
Release checks still follow the selected mod revision's pin.

To use newer shared tools, [update the pin](https://github.com/githubcreaker/rimworld-common#manage-common-revisions)
with `pins update`. It also sets the workflow commit and refreshes
`Tests/ModBuild.targets`, `Directory.Build.targets`, `Tests/Directory.Build.props`
and `Tests/Deploy/RimWorld.targets`. Edit these files in `rimworld-common`.
Commit the refreshed copies with the pin and workflow.

### Development workflow

Before the first release, add player-facing changes to the existing
`## 1.0.0` entry in [CHANGELOG.md](CHANGELOG.md). After that release,
keep the published version while fixes accumulate. Start a single
`## Unreleased` section above the numbered entries with the first change
players need to know about.

Run the development check from the repository root to include local edits.

```bash
python3 -I Tests/run.py release check --development --worktree
```

Rebuild the DLL after code changes and run the relevant [tests](#tests).
When ready to publish, follow the [release guide](Tests/Release/README.md#development-and-release-checks)
to check the version and prepare the download.

## Tests

`python3 -I Tests/run.py game` builds the mod and runs it in RimWorld 1.7.5031 or later, unattended, with no expansion and then with all five, and reports each check. It covers the defaults, every preset, real stacking with generated colonists, each penalty's and buff's strength and duration, how colonists lose the marriage buffs, both tabs of the settings page, clicked as a player would, saving and loading the settings, a colony saved and loaded again after a restart, changes of language, to German too, dev mode's hot reload, and another mod's events, loaded before More or Less Rebuff or after it, through turning that mod off and on again, and a change of language with it loaded, and one of the mod's own events that another mod removes with a patch, whose settings are kept for when it's back. Before anything else, each run lists the versions of the game and of any other mods it loads, and warns about those that differ from the versions last tested, which `Tests/InGame/tested-mods.tsv` lists. `--check-mods` only lists them, and `--record-mods` records them after a run that passed. See [Tests/InGame/README.md](Tests/InGame/README.md).

For a release, run `python3 -I Tests/run.py release check --worktree` before committing. Use `release qualify` to build the download from the commit and test it in the game. Publishing remains a manual step. See [Tests/Release/README.md](Tests/Release/README.md). The XML check also runs alone and on GitHub on every push.

Run `python3 -I Tests/run.py xml` to check the display name, GitHub address and source link in `About/About.xml`. The same command checks both links in `About/Manifest.xml` and the PNG data, 16:9 aspect ratio and size limit (below 1 MiB) of `About/Preview.png`. Both `release check` and `release qualify` include these checks.

Run the following checks from the repository root.

```bash
python3 -I -m unittest discover -s Tests/Runner
python3 -I Tests/run.py test-runner --all
python3 -I Tests/run.py test-deploy
```

Before the first group, `test-runner --all` runs the [property tests](Tests/Properties)
once with the installed game's DLLs. They check percentage steps, missing thoughts and limit settings
with 256 generated cases per rule. To run them alone without starting
RimWorld, use `python3 -I Tests/run.py test-properties`. If a case fails,
the output includes the command to repeat it. GitHub compiles these tests
with reference assemblies and leaves execution to the local rehearsal.

The [profile tests](Tests/Runner/test_profile.py) check the settings each scenario inherits, the order of the add-on and the remover, and the arguments the harness needs. The [warning tests](Tests/Runner/test_warnings.py) run the harness's check of the mod's startup warnings on made-up log entries. They need the .NET SDK and are skipped on a computer without it. The shared runner uses a stand-in for RimWorld to rehearse all 32 scenarios in 31 launches with the installed game's DLLs. Use `python3 -I Tests/run.py game` to run the actual checks in RimWorld.

`test-deploy` exercises both `python3 -I Tests/run.py deploy` and the build's `DeployToRimWorld` option on temporary copies. It checks that a deployment mirrors the mod, leaves the rest of `Mods` alone and changes nothing when a safety check fails.

## Checking the docs

[rumdl](https://github.com/rvben/rumdl) checks the Markdown's formatting. [Vale](https://vale.sh) checks the spelling and wording of the Markdown docs, the mod's name and description in `About/About.xml`, the English strings in `Languages`, any text players see in `Defs` and the comments in the C# code. Install both (`brew install rumdl vale` on macOS), then run these from the repository root:

```bash
rumdl check .
python3 -I Tests/run.py vale
python3 -I Tests/run.py test-vale
```

rumdl's settings in `.rumdl.toml` keep its default rules except line length, as many paragraphs and list items are one long line. `rumdl fmt` fixes what it can.

The first Vale command runs the required checks with this mod's settings. The second runs the shared regression tests against those settings. Use `python3 -I Tests/run.py vale --only python` for an informational review of Python comments and docstrings. The first run can fetch the pinned revision of `rimworld-common`. The old `python3 .vale/lint.py` command still runs the required checks.

With no file names, `vale` through the launcher checks tracked files and new files that Git includes. To check specific files, give their paths relative to the folder you run it from. It prints one line per alert, `file:line:column: level: rule: message`, and exits 1 if any alert is an error. Vale reads only prose, so the script also scans every text file in the repository, or each file named, for curly quotes, and reports them as errors, including those in code, strings, scripts and XML comments. The rules are for English, so language files in other languages, such as `Languages/German`, are never checked, even when named. It needs Python 3.14 or newer and no extra packages. The script reads the C# comments itself, because Vale on its own skips the rest of a line after a `<see/>` or `<paramref/>` tag and all of `<param>` and `<returns>`. On Markdown and XML files, plain `vale` (`vale README.md`) works the same. For XML, Vale runs `xsltproc`, which macOS includes.

Vale's settings are in `.vale.ini`, based on those of [`rimworld-same-room-lovin`](https://github.com/githubcreaker/rimworld-same-room-lovin). They use Vale's built-in rules and three of this repository's own, in `.vale/styles/MoreOrLessRebuff`. Curly quotes and British spellings are errors. The third rule warns when lovin' is missing its apostrophe. Vale's own spelling check accepts British forms too, so `AmericanSpelling.yml` lists the common ones (`colour`, `behaviour`, `-ise` and so on); add others as they turn up. Vale doesn't read string literals in the code, such as the test harness's check names, so check those by eye. The rules need no `vale sync`. The release check treats warnings as failures too. Add words Vale doesn't know to `.vale/styles/config/vocabularies/MoreOrLessRebuff/accept.txt`, one per line. Vale then also holds the text to the case written there, so `GitHub` in that list flags `github` in the docs; write a word that can start a sentence as `[Dd]ecompiled`. Mark code names as code instead, with backticks in Markdown and `//` comments and `<c>` in `///` doc comments.

## Checking the code

`.editorconfig` sets Rider's C# inspections as in [`rimworld-same-room-lovin`](https://github.com/githubcreaker/rimworld-same-room-lovin). The naming rules are off, as RimWorld's public fields are lowerCamelCase and the test harness's public types start with `MLR`, and so are suggestions that only change the code's style. Rider's allocation hints stay on. The test harness references the mod's project, not its built DLL, so Rider's solution-wide analysis counts the tests' uses of the mod's code and doesn't report members that only the tests use as unused. With these settings, what Rider still reports is in the test harness and on purpose. It reports exact comparisons of numbers that must match exactly, such as two heights from the same computation, and the `Game` parameter that RimWorld's `GameComponent` constructor needs.

The same file turns off the .NET SDK analyzers' rules that clash with RimWorld's conventions, such as the one against public fields. A build with the recommended set then reports nothing, for the mod and for the harness, and the mod's DLL comes out the same. These commands run that build:

```bash
dotnet build Source/MoreOrLessRebuff -c Release --no-incremental -p:AnalysisLevel=latest-recommended
dotnet build Tests/InGame/Harness -c Release --no-incremental -p:AnalysisLevel=latest-recommended
```

The harness imports its build settings and compiles the shared C# helpers from [`rimworld-common`](https://github.com/githubcreaker/rimworld-common), which it looks for in a checkout beside this repository. If yours is elsewhere, add `-p:RimWorldCommonTests=/path/to/rimworld-common/Tests` to the second command.

## Credits

- Less Rebuff, which inspired this mod, by KapTaiN_KaVerN and Dingo: <https://github.com/DingoDjango/Less-Rebuff>
