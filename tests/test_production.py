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
            self.assertEqual(set(services), {"geocontext", "gateway", "lego"})
            self.assertTrue(model["networks"]["backend"]["internal"])
            app = services["geocontext"]
            self.assertFalse(app.get("ports"))
            self.assertEqual(app["environment"]["AuthenticationMode"], "Disabled")
            self.assertEqual(app["environment"]["PublicOrigin"], "https://" + host)
            self.assertEqual(services["gateway"]["environment"]["ACME_EMAIL"], "a@example.org")
            self.assertNotIn("docker.sock", str(model))
            bind = "127.0.0.1" if mode == "funnel" else "192.168.1.50"
            for port in services["gateway"]["ports"]:
                self.assertEqual(port["host_ip"], bind)
            lego = services["lego"]
            self.assertEqual(set(lego["networks"]), {"edge"})
            self.assertEqual(len(lego["ports"]), 1)
            self.assertEqual(lego["ports"][0]["host_ip"], bind)
            self.assertEqual(lego["ports"][0]["published"], "443")
            self.assertEqual(lego["ports"][0]["target"], 443)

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
            args = run.call_args.args
            self.assertIn("lego", args)
            self.assertIn("--service-ports", args)
            self.assertIn("--tls", args)
            self.assertIn(":443", args)
            self.assertIn("shortlived", args)
            self.assertIn("letsencrypt-staging", args)
            self.assertIn("/tmp/lego", args)
            node.issue()
            args = run.call_args.args
            self.assertIn("shortlived", args)
            self.assertIn("--tls", args)
            self.assertIn("letsencrypt", args)
            self.assertNotIn("letsencrypt-staging", args)
            self.assertIn("/data", args)
            self.assertNotIn("--dry-run", args)

    def test_domain_uses_tls_alpn_only(self):
        config = (ROOT / "deploy/production/caddy/domain").read_text(encoding="utf-8")
        self.assertIn("https://{$PUBLIC_HOST}", config)
        self.assertIn("issuer acme", config)
        self.assertIn("email {$ACME_EMAIL}", config)
        self.assertIn("disable_http_challenge", config)
        self.assertIn("import public", config)
        self.assertNotIn(":80", config)
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / ".env"
            path.write_text("MODE=domain\nPUBLIC_HOST=example.org\nBIND_IP=192.168.1.50\n"
                            "GEO_IMAGE=geo:test\nBACKUP_DIR=.local\n")
            node = Node(settings(path))
            with self.assertRaises(ValueError):
                node.start()

    def test_renewal_frees_port_443(self):
        node = self.config()
        with patch.object(node, "run") as run:
            node.renew()
        calls = [call.args for call in run.call_args_list]
        self.assertEqual(calls[0], ("stop", "gateway"))
        self.assertEqual(calls[-1], ("up", "-d", "--wait", "gateway"))
        lego = next(args for args in calls if "lego" in args)
        self.assertIn("--tls", lego)
        self.assertIn("--service-ports", lego)

    def test_start_stops_only_for_ip(self):
        node = self.config()
        with patch.object(node, "running", return_value=True), \
                patch.object(node, "active_ip_gateway", return_value=True), \
                patch.object(node, "run") as run:
            node.start()
        calls = [call.args for call in run.call_args_list]
        self.assertEqual(calls[0], ("stop", "gateway"))
        self.assertEqual(calls[-1], ("up", "-d", "--wait", "geocontext", "gateway"))
        self.assertTrue(any("lego" in args for args in calls))
        node = self.config("domain", "example.org")
        with patch.object(node, "run") as run:
            node.start()
        self.assertEqual(run.call_args.args, ("up", "-d", "--wait", "geocontext", "gateway"))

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
