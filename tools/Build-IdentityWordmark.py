"""Refresh the product-name outlines from the pinned Manrope ExtraBold source."""

import argparse
import hashlib
import json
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


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("font", type=Path, help="Pinned Manrope variable TTF; see docs/contracts/PRODUCT-IDENTITY.md.")
    args = parser.parse_args()
    if hashlib.sha256(args.font.read_bytes()).hexdigest() != FONT_SHA256:
        parser.error("The font does not match the pinned Manrope input.")

    facts = json.loads((ROOT / "tools/site-facts.json").read_text(encoding="utf-8-sig"))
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
