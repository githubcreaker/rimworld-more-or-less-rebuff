"""Exercise the harness's startup warning check without RimWorld."""

import hashlib
import os
import runpy
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

TESTS = Path(__file__).resolve().parents[1]
WARNINGS = [
    "[More or Less Rebuff] " + text
    for text in (
        "BrokeUpWithMeMood: BrokeUp sets its limit, strength and duration, MLRTest_Copycat leaves it alone",
        "MLRTest_Copycat: MLRTest_Missing",
        "MLRTest_Copycat: defaultOpinionLimit of -5",
        "MLRTest_NotMemory: Naked isn't a memory",
        "MLRTest_NotMemory left out",
        "MLRTest_NotSocial: MLRTest_SnubbedMood isn't social",
        "MLRTest_NotSocial left out",
        "MLRTest_Empty left out",
        (
            "both name MLRTest_Jilted, one as a penalty and the other as a buff, "
            "MLRTest_Jilted sets its limit, strength and duration, MLRTest_Admired leaves it alone"
        ),
        "MLRTest Bad Name: settings file can't hold it, left out",
    )
]


def counter_source():
    """Use the pinned counter from the adjacent checkout or the launcher's cache."""
    name = "InGame/TestLogMark.cs"
    pin = (TESTS / "Release/common.sha256").read_bytes()
    digest = next(
        line.split()[0]
        for line in pin.decode().splitlines()
        if line.endswith("  " + name)
    )
    source = TESTS.parent.parent / "rimworld-common/Tests" / name
    if (
        source.is_file()
        and hashlib.sha256(data := source.read_bytes()).hexdigest() == digest
    ):
        return data
    launcher = runpy.run_path(str(TESTS / "run.py"))
    source = launcher["cache_root"]() / launcher["pin_revision"](pin) / "Tests" / name
    if not source.is_file():
        subprocess.run(
            [sys.executable, "-I", str(TESTS / "run.py"), "validate"],
            check=True,
            timeout=180,
        )
    data = source.read_bytes()
    if hashlib.sha256(data).hexdigest() != digest:
        raise AssertionError(f"{source} differs from the pinned counter")
    return data


@unittest.skipUnless(
    shutil.which("dotnet") or os.environ.get("GITHUB_ACTIONS"), "needs the .NET SDK"
)
class StartupWarnings(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        folder = tempfile.TemporaryDirectory()
        cls.addClassCleanup(folder.cleanup)
        cls.root = Path(folder.name)
        (cls.root / "TestLogMark.cs").write_bytes(counter_source())
        shutil.copy(TESTS / "InGame/Harness/MLRTestWarnings.cs", cls.root)
        shutil.copy(TESTS / "Runner/WarningProbe.cs", cls.root)
        (cls.root / "Probe.csproj").write_text(
            """<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net$(BundledNETCoreAppTargetFrameworkVersion)</TargetFramework>
    <OutputType>Exe</OutputType>
  </PropertyGroup>
</Project>""",
            encoding="utf-8",
        )
        subprocess.run(
            ["dotnet", "build", "--disable-build-servers", "-o", "out", "-v:q"],
            cwd=cls.root,
            check=True,
            timeout=180,
        )

    def check_log(self, scenario, entries, expected, *, level="Warning"):
        result = subprocess.run(
            ["dotnet", "out/Probe.dll", scenario, level],
            input="".join(f"{count} {text}\n" for count, text in entries),
            text=True,
            cwd=self.root,
            capture_output=True,
            timeout=30,
            check=True,
        )
        self.assertStartsWith(result.stdout, expected)
        self.assertEqual(len(result.stdout.splitlines()), 1)

    def test_one_warning_per_mistake_and_load(self):
        for scenario in ("addon", "addon-on", "addon-language"):
            loads = 2 if scenario == "addon-language" else 1
            with self.subTest(scenario=scenario):
                self.check_log(scenario, [(1, w) for w in WARNINGS] * loads, "PASS")
        self.check_log("addon-language", [(2, w) for w in WARNINGS], "PASS")

    def test_extra_folded_warning_fails_even_with_the_right_entry_count(self):
        for scenario, loads in (("addon", 1), ("addon-language", 2)):
            entries = [(1, w) for w in WARNINGS] * loads
            entries[0] = (2, WARNINGS[0])
            with self.subTest(scenario=scenario):
                self.check_log(scenario, entries, f"FAIL {10 * loads + 1} warnings")

    def test_unexpected_warning_fails_even_when_all_ten_match(self):
        entries = [(1, w) for w in WARNINGS] + [(2, "[More or Less Rebuff] extra")]
        self.check_log("addon", entries, "FAIL 12 warnings")

    def test_correct_total_cannot_hide_a_missing_warning(self):
        entries = [(2, w) for w in WARNINGS]
        entries[:2] = [(3, WARNINGS[0]), (1, WARNINGS[1])]
        self.check_log("addon-language", entries, "FAIL 20 warnings")

    def test_only_mod_messages_count_without_the_addon(self):
        self.check_log("addon-off", [(8, "[Another mod] warning")], "PASS")
        self.check_log("main", [(2, WARNINGS[0])], "FAIL")

    def test_only_warnings_with_the_mod_prefix_count(self):
        entries = [(1, w) for w in WARNINGS]
        for level in ("Message", "Error"):
            with self.subTest(level=level):
                self.check_log("addon", entries, "FAIL 0 warnings", level=level)
                self.check_log("main", entries, "PASS", level=level)
        self.check_log("main", [(2, "[Other] quoting " + WARNINGS[0])], "PASS")
        self.check_log(
            "addon", [(1, "[Other] " + w) for w in WARNINGS], "FAIL 0 warnings"
        )

    def test_each_entry_must_match_exactly_one_mistake(self):
        warnings = WARNINGS.copy()
        warnings[3] += ", left out"
        warnings[4] = "[More or Less Rebuff] unrelated warning"
        for scenario, loads in (("addon", 1), ("addon-language", 2)):
            with self.subTest(scenario=scenario):
                self.check_log(
                    scenario,
                    [(loads, w) for w in warnings],
                    f"FAIL {10 * loads} warnings",
                )
