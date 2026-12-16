import unittest

from scripts.licenses import allowed


class Policy(unittest.TestCase):
    def test_explicit_exceptions(self):
        self.assertTrue(allowed("xunit", "Apache-2.0"))
        self.assertTrue(allowed("SQLitePCLRaw.lib.e_sqlite3", "Public Domain"))
        self.assertTrue(allowed("new", "MIT"))

    def test_fail_closed(self):
        for name, license_id in [("new", "UNKNOWN"), ("xunit.lookalike", "Apache-2.0"),
                                 ("new", "Public Domain"), ("xunit", "GPL-3.0")]:
            self.assertFalse(allowed(name, license_id))
