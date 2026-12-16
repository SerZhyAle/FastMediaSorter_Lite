"""Refresh the product-name outlines from the pinned Manrope ExtraBold source."""

import argparse
import hashlib
import json
import os
import shutil
import subprocess
from pathlib import Path

from fontTools.pens.basePen import BasePen
from fontTools.pens.transformPen import TransformPen
from fontTools.ttLib import TTFont


FONT_SHA256 = "d0639be45d0af36e798172419d7bd173c4bd4f29e2b76cbb69db1d11bf8b0a40"
ROOT = Path(__file__).resolve().parent.parent


class OutlinePen(BasePen):
    def __init__(self, glyphs):
        super().__init__(glyphs)
        self.commands = []

    def _append(self, command, *points):
        coordinates = " ".join(f"{value:.3f}".rstrip("0").rstrip(".") for point in points for value in point)
        self.commands.append(command + coordinates)

    def _moveTo(self, point):
        self._append("M", point)

    def _lineTo(self, point):
        self._append("L", point)

    def _curveToOne(self, control1, control2, endpoint):
        self._append("C", control1, control2, endpoint)

    def _closePath(self):
        self.commands.append("Z")


def sha256_file(path: Path) -> str:
    """Compute SHA-256 via `filedo hash <path> nohist --json`, falling back to hashlib."""
    if os.environ.get("FILEDO_CLI_DISABLE") != "1":
        candidates = [
            os.environ.get("FILEDO_CLI_EXE") or "",
            shutil.which("filedo") or "",
            r"C:\GD\tc\SZA\_APP\filedo.exe",
        ]
        exe = next((c for c in candidates if c and Path(c).is_file()), None)
        if exe:
            try:
                proc = subprocess.run(
                    [exe, "hash", str(path.resolve()), "nohist", "--json"],
                    capture_output=True,
                    text=True,
                    check=False,
                )
                lines = [ln.strip() for ln in proc.stdout.splitlines() if ln.strip()]
                if proc.returncode == 0 and lines and lines[-1].startswith("{"):
                    payload = json.loads(lines[-1])
                    if payload.get("exitCode", proc.returncode) == 0:
                        digest = (payload.get("data") or {}).get("hash")
                        if isinstance(digest, str) and len(digest) == 64:
                            return digest.lower()
            except Exception:
                pass
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("font", type=Path, help="Pinned Manrope variable TTF; see docs/contracts/PRODUCT-IDENTITY.md.")
    args = parser.parse_args()
    if sha256_file(args.font) != FONT_SHA256:
        parser.error("The font does not match the pinned Manrope input.")

    facts = json.loads((ROOT / "scripts/site-facts.json").read_text(encoding="utf-8-sig"))
    product = next(edition["name"] for edition in facts["editions"] if edition["id"] == "full")
    first, second = product.split(" & ", 1)
    with TTFont(args.font) as font:
        glyphs = font.getGlyphSet(location={"wght": 800})
        characters = font.getBestCmap()
        em = font["head"].unitsPerEm
        pen = OutlinePen(glyphs)
        width = 0
        for line, baseline in ((first, em), (f"& {second}", em * 2)):
            offset = 0
            for char in line:
                glyph = glyphs[characters[ord(char)]]
                glyph.draw(TransformPen(pen, (1, 0, 0, -1, offset, baseline)))
                offset += glyph.width
            width = max(width, offset)
    svg = (
        f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {width:.3f} {em * 2.3:.3f}">\n'
        '<!-- Manrope ExtraBold, The Manrope Project Authors, SIL Open Font License 1.1 -->\n'
        f'<path fill="#FFFFFF" d="{"".join(pen.commands)}"/>\n</svg>\n'
    )
    (ROOT / "assets/identity/master/wordmark.svg").write_text(svg, encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
