"""Check the icon selected for the download and the Workshop preview."""

import shutil
import subprocess
import tempfile
import tomllib
import unittest
import zlib
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
CONFIG = tomllib.loads(
    (ROOT / "Tests/Release/release.toml").read_text(encoding="utf-8")
)


class ReleaseImages(unittest.TestCase):
    def test_selected_icon_artwork(self):
        self.assertEqual(
            CONFIG["mod"]["copies"]["About/ModIcon.png"],
            "Assets/Icons/ModIcon-GreenSigns.png",
        )


class Preview(unittest.TestCase):
    """Run the real metadata script on a temporary copy of the mod's About files."""

    def setUp(self):
        root = Path(self.enterContext(tempfile.TemporaryDirectory()))
        self.script = root / "Tests/Release/check.sh"
        self.script.parent.mkdir(parents=True)
        shutil.copyfile(ROOT / "Tests/Release/check.sh", self.script)
        about = Path(CONFIG["mod"]["folder"]) / "About"
        shutil.copytree(ROOT / about, root / about)
        self.preview = root / about / "Preview.png"

    def check_preview(self, success):
        result = subprocess.run(
            ["bash", str(self.script)],
            check=False,
            text=True,
            capture_output=True,
            timeout=15,
        )
        self.assertEqual(
            result.returncode, 0 if success else 1, result.stdout + result.stderr
        )
        status = "PASSED" if success else "FAILED"
        self.assertIn(f"{status} Preview.png", result.stdout)
        return result.stdout

    def test_shipped_preview_reports_dimensions_and_bytes(self):
        self.assertIn(["bash", "Tests/Release/check.sh"], CONFIG["release"]["lint"])
        output = self.check_preview(True)
        self.assertIn(f"{self.preview.stat().st_size} bytes", output)
        self.assertIn("16:9 dimensions", output)

    def test_incomplete_or_invalid_dimension_header(self):
        png = self.preview.read_bytes()
        for bad in (
            png[:24],
            png[:32],
            png[:12] + b"JUNK" + png[16:],
            png[:16] + bytes(8) + png[24:],
            png[:16] + (1).to_bytes(4) + png[20:],
        ):
            with self.subTest(length=len(bad), header=bad[:24]):
                self.preview.write_bytes(bad)
                self.check_preview(False)

    def test_preview_must_be_strictly_smaller_than_one_mib(self):
        png = self.preview.read_bytes()
        limit = 1 << 20
        for size in (limit - 1, limit, limit + 1):
            with self.subTest(size=size):
                # Pad with a valid text chunk just before the final IEND chunk.
                text = b"Note\0".ljust(size - len(png) - 12, b"x")
                chunk = b"tEXt" + text
                extra = len(text).to_bytes(4) + chunk + zlib.crc32(chunk).to_bytes(4)
                self.preview.write_bytes(png[:-12] + extra + png[-12:])
                self.assertEqual(self.preview.stat().st_size, size)
                self.assertIn(f"{size} bytes", self.check_preview(size < limit))
