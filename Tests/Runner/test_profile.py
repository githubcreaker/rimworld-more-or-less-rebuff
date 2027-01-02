"""More or Less Rebuff's scenario contract, independent of the shared runner."""

import tomllib
import unittest
import xml.etree.ElementTree as ET
from pathlib import Path

TESTS = Path(__file__).resolve().parents[1]
GAME = TESTS / "InGame"
BASE = ["$extras", "$mod", "mlrtest.harness"]
ADDON_FIRST = ["$extras", "mlrtest.addon", "$mod", "mlrtest.harness"]
ADDON_LAST = [*BASE, "mlrtest.addon"]

# Launch, previous settings, quick start, mod order. The harness changes language
# at the main menu. The two add-on sequences must start from the same settings.
LAUNCHES = (
    ("main", None, True, BASE),
    ("reload", "main", True, BASE),
    ("language", "main", False, BASE),
    ("german", "main", False, BASE),
    ("addon", "main", True, ADDON_FIRST),
    ("addon-off", "addon", True, BASE),
    ("addon-on", "addon-off", True, ADDON_FIRST),
    ("addon-language", "addon-on", False, ADDON_FIRST),
    ("addon-last", "main", True, ADDON_LAST),
    ("addon-last-off", "addon-last", True, BASE),
    ("addon-last-on", "addon-last-off", True, ADDON_LAST),
    ("addon-last-language", "addon-last-on", False, ADDON_LAST),
    ("remove", "main", True, [*BASE, "mlrtest.remover"]),
    ("restore", "remove", True, BASE),
    ("save", None, True, BASE),
    ("load", "save", False, BASE),
)


class RebuffProfile(unittest.TestCase):
    def setUp(self):
        self.profile = tomllib.loads((GAME / "runner.toml").read_text(encoding="utf-8"))
        release = TESTS / "Release/release.toml"
        settings = tomllib.loads(release.read_text(encoding="utf-8"))
        self.build = settings["build"]
        self.mod = settings["mod"]
        self.tests = settings["tests"]

    def test_publication_metadata(self):
        self.assertEqual(
            self.mod["metadata"],
            {
                "name": "More or Less Rebuff",
                "github": "githubcreaker/rimworld-more-or-less-rebuff",
                "manifest_branch": "master",
                "preview_ratio": [16, 9],
            },
        )

    def test_selected_icon_artwork(self):
        self.assertEqual(
            self.mod["copies"]["About/ModIcon.png"],
            "Assets/Icons/ModIcon-GreenSigns.png",
        )

    def test_mod_build_needs_no_harmony_and_grants_the_harness_access(self):
        project = ET.parse(TESTS.parent / self.build["project"])
        self.assertIsNone(project.find(".//RimWorldUseHarmony"))
        self.assertFalse(project.findall(".//Reference"))
        self.assertFalse(project.findall(".//PackageReference"))
        self.assertEqual(
            [item.get("Include") for item in project.iter("InternalsVisibleTo")],
            ["MLRTestHarness"],
        )

    def test_harness_references_the_mod_project_without_harmony(self):
        project = ET.parse(GAME / "Harness/MLRTestHarness.csproj")
        self.assertIsNone(project.find(".//RimWorldUseHarmony"))
        self.assertEqual(
            [
                (item.get("Include"), item.findtext("Private"))
                for item in project.iter("ProjectReference")
            ],
            [("../../../Source/MoreOrLessRebuff/MoreOrLessRebuff.csproj", "false")],
        )
        self.assertFalse(project.findall(".//Reference"))
        self.assertFalse(project.findall(".//PackageReference"))

    def test_release_runs_both_configurations_without_workshop_mods(self):
        self.assertIs(self.tests["standard_configs"], True)
        self.assertEqual(self.tests["scenarios"], [row[0] for row in LAUNCHES])
        baseline = next(g for g in self.tests["groups"] if g["name"] == "baseline")
        self.assertEqual(baseline["configs"], ["core", "all"])
        self.assertFalse(baseline.get("mods"))
        self.assertFalse(self.tests.get("base_mods"))
        self.assertFalse(self.tests.get("skips"))

    def test_only_core_pairs_the_language_checks(self):
        self.assertEqual(
            self.profile["batch"],
            [{"scenarios": ["language", "german"], "standalone": ["baseline/all"]}],
        )

    def test_screenshot_owners(self):
        self.assertEqual(
            self.profile["screenshots"],
            {
                "main": [
                    "settings-window.png",
                    "settings-window-long-texts.png",
                    "settings-window-buffs.png",
                ],
                "addon": ["settings-window-addon.png"],
                "german": ["settings-window-german.png"],
            },
        )

    def test_harness_and_translation(self):
        self.assertEqual(self.profile["prefix"], "MLR")
        self.assertEqual(self.profile["settings"], "MoreOrLessRebuffMod")
        self.assertEqual(self.profile["layout"], "per-config")
        self.assertEqual(self.profile["dll_field"], "moreorlessrebuff")
        self.assertEqual(self.profile["mod_folder"], "MLRTest_MoreOrLessRebuff")
        self.assertFalse(self.profile.get("use_mod_flag"))
        self.assertTrue(self.profile.get("check_mod_order", True))
        self.assertEqual(
            self.profile["overlays"]["MLRTest_Harness/Languages"], "Languages"
        )
        self.assertTrue(
            (GAME / "Languages/German/Keyed/MoreOrLessRebuff.xml").is_file()
        )
        self.assertEqual(self.profile["local"]["MLRTest_Harness"], "Harness")
        ids = {
            ET.parse(GAME / folder / "About/About.xml").findtext("packageId")
            for folder in self.profile["local"].values()
        }
        self.assertEqual(ids, {"mlrtest.harness", "mlrtest.remover", "mlrtest.addon"})
        self.assertEqual(ids, set(self.tests["runner_mods"]))

    def test_german_switches_at_the_main_menu(self):
        # The harness tests the change from English after the menu opens.
        launch = self.profile["defaults"] | self.profile["scenario"]["german"]
        self.assertFalse(launch["quick"])
        self.assertEqual(launch.get("language", "English"), "English")

    def test_settings_and_launch_arguments(self):
        for name, parent, quick, mods in LAUNCHES:
            with self.subTest(launch=name):
                launch = self.profile["defaults"] | self.profile["scenario"].get(
                    name, {}
                )
                self.assertEqual(launch.get("parent"), parent)
                self.assertEqual(launch.get("quick", True), quick)
                self.assertFalse(launch.get("draw"))
                self.assertFalse(launch.get("settings"))
                self.assertEqual(launch["mods"], mods)
                self.assertEqual(
                    launch.get("harness", name), name.replace("addon-last", "addon")
                )
                # Repeating the screenshots in the second order would overwrite them.
                expected = (
                    "-mlrtestaddon=last"
                    if name.startswith("addon-last")
                    else "-mlrtestshots={out}"
                )
                self.assertEqual(launch["args"], [expected])
