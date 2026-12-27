import re
import unittest
from pathlib import Path


BOOK = Path(__file__).resolve().parents[1] / "docs" / "book"


class BookTests(unittest.TestCase):
    def test_chapters_and_reading_order(self):
        index = (BOOK / "README.md").read_text(encoding="utf-8")
        chapters = re.findall(r"^\d+\. \[.*?\]\((.+?\.md)\)", index, re.M)
        menu = (BOOK / "toc.yml").read_text(encoding="utf-8")
        pages = ["README.md", *chapters]
        self.assertEqual(pages, re.findall(r"^ +href: (.+)$", menu, re.M))
        self.assertCountEqual(pages, [p.name for p in BOOK.glob("*.md")])
        for i, name in enumerate(pages):
            with self.subTest(page=name):
                body = (BOOK / name).read_text(encoding="utf-8")
                for target in re.findall(r"\]\(([^)]+)\)", body):
                    if target.startswith(("http://", "https://", "mailto:", "#")):
                        continue
                    local = target.split("#", 1)[0]
                    self.assertTrue((BOOK / local).is_file(), target)
                if i:
                    footer = body.split("---\n")[-1]
                    self.assertIn("(README.md)", footer)
                    for neighbor in (i - 1, i + 1):
                        if 0 < neighbor < len(pages):
                            self.assertIn(f"({pages[neighbor]})", footer)
