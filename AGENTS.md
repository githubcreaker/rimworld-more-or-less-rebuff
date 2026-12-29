# Instructions for AI agents

Instructions for AI coding agents working in this repository. Claude Code reads them through `CLAUDE.md`, which
imports this file; other agents read this file directly.

## Text players see

Before changing text players see, the code that shows it or a test that depends on the language, read
[Changing the mod's text](TRANSLATING.md#changing-the-mods-text).

## RimWorld's own code

To see how the game does something, read the local decompile in `~/Developer/rimworld-decompiled`. Don't decompile the
game again. It holds the whole game, decompiled with ilspycmd, one git commit and tag per game version.

### Check the version first

Check both the game version and the Steam build ID. Steam can update the build without changing the version.
Each pair of commands prints the value from `MANIFEST.md` first and the installed value second.

```bash
manifest="$HOME/Developer/rimworld-decompiled/MANIFEST.md"
steamapps="$HOME/Library/Application Support/Steam/steamapps"

sed -n 's/^- Game: //p' "$manifest"
head -n 1 "$steamapps/common/RimWorld/RimWorld.app/Version.txt" | tr -d '\r'

sed -n 's/^- Steam build: //p' "$manifest"
awk -F '"' '$2 == "buildid" { print $4; exit }' "$steamapps/appmanifest_294100.acf"
```

If either pair differs, a value is missing or the decompile folder is missing, tell the user, who updates the
decompile from a session in that folder. Until then, decompile only the types you need with `ilspycmd -t <Type>`
into a scratch folder and say which game version and Steam build you read.

### What's where

- `src/Assembly-CSharp/<Namespace>/<Type>.cs`: the game. Namespaces are folders with dotted names, such as
  `src/Assembly-CSharp/RimWorld/MemoryThoughtHandler.cs` and `src/Assembly-CSharp/Verse.AI/Pawn_JobTracker.cs`.
- `src/RimWorld`, `src/Waylith*` and `src/UnityStubs`: the engine. RimWorld 1.7 runs on its own engine, Waylith, on
  .NET 10; `UnityStubs` implements the `UnityEngine` API that the game and mods still use. `src/Waylith.Windowing`
  holds the window systems, among them the offscreen one that `python3 -I Tests/run.py game` picks with `WAYLITH_BACKEND`.
- `data/<pack>/Defs`, `data/<pack>/Patches` and `data/<pack>/Languages/English`: the XML and English text of Core and
  each DLC, as shipped. For example, the twelve thoughts of this mod's six penalties, each event's mood thought and
  its opinion thought, are all in `data/Core/Defs/ThoughtDefs/Thoughts_Memory_Social.xml`. So are two of its buffs' four,
  `HoneymoonPhase` and `GotSomeLovin`, and the other two, `GotMarried` and `AttendedWedding`, are in
  `Thoughts_Memory_Gatherings.xml` beside it.
- `names/<Assembly>.txt`: the compiler-generated methods and types (lambdas, local functions, iterators), which the
  decompiled C# folds back into the method that declares them. Methods use the `Type:Method` form that Harmony's
  `AccessTools.Method` takes, such as `RimWorld.InteractionWorker_RomanceAttempt+<>c:<PartnerFactor>b__8_0`, a lambda
  in `InteractionWorker_RomanceAttempt.PartnerFactor`. Types use their full .NET names, with `+` separating nested
  types, as in `RimWorld.InteractionWorker_RomanceAttempt+<>c`.
- `MANIFEST.md`: the game version, Steam build, tool versions and the SHA-256 of each DLL.

The game code this mod works with most:

- `ThoughtDef`: `stackLimit`, `stackLimitForSameOtherPawn`, `durationDays` and its stages' `baseMoodEffect` and
  `baseOpinionOffset`, the values this mod sets.
- `MemoryThoughtHandler.TryGainMemory` and `Thought_Memory.TryMergeWithExistingMemory`, which apply the stack limits
  when a colonist gets a memory.
- `InteractionWorker_RomanceAttempt`, `InteractionWorker_Breakup`, `InteractionWorker_MarriageProposal` and
  `SpouseRelationUtility`, which give the six penalties' thoughts.
- `MarriageCeremonyUtility`, `JobDriver_Lovin` and `LordJob_Joinable_MarriageCeremony`, which give the three buffs'
  thoughts, and `SpouseRelationUtility` and `Pawn_RelationsTracker`, which take the marriage ones away again.
- `PlayDataLoader`, which loads the Defs at startup (`LoadAllPlayData`), again when the language changes (from
  `LanguageDatabase`) and on dev mode's hot reload (`HotReloadDefs`).

### Searching it

Search with `rg`, giving the path:

```bash
rg -n 'stackLimitForSameOtherPawn' ~/Developer/rimworld-decompiled/src
rg -F 'InteractionWorker_RomanceAttempt' ~/Developer/rimworld-decompiled/names/Assembly-CSharp.txt
rg -l '<defName>BrokeUpWithMeMood</defName>' ~/Developer/rimworld-decompiled/data
```

- To read a lambda's body, decompile its type to IL from the DLL archived for that version, `dlls/<tag>/`, as the
  decompiled C# doesn't show it under its own name:

  ```bash
  ~/.dotnet/tools/ilspycmd --disable-updatecheck -il -t RimWorld.InteractionWorker_RomanceAttempt \
    -r ~/Library/Application\ Support/Steam/steamapps/common/RimWorld/RimWorld.app/Contents/MacOS \
    ~/Developer/rimworld-decompiled/dlls/1.7.5041-rev1065/Assembly-CSharp.dll
  ```

- To see what a game update changed, list the versions with `git -C ~/Developer/rimworld-decompiled tag`, then diff
  two of them, such as `git -C ~/Developer/rimworld-decompiled diff <old tag> <new tag> -- names/` for renamed lambdas,
  or `-- src/Assembly-CSharp/RimWorld/MemoryThoughtHandler.cs` for one file.

### Limits

- Decompiled code is close to the original, not the original: there are no comments, and local variable names are made
  up.
- The XML is as shipped. The game changes Defs as it loads (patches, implied Defs, DLC content added to Core's Defs),
  so a Def in game can differ from its XML there. Other mods' patches change them too, such as Less Rebuff's, which
  sets the six penalties' mood thoughts' `stackLimit` to 1.
- It holds only the game. For another mod, read its files in its Workshop folder,
  `~/Library/Application Support/Steam/steamapps/workshop/content/294100/<id>`, and decompile its DLL, if it has one,
  into a scratch folder.

### Rules

- Treat the decompile as read only. Don't edit, commit or push anything there from this repository; its own
  `CLAUDE.md` says how it's kept up to date.
- Never copy the game's code or XML into this mod, its tests or its docs, or anywhere public (commits, issues, pull
  requests, the Steam page). Ludeon's EULA allows decompiling the game as a reference for mods, not passing its code
  around. Write this mod's code from scratch. To explain the game's behavior, name the type and method (such as
  `MemoryThoughtHandler.TryGainMemory`) and describe what it does.
