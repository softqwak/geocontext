"""Проверки публикации без запуска Docker Engine."""
import json
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "deploy/production"))
from manage import Node, settings
from snapshots import prune


class Production(unittest.TestCase):
    def config(self, mode="ip", host="1.1.1.1", bind="192.168.1.50"):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / ".env"
            path.write_text(f"MODE={mode}\nPUBLIC_HOST={host}\nBIND_IP={bind}\n"
                            "GEO_IMAGE=geo:test\nBACKUP_DIR=.local\nACME_EMAIL=a@example.org")
            return Node(settings(path))

    def test_isolation(self):
        for mode, host in [("ip", "1.1.1.1"), ("domain", "example.org"), ("funnel", "a.b.ts.net")]:
            node = self.config(mode, host)
            model = json.loads(node.run("--profile", "*", "config", "--format", "json",
                                        capture_output=True).stdout)
            self.assertEqual(model["name"], "geocontext-production")
            services = model["services"]
            self.assertEqual(set(services), {"geocontext", "gateway", "certbot"})
            self.assertTrue(model["networks"]["backend"]["internal"])
            app = services["geocontext"]
            self.assertFalse(app.get("ports"))
            self.assertEqual(app["environment"]["AuthenticationMode"], "Disabled")
            self.assertEqual(app["environment"]["PublicOrigin"], "https://" + host)
            self.assertNotIn("docker.sock", str(model))
            for port in services["gateway"]["ports"]:
                self.assertEqual(port["host_ip"], "127.0.0.1" if mode == "funnel" else "192.168.1.50")

    def test_invalid_configuration(self):
        for host in ("127.0.0.1", "192.168.0.1", "100.64.0.1", "203.0.113.42", "1.2.3.4:80"):
            with self.assertRaises(ValueError):
                self.config(host=host)
        with self.assertRaises(ValueError):
            self.config(bind="0.0.0.0")
        with self.assertRaises(ValueError):
            self.config("funnel", "other.example")

    def test_acme(self):
        node = self.config()
        with patch.object(node, "run") as run:
            node.issue(True)
            self.assertIn("--dry-run", run.call_args.args)
            node.issue()
            self.assertIn("shortlived", run.call_args.args)
            self.assertIn("--ip-address", run.call_args.args)
            self.assertNotIn("--dry-run", run.call_args.args)

    def test_retention(self):
        with tempfile.TemporaryDirectory() as folder:
            directory = Path(folder)
            for day in range(1, 32):
                (directory / f"geo-202601{day:02d}T010101Z.tar.age").touch()
            (directory / "other.age").touch()
            prune(directory)
            self.assertTrue((directory / "other.age").exists())
            self.assertTrue((directory / "geo-20260125T010101Z.tar.age").exists())
            self.assertTrue((directory / "geo-20260111T010101Z.tar.age").exists())
            self.assertFalse((directory / "geo-20260101T010101Z.tar.age").exists())
