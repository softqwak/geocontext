import json
import re
import unittest
from pathlib import Path


DOCS = Path(__file__).resolve().parents[1] / "docs"


class DocsNavigationTests(unittest.TestCase):
    def test_sections_match_landing_cards(self):
        menu = (DOCS / "toc.yml").read_text(encoding="utf-8")
        links = re.findall(r"^  href: (.+)$", menu, re.MULTILINE)
        self.assertEqual(links[0], "index.md")
        self.assertLessEqual(len(links), 7)
        home = (DOCS / "index.md").read_text(encoding="utf-8")
        cards = re.findall(r'<a href="([^"]+)"><i ', home)
        self.assertEqual(len(cards), len(links) - 1)
        for section, card in zip(links[1:], cards):
            folder = DOCS.parent / section
            toc = (folder / "toc.yml").read_text(encoding="utf-8")
            first = re.search(r"^  href: (.+)$", toc, re.MULTILINE)
            self.assertEqual((folder / first[1]).resolve(), DOCS.parent / card)

    def test_russian_brand(self):
        config = json.loads((DOCS / "docfx.json").read_text(encoding="utf-8"))
        for key in ("_appTitle", "_appName"):
            self.assertEqual(config["build"]["globalMetadata"][key], "Геоконтекст")
