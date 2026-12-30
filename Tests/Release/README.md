# Releasing More or Less Rebuff

The [shared release tool](https://github.com/githubcreaker/rimworld-common/blob/main/Tests/Release/RELEASE.md) builds the download and runs the in-game tests on its extracted files. Publishing remains a manual step. Use Git and Python 3.14 or later. The [in-game tests](../InGame/README.md) also need RimWorld and the .NET SDK.

[Tests/run.py](../run.py) checks the shared revision and file hashes in `Tests/Release/common.sha256`. Keep this mod's [release settings](release.toml), [game profile](../InGame/runner.toml) and [metadata checks](check.sh) here. The [shared tools guide](https://github.com/githubcreaker/rimworld-common#readme) covers updating the pin.

## Workshop images and descriptions

Run `python3 -I Tests/run.py --dev xml` to test the Workshop checks in the
neighboring `rimworld-common` checkout before updating the pin. CI and
release commands use the pinned revision.

Keep `About/Preview.png` below 1 MiB (1,048,576 bytes). RimWorld uses it
on the Mods page and uploads it to the Workshop.

Run each new or changed PNG file through
[ImageOptim](https://imageoptim.com/mac) before committing it. It makes
the file smaller without changing how the image looks.

Copy `Assets/Icons/ModIcon-GreenSigns.png` to `About/ModIcon.png`
when updating the icon. The release check uses `[mod.copies]` to compare
the two files byte for byte. Only the copy under `About/` ships.
Check that the icon is clear in the loading screen's mod list and in
**Options > Mod options**.

To use a texture instead, set `<modIconPath>`
to its key under `Textures/`, without the extension. Include each image
in `mod.files`. The checker verifies PNG structure and checks that each
supported game version loads the named texture.

Keep each Workshop description within 8,000 UTF-8 bytes, including spaces.
The checker counts each line break as two bytes (`CRLF`), even when the
XML file uses `LF`. RimWorld sends the description only on the first upload.

## Development and release checks

Run the development check from the repository root as you work.

```bash
python3 -I Tests/run.py release check --development --worktree
```

- **Before the first release**, keep the `## 1.0.0` heading in [CHANGELOG.md](../../CHANGELOG.md) and update its notes as you go. Keep the project, About.xml and Manifest.xml at `1.0.0`.
- **Between releases**, leave the published version and tag in place. Add player-facing notes under one nonempty `## Unreleased` heading above the numbered entries. Commit and push fixes as usual while the manifest version stays the same.
- **When preparing an update**, choose the new version, rename the draft to `## X.Y.Z` using that number and update the project and both XML files. Keep the version change local until the download is available, as [the publishing steps](#releasing-by-hand) explain.

`--worktree` includes local edits and uses the working tree's pin. Omit it to check the latest commit and its pin. With `--development`, the newest numbered entry still matches the mod version. An existing version tag must be annotated and point to the selected commit or an ancestor. For the working tree, the check uses HEAD. The launcher's separate `--dev` option selects local tools.

For the first release and every update, run the strict check without `--development` before committing. It requires the numbered entry first and rejects a working tree whose version already has a tag. Run `qualify` on the release commit and `verify` after tagging it. Only `check` accepts `--development`.

```bash
python3 -I Tests/run.py release check --worktree
python3 -I Tests/run.py release qualify --out ~/MoreOrLessRebuff-release/1.0.0
python3 -I Tests/run.py release verify --report ~/MoreOrLessRebuff-release/1.0.0/release-report.json
```

A rehearsal with `qualify --worktree` writes a report and exits with status 1 even when all checks pass because a snapshot cannot be published. Inspect `problems`, `tests` and `not_eligible_because` in `release-report.json`.

The preview tests run `check.sh` with `xmllint`, which comes with macOS. To run the [XML and version check](../../.github/workflows/xml.yml) and check the test settings without starting the game, use these commands.

```bash
python3 -I Tests/run.py xml
python3 -I Tests/run.py validate
python3 -I -m unittest discover -s Tests/Runner
```

## What this mod's settings say

- **The metadata.** The package ID is `githubcreaker.MoreOrLessRebuff` and the Manifest's identifier `MoreOrLessRebuff`. The version is in three places, which must agree: `<modVersion>` in `More or Less Rebuff/About/About.xml`, `<version>` in `About/Manifest.xml` and `<Version>` in `Source/MoreOrLessRebuff/MoreOrLessRebuff.csproj`. About.xml declares support for 1.7 and is incompatible with Less Rebuff (`Dingo.LessRebuff`), with no `<...ByVersion>` element to change either for a version.

- **The files.** The DLL, the two Defs files, About.xml, Manifest.xml, `About/ModIcon.png`, `About/Preview.png`, the English text and `LICENSE.txt`, which is the repository's `LICENSE`. The download's folder is `MoreOrLessRebuff`, the folder name a deploy gives the mod in `Mods`. More or Less Rebuff isn't on the Steam Workshop yet, so `release.toml` gives no `workshop_id`, and there is no `About/PublishedFileId.txt`: the first release makes the item.

- **The changelog**, [CHANGELOG.md](../../CHANGELOG.md), and the tag, `v<version>`.

- **The translations.** Every `MoreOrLessRebuff_` key in `Source` or the [list the game tests use](../InGame/Harness/Translations/TranslationKeys.cs) must have English text. Include keys the code builds from parts when updating the list. The check skips comments and saved field names in `Scribe_*.Look`. The XML check compares shipped translations and [test translations](../InGame/Languages) with English separately. It checks each event name and its `label` and `description` fields against the event defs. See [TRANSLATING.md](../../TRANSLATING.md).

- **The docs**, with rumdl and the shared `vale` command, as the [main README](../../README.md#checking-the-docs) says.

- **The rest of the metadata**, with `check.sh`, run as the last of the lint commands: About.xml's name is "More or Less Rebuff" and its `<url>` the repository, and its description has a "Source:" line with that address. Manifest.xml's `<manifestUri>` is its own address on `master` and its `<downloadUri>` the repository. The script checks that `About/Preview.png` has 16:9 dimensions and is smaller than 1 MiB. The shared XML check validates the PNG data.

- **The build**, run again by `qualify` to compare the DLL with the committed one, against the game's DLLs, and never deploying:

  ```text
  dotnet build Source/MoreOrLessRebuff -c Release --disable-build-servers --no-incremental -warnaserror -nologo -p:DeployToRimWorld=false
  ```

## The tests

The shared runner uses [runner.toml](../InGame/runner.toml) for the [16 scenarios](../InGame/README.md#scenarios). Each loads More or Less Rebuff and the harness. `mlrtest.addon` supplies extra romance events in both load orders. `mlrtest.remover` removes one event with a patch.

The `baseline` group runs every scenario twice, once with no expansions (`core`) and once with all five (`all`). All 32 scenarios must pass with no skipped checks. Pairing `language` and `german` in `core` gives 31 launches. Add `--standalone` to `release qualify` for 32 fresh starts. The game draws offscreen. Neither Harmony nor Way Better Romance is part of this group. Inspect `tests/baseline/run.txt` and `tests/baseline/results/outcomes.tsv` in the output folder.

`qualify` lists the steps for publishing on the Steam Workshop. Check the preview image, the mod icon and the wording of the changelog by hand.

## Releasing, by hand

Push `master` last: Manifest.xml's `<manifestUri>` points at it, so mod managers would offer the new version as soon as its commit is there, before it can be downloaded. The Workshop item and the GitHub release come first, from the tag.

1. Confirm that the first changelog heading matches the version in `Source/MoreOrLessRebuff/MoreOrLessRebuff.csproj`, `About/About.xml` and `About/Manifest.xml`. Build the DLL and run `python3 -I Tests/run.py release check --worktree`. Then check whether Steam has updated the game since the in-game tests last ran.

   ```bash
   python3 -I Tests/run.py game --check-mods
   ```

   If anything differs, run the in-game tests with `python3 -I Tests/run.py game --record-mods`, with RimWorld closed, which takes about ten minutes, and fix what fails. Once it passes, `Tests/InGame/tested-mods.tsv` lists the new versions, and goes in the commit. Then commit, without pushing.

2. Run `qualify --out DIR` on that commit, with RimWorld closed. The versions of the game and the mods it tested with are in `DIR/tests/baseline/results/mods.tsv`.

3. Tag the commit with an annotated tag, as `git tag -a v1.0.0 -m "More or Less Rebuff 1.0.0"`, without pushing it, then run `verify --report DIR/release-report.json`.

4. Copy `DIR/extracted/MoreOrLessRebuff` into RimWorld's `Mods` folder, `RimWorld.app/Mods` in the game's folder on macOS, in place of the copy a deploy put there. For an update, copy the committed `About/PublishedFileId.txt` into it too, or the game makes a new Workshop item. Then check that folder, here with Steam's folder for the game on macOS:

   ```bash
   python3 -I Tests/run.py release verify --report DIR/release-report.json --staging "$HOME/Library/Application Support/Steam/steamapps/common/RimWorld/RimWorld.app/Mods/MoreOrLessRebuff"
   ```

5. Upload that folder from the game's mod list, in developer mode.

6. Push the tag alone, as `git push origin v1.0.0`, and make a GitHub release for it with the ZIP and its `.sha256` file, as `gh release create v1.0.0 DIR/MoreOrLessRebuff-1.0.0.zip DIR/MoreOrLessRebuff-1.0.0.zip.sha256 --verify-tag`.

7. Push `master`.

8. After the first publication, commit the `About/PublishedFileId.txt` the game wrote into the uploaded folder, give its ID as `workshop_id` in `release.toml`, and push.
