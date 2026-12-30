# Translating More or Less Rebuff

The [English file](More%20or%20Less%20Rebuff/Languages/English/Keyed/MoreOrLessRebuff.xml) contains the settings, including the title in Options (`MoreOrLessRebuff_SettingsCategory`). Its comments explain where each text appears. You can translate as little as one entry.

## Making the file

1. In `More or Less Rebuff/Languages`, use the language name from the game's `Data/Core/Languages`. For example, use `German` for `German (Deutsch)`. The full name also works. Match the spelling and capitals, because the game treats any other name as a separate language. Keep all the files for a language in the same folder. If the mod has both `German` and `German (Deutsch)`, the game reads only the full name.
2. Copy the English file to `Languages/German/Keyed/MoreOrLessRebuff.xml` under `More or Less Rebuff`, changing `German` to your language.
3. Translate the text between the tags. Keep the tags, their capitalization and the UTF-8 encoding. Write `&amp;` for `&` and `&lt;` for `<`.
4. Omit an untranslated entry, including its tags. The game shows the English text and, in developer mode, marks missing keyed translations with accented letters.

## Placeholders

Keep each `{0}`, `{1}` and `{2}` that the English text uses. You can change their order and repeat them. The comments explain what each one means in that text.

- In `MoreOrLessRebuff_Percent`, `{0}` is a whole number from 10 to 200. Put the percent sign and any space where your language needs them. The game can also apply its grammar functions here.
- In `MoreOrLessRebuff_MoodTip` and `MoreOrLessRebuff_OpinionTip`, `{0}` is the game's thought label, `{1}` the effect and `{2}` the duration. The game supplies the translated thought names and units of time. The game still adjusts the words beside the label, such as a Korean particle written `(은)는` or a French `de` before a vowel. The mod uses "..." for the other person.
- `MoreOrLessRebuff_MoodByStageTip` takes the same three, but its `{1}` lists the effects of a thought's stages, such as `0 / +15`.
- In `MoreOrLessRebuff_LimitTip`, `{0}` can be a number or the translated text for "off" or "no limit". Use plain `{0}` where the wording must work for all three. A form such as `_numCase`, which the game supports in Russian only, needs a number.
- In `MoreOrLessRebuff_LimitSharedMood_Desc` and `MoreOrLessRebuff_LimitSharedOpinion_Desc`, and their `Buff_` versions, `{0}` is an event's name, as the page shows it.
- In these eight tooltip entries you control the capitals. In other texts with placeholders, the game capitalizes the first letter after a period, a colon or another end of a sentence. Here it doesn't, so write each capital your language needs. Thought labels and event names keep their own capitals.
- Keep "Less Rebuff" as the name of the original mod. Keep the labels short. A label that doesn't fit is cut short on the page and shown in full in its tooltip.

## Penalties and buffs

The settings page has two tabs, one for penalties and one for buffs. A text that speaks of penalties has a version of its own for the Buffs tab, with `Buff_` in its name, such as `MoreOrLessRebuff_Buff_Footnote` beside `MoreOrLessRebuff_Footnote`. These are together at the end of the English file. Both tabs show the other texts, so word those to suit a penalty and a buff alike.

## Event names and descriptions

The nine [events](More%20or%20Less%20Rebuff/1.7/Defs/RomanceEventDefs.xml) have their English names and descriptions in their defs. To translate them, create `Languages/German/DefInjected/MoreOrLessRebuff.RomanceEventDef/RomanceEventDefs.xml`. For each event, use its exact `defName` followed by `.label` or `.description`. Here is the first event in English.

```xml
<?xml version="1.0" encoding="utf-8"?>
<LanguageData>
  <Rebuffed.label>failed to romance someone</Rebuffed.label>
  <Rebuffed.description>The colonist tried to romance someone and was turned down.</Rebuffed.description>
</LanguageData>
```

The other names are `HadToRebuff`, `BrokeUp`, `CheatedOn`, `Divorced` and `ProposalRejected`, and for the buffs, `GotMarried`, `GotSomeLovin` and `AttendedWedding`. `GotMarried` has two more texts, `GotMarried.moodLimitNote` and `GotMarried.opinionLimitNote`, which the tooltips of its limits show. Leave the defs and their names unchanged, as saved settings use those names. Start the label with a small letter unless your language needs a capital. The settings page capitalizes it and has room for about 45 letters on one line.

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

## Changing the mod's text

This part is for anyone who changes the mod's own texts, the code that shows them or the tests. Most of these rules come from mistakes that reviews found in one of the author's other mods. More or Less Rebuff already follows them.

### Texts and code

- **Give every text players see a key.** This includes the title in Options. The game names the settings file after the mod's folder and class, so a translated title leaves saved settings alone. An event's name and description belong in its def, in English.
- **Use the game's own words where it has them,** as for thought labels and units of time. Players then see those words in their language even if the mod has no translation. A label from the game can have placeholders for people the settings page doesn't know. `StageLabel` shows "..." in their place.
- **Look up a text when you show it.** A change of language loads every def again but doesn't run startup code again. A text copied at startup, or a def kept from before, stays in the old language. `MoreOrLessRebuffDef` tells the mod about each load, and the mod then finds the new thoughts. `PercentText` drops its cached texts when the language changes.
- **Keep each tab to its own kind.** A text that says "penalty" needs a version that says "buff", with `Buff_` after the prefix, and `TabKey` picks one. Write both keys out whole in the code, so that the release check finds them. A text both tabs show names neither. The game tests check this in English.
- **Keep a sentence in one text.** Pieces joined in the code force English word order on every language.
- **Pass a number as a number,** as `PercentText` does. `{0_multiple ? … : …}` fails if the code has already turned the number into text. Many languages need a different word after 2 than after 5, but the game's `_numCase` works in Russian only. Choose English wording that lets a translator keep the count apart from the word, as in "Days: {0}".
- **Use `AsWritten` for a text that quotes a label.** The game's `Translate` capitalizes the letter after a colon, a period or a line break in a text it fills in.
- **Leave room for longer words.** A translation can take half as much space again as English. Draw a label on one line with `FittedLabel`, and put the full text in its tooltip with `WithFullText`. Some of the game's controls, such as `Listing_Standard.RadioButton`, allow one line for a label of any length.
- **Write `\n` for a line break.** If you break the line in the XML file instead, the game also shows the spaces that indent it.
- **Explain each new text in a comment above it.** Say where it shows and what its placeholders hold. Name the words that should match the game's translation and those that must stay as they are, such as "Less Rebuff". Avoid words that a translator could read in two ways.
- **Add each new key to the [list the game tests use](Tests/InGame/Harness/Translations/TranslationKeys.cs).** The tests compare it with the English file in both directions. Add a new event's `defName` to the names under [Event names and descriptions](#event-names-and-descriptions).

### Tests

- **Never count on a text staying untranslated.** A real German translation would then fail the tests. Put a check that needs a text in English inside `WithTestGermanOnly`, which sets aside any German text that isn't the tests' own.
- **Check the game's language first.** If the game can't find the language it was asked for, it uses English and logs no error. A test that accepts whichever language loaded would still pass. The startup checks compare the language in every scenario. A new scenario that changes it also needs `switch_language` in [runner.toml](Tests/InGame/runner.toml).
- **Look for old defs after a change of language,** with `StaleDefChecks`. It names each field of the mod that still holds a def from before.
- **Keep rules for English away from translations.** `python3 -I Tests/run.py vale` skips language files in other languages, and `.vale.ini` turns the rules off for plain `vale`. Give any new spelling or wording check the same exception. The XML check still covers every language.
