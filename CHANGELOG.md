# Changelog

What each version of More or Less Rebuff changes for players. The newest version comes first, and its heading is the version in `About/About.xml`. The [release guide](Tests/Release/README.md) explains how to check the version before publishing.

## 1.0.0

The first release, for RimWorld 1.7. Needs no other mod.

- Six mood penalties of failed romance apply once at most by default, instead of stacking: failed to romance someone, someone failed to romance me, someone broke up with me, someone cheated on me, someone divorced me, and someone rejected my marriage proposal.
- In Options > Mod options > More or Less Rebuff, set how many of each event's mood penalty a colonist can have at once, and how many of its opinion penalty about the same person, where 0 turns a penalty off. Set each penalty's strength and duration too, from 10% to 200% of the game's own.
- A Buffs tab has the same settings for three romance buffs: got married, got some lovin' and attended a wedding. They stay as in the game until you change them, and the tab's Vanilla button puts them back.
- On the Rebuffs tab, presets set the penalties' limits: Vanilla, which also puts every strength and duration back to the game's own, Less Rebuff, the default, and Less Rebuff + opinion, where opinion penalties don't stack either.
- Changes apply at once, in a game in progress too, with two exceptions. Opinion penalties and buffs colonists already have keep the strength they started with, and lowering a limit doesn't take away penalties or buffs they already have.
- Other mods can add their own romance events to the settings, penalties and buffs, in XML alone.
- Translations can change the settings title, use the game's grammar in percentages and tooltips, and supply event names and descriptions. Tooltips keep the capitalization of thought labels and event names, and handle placeholders inside other placeholders in thought labels.

**Existing saves.** More or Less Rebuff can be added to a game in progress, or removed from one, as its settings aren't kept in the save. After it is removed, opinion penalties and buffs colonists already have keep the strength it gave them until they wear off.

**Incompatible** with Less Rebuff (Dingo.LessRebuff), which inspired it. Both load, but with both, the Vanilla preset keeps Less Rebuff's limit of 1 on mood penalties instead of the game's own.
