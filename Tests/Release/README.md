# Releasing More or Less Rebuff

`release.py` builds one release candidate from a named commit. It runs the in-game tests on the files of that candidate's download, so the files players get are the ones that were tested. Nothing here tags, pushes, uploads or changes your mods: publishing stays a step done by hand, at the end. It needs Python 3.11 or later and nothing to install; the in-game tests need what [Tests/InGame/README.md](../InGame/README.md) lists.

These files came from [Old Wounds](https://github.com/githubcreaker/rimworld-old-wounds), another RimWorld mod (its repository's `Tests/Release` folder), at commit 708e631, unchanged:

| File | What it is |
| --- | --- |
| `release.py` | The release tool: `check`, `qualify` and `verify`. [RELEASE.md](RELEASE.md) describes what it checks, its settings, what it asks of the test runner, and how to use it in another mod. |
| `xmlcheck.py` | The XML check, which `check` runs first and which also runs alone. [XML.md](XML.md) describes it. |
| `test_release.py`, `test_xmlcheck.py` | Their tests. |
| `RELEASE.md`, `XML.md` | Their pages. |

[`release.toml`](release.toml), this page and [`check.sh`](check.sh) are this mod's own. `check.sh` checks what About.xml and Manifest.xml must say beyond what `release.py` checks, and the preview image (see below). To take a later fix, copy the other six files again, all from one commit of Old Wounds, and say which in the commit message.

From the repository root:

```bash
python3 Tests/Release/release.py check
python3 Tests/Release/release.py qualify --out ~/MoreOrLessRebuff-release/1.7.0
python3 Tests/Release/release.py verify --report ~/MoreOrLessRebuff-release/1.7.0/release-report.json
```

`check` reads the last commit; `check --worktree` reads the files as they are, committed or not. The tests of the tool and of the XML check run in a few seconds, without the game:

```bash
python3 -m unittest discover -s Tests/Release
```

The XML check alone, which GitHub also runs on every push ([`.github/workflows/xml.yml`](../../.github/workflows/xml.yml)), runs on Python 3.9 or later:

```bash
python3 Tests/Release/xmlcheck.py --mod "More or Less Rebuff" --version-file Source/MoreOrLessRebuff/MoreOrLessRebuff.csproj
```

## What this mod's settings say

- **The metadata.** The package ID is `githubcreaker.MoreOrLessRebuff` and the Manifest's identifier `MoreOrLessRebuff`. The version is in three places, which must agree: `<modVersion>` in `More or Less Rebuff/About/About.xml`, `<version>` in `About/Manifest.xml` and `<Version>` in `Source/MoreOrLessRebuff/MoreOrLessRebuff.csproj`. About.xml declares support for 1.7 and is incompatible with Less Rebuff (`Dingo.LessRebuff`), with no `<...ByVersion>` element to change either for a version.

- **The files.** The DLL, the two Defs files, About.xml, Manifest.xml, the preview image, the English text and `LICENSE.txt`, which is the repository's `LICENSE`. The download's folder is `MoreOrLessRebuff`, the folder name a deploy gives the mod in `Mods`. More or Less Rebuff isn't on the Steam Workshop yet, so `release.toml` gives no `workshop_id`, and there is no `About/PublishedFileId.txt`: the first release makes the item.

- **The changelog**, [CHANGELOG.md](../../CHANGELOG.md), and the tag, `v<version>`.

- **The translations.** Every `MoreOrLessRebuff_` key the code in `Source` names has an English text.

- **The docs**, with rumdl and `.vale/lint.py`, as the [main README](../../README.md#checking-the-docs) says.

- **The rest of the metadata**, with `check.sh`, run as the last of the lint commands: About.xml's name is "More or Less Rebuff" and its `<url>` the repository, and its description has a "Source:" line with that address. Manifest.xml's `<manifestUri>` is its own address on `master` and its `<downloadUri>` the repository, and its version is for a game version About.xml lists, as 1.7.0 is for 1.7. `About/Preview.png` is a 16:9 PNG of at most 1 MB, as the Workshop takes.

- **The build**, run again by `qualify` to compare the DLL with the committed one, against the game's DLLs, and never deploying:

  ```text
  dotnet build Source/MoreOrLessRebuff -c Release --disable-build-servers --no-incremental -warnaserror -nologo -p:DeployToRimWorld=false
  ```

## The tests

The runner is [`Tests/InGame/run.sh`](../InGame/run.sh), which keeps the contract [RELEASE.md](RELEASE.md#the-test-runner) gives with `--package`, `--inventory` and `--work`. Each configuration runs the 16 scenarios that [Tests/InGame/README.md](../InGame/README.md) describes, all with the mod. `release.toml` lists the test mods `run.sh` adds in `runner_mods`: `mlrtest.harness`, which runs the checks, `mlrtest.addon`, which adds romance events of its own, and `mlrtest.remover`, which removes one of the mod's events with a patch. A launch that loads any other mod than these, the configuration's expansions and the group's mods fails. One group, `baseline`, runs two configurations, `core`, with no expansion, and `all`, with all five, and no other mod: 32 launches, which with the rest of `qualify` took about ten minutes with RimWorld 1.7.5041. The harness skips checks only in a game run without a window, which a release doesn't use, so `release.toml` lists no skips, and any skip fails the group.

`qualify` says how to publish on the Steam Workshop, and lists what is left to check by hand: the preview image and the wording of the changelog.

## Releasing, by hand

Push `master` last: Manifest.xml's `<manifestUri>` points at it, so mod managers would offer the new version as soon as its commit is there, before it can be downloaded. The Workshop item and the GitHub release come first, from the tag.

1. Set the new version in `Source/MoreOrLessRebuff/MoreOrLessRebuff.csproj`, `About/About.xml` and `About/Manifest.xml`. Add its section to the changelog. Build the DLL and run `check --worktree`. Then check whether Steam has updated the game since the in-game tests last ran:

   ```bash
   Tests/InGame/run.sh --check-mods
   ```

   If anything differs, run the in-game tests with `Tests/InGame/run.sh --record-mods`, with RimWorld closed, which takes about ten minutes, and fix what fails. Once it passes, `Tests/InGame/tested-mods.tsv` lists the new versions, and goes in the commit. Then commit, without pushing.

2. Run `qualify --out DIR` on that commit, with RimWorld closed. The versions of the game and the mods it tested with are in `DIR/tests/baseline/results/mods.tsv`.

3. Tag the commit with an annotated tag, as `git tag -a v1.7.0 -m "More or Less Rebuff 1.7.0"`, without pushing it, then run `verify --report DIR/release-report.json`.

4. Copy `DIR/extracted/MoreOrLessRebuff` into RimWorld's `Mods` folder, `RimWorld.app/Mods` in the game's folder on macOS, in place of the copy a deploy put there. For an update, copy the committed `About/PublishedFileId.txt` into it too, or the game makes a new Workshop item. Then check that folder, here with Steam's folder for the game on macOS:

   ```bash
   python3 Tests/Release/release.py verify --report DIR/release-report.json --staging "$HOME/Library/Application Support/Steam/steamapps/common/RimWorld/RimWorld.app/Mods/MoreOrLessRebuff"
   ```

5. Upload that folder from the game's mod list, in developer mode.

6. Push the tag alone, as `git push origin v1.7.0`, and make a GitHub release for it with the ZIP and its `.sha256` file, as `gh release create v1.7.0 DIR/MoreOrLessRebuff-1.7.0.zip DIR/MoreOrLessRebuff-1.7.0.zip.sha256 --verify-tag`.

7. Push `master`.

8. After the first publication, commit the `About/PublishedFileId.txt` the game wrote into the uploaded folder, give its ID as `workshop_id` in `release.toml`, and push.
