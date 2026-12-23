# Translating More or Less Rebuff

The [English file](More%20or%20Less%20Rebuff/Languages/English/Keyed/MoreOrLessRebuff.xml) contains the settings, including the title in Options (`MoreOrLessRebuff_SettingsCategory`). Its comments explain where each text appears. You can translate as little as one entry.

## Making the file

1. In `More or Less Rebuff/Languages`, use the language name from the game's `Data/Core/Languages`. For example, use `German` for `German (Deutsch)`. The full name also works. Keep all the files for a language in the same folder.
2. Copy the English file to `Languages/German/Keyed/MoreOrLessRebuff.xml` under `More or Less Rebuff`, changing `German` to your language.
3. Translate the text between the tags. Keep the tags, their capitalization and the UTF-8 encoding. Write `&amp;` for `&` and `&lt;` for `<`.
4. Omit an untranslated entry, including its tags. The game shows the English text and, in developer mode, marks missing keyed translations with accented letters.

## Placeholders

Keep each `{0}`, `{1}` and `{2}` that the English text uses. You can change their order and repeat them. The comments explain what each one means in that text.

- In `MoreOrLessRebuff_Percent`, `{0}` is a whole number from 10 to 200. Put the percent sign and any space where your language needs them. The game can also apply its grammar functions here.
- In `MoreOrLessRebuff_MoodTip` and `MoreOrLessRebuff_OpinionTip`, `{0}` is the game's thought label, `{1}` the effect and `{2}` the duration. The game supplies the translated thought names and units of time. The game still adjusts the words beside the label, such as a Korean particle written `(은)는` or a French `de` before a vowel. The mod uses "..." for the other person.
- In `MoreOrLessRebuff_LimitTip`, `{0}` can be a number or the translated text for "off" or "no limit". Use plain `{0}` where the wording must work for all three. A function such as `numCase` needs a number.
- In these three tooltip entries you control the capitals. In other texts with placeholders, the game capitalizes the first letter after a period, a colon or another end of a sentence. Here it doesn't, so write each capital your language needs. Thought labels keep their own capitals.
- Keep "Less Rebuff" as the name of the original mod. Keep the labels short. A label that doesn't fit is cut short on the page and shown in full in its tooltip.

## Event names and descriptions

The six [events](More%20or%20Less%20Rebuff/1.7/Defs/RomanceEventDefs.xml) have their English names and descriptions in their defs. To translate them, create `Languages/German/DefInjected/MoreOrLessRebuff.RomanceEventDef/RomanceEventDefs.xml`. For each event, use its exact `defName` followed by `.label` or `.description`. Here is the first event in English.

```xml
<?xml version="1.0" encoding="utf-8"?>
<LanguageData>
  <Rebuffed.label>failed to romance someone</Rebuffed.label>
  <Rebuffed.description>The colonist tried to romance someone and was turned down.</Rebuffed.description>
</LanguageData>
```

The other names are `HadToRebuff`, `BrokeUp`, `CheatedOn`, `Divorced` and `ProposalRejected`. Leave the defs and their names unchanged, as saved settings use those names. Start the label with a small letter unless your language needs a capital. The settings page capitalizes it and has room for about 45 letters on one line.

## What changes with the language

The settings, event labels and tooltips follow the game's language. RimWorld supplies thought labels and units of time. If another mod adds an event, its author supplies the label and description. An event with no label shows its `defName`.

Changing languages leaves the colony's history and your saved settings alone. The mod stores settings under stable event names, so leave each `defName` unchanged.

The mod's diagnostic messages in `Player.log` stay in English so players and mod authors can compare reports. The Mods screen reads the name and description from `About/About.xml` and shows a fixed preview image. Language files do not change them.

## Checking it

From the repository root, with Git and Python 3.14 or later, run the XML check.

```bash
python3 -I Tests/run.py xml
```

It checks the XML, keys and placeholder names against English, and checks event names and fields against the defs. In the game, turn on developer mode and look for errors in the log. Check the settings title, percentages, event labels and tooltips, including the ones that show thought names.

The [in-game tests](Tests/InGame/README.md) include `python3 -I Tests/run.py game --config core german`. This uses test files in `Tests/InGame/Languages` to check translations and English fallback. Leave those files for the tests and check your wording in the game yourself.

## Sending it in

Open a [pull request](https://github.com/githubcreaker/rimworld-more-or-less-rebuff/pulls) or attach the files to an [issue](https://github.com/githubcreaker/rimworld-more-or-less-rebuff/issues). Translations must be written by someone fluent in the target language. Please do not submit machine-generated translations.

In a pull request, list each new file under `files` in the `[mod]` section of [Tests/Release/release.toml](Tests/Release/release.toml). Include only the files you added, with paths relative to `More or Less Rebuff`.

```toml
    "Languages/German/Keyed/MoreOrLessRebuff.xml",
    "Languages/German/DefInjected/MoreOrLessRebuff.RomanceEventDef/RomanceEventDefs.xml",
```

You can also publish a separate translation mod with the same `Languages` directory layout and load it after More or Less Rebuff. When the English text changes, existing translations stay as they were until someone updates them.
