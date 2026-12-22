"""Проверки публикации без запуска Docker Engine."""
import json
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "deploy/production"))
from manage import Node, add_agent, remove_agent, settings
from snapshots import prune

OWNER_DID = "did:cybercore:MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEY0BJIx029FDxyOqNxnrO6_u2WymX2KblOxH3L81NFt0A21kVgy_42sfuF3C6glkwGeFsCSjjH5g0lO7fpXR5jg"
FRIEND_DID = "did:cybercore:MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE0d6jpuB8xF9AF97HTeKp6EfEKnr4-8d9r47ErZEfv567nEWdit7fgKMb6-6cnOfbFMX1_Y4vAemz1qe3Q6_PGg"
FRIEND_URL = "https://agent.geo-alpha.localhost:9443"


class Production(unittest.TestCase):
    def write_env(self, folder, overrides=None):
        values = {
            "MODE": "domain", "PUBLIC_HOST": "example.org", "CABINET_HOST": "app.example.org",
            "BIND_IP": "192.168.1.50", "GEO_IMAGE": "geo:test",
            "FRONTEND_IMAGE": "geo-frontend:test", "BACKUP_DIR": ".local",
            "ACME_EMAIL": "a@example.org", "OWNER_DID": OWNER_DID,
            "PUBLIC_AGENT_NAME": "Агент", "PUBLIC_AGENT_URL": "https://agent.example/",
            "SESSION_TTL_SECONDS": "1800",
        }
        values.update(overrides or {})
        path = Path(folder) / ".env"
        path.write_text("".join(f"{key}={value}\n" for key, value in values.items()), encoding="utf-8")
        return path

    def config(self, mode="domain", host="example.org", bind="192.168.1.50", **overrides):
        with tempfile.TemporaryDirectory() as folder:
            if mode == "ip":
                values = {"MODE": mode, "PUBLIC_HOST": host, "BIND_IP": bind,
                          "GEO_IMAGE": "geo:test", "FRONTEND_IMAGE": "geo-frontend:test",
                          "BACKUP_DIR": ".local", "ACME_EMAIL": "a@example.org"}
                values.update(overrides)
                path = Path(folder) / ".env"
                path.write_text("".join(f"{key}={value}\n" for key, value in values.items()), encoding="utf-8")
            else:
                values = {"MODE": mode, "PUBLIC_HOST": host, "BIND_IP": bind}
                if mode == "domain":
                    if host != "example.org" and "CABINET_HOST" not in overrides:
                        values["CABINET_HOST"] = "app." + host
                values.update(overrides)
                path = self.write_env(folder, values)
            return Node(settings(path))

    def test_isolation(self):
        for mode, host, cabinet in [("domain", "example.org", "app.example.org"),
                                    ("ip", "1.1.1.1", None)]:
            node = self.config(mode, host)
            model = json.loads(node.run("--profile", "*", "config", "--format", "json",
                                        capture_output=True).stdout)
            self.assertEqual(model["name"], "geocontext-production")
            services = model["services"]
            self.assertEqual(set(services), {"geocontext", "frontend", "gateway", "lego"})
            self.assertTrue(model["networks"]["backend"]["internal"])
            app = services["geocontext"]
            self.assertFalse(app.get("ports"))
            expected_origin = "https://" + (cabinet if mode == "domain" else host)
            self.assertEqual(app["environment"]["PublicOrigin"], expected_origin)
            self.assertEqual(app["environment"]["LandingOrigin"], "https://" + host)
            self.assertEqual(app["environment"]["AuthenticationMode"],
                             "ViewerV2" if mode == "domain" else "Disabled")
            self.assertEqual(app["environment"]["Rag__Enabled"], "false")
            if mode == "domain":
                self.assertEqual(app["environment"]["PublicAgents__0__Did"], OWNER_DID)
            frontend = services["frontend"]
            self.assertEqual(set(frontend["networks"]), {"backend"})
            self.assertFalse(frontend.get("ports"))
            self.assertEqual(frontend["image"], "geo-frontend:test")
            gateway = services["gateway"]
            self.assertEqual(gateway["environment"]["ACME_EMAIL"], "a@example.org")
            self.assertNotIn("docker.sock", str(model))
            bind = "127.0.0.1" if mode == "funnel" else "192.168.1.50"
            for port in gateway["ports"]:
                self.assertEqual(port["host_ip"], bind)
            lego = services["lego"]
            self.assertEqual(set(lego["networks"]), {"edge"})
            self.assertEqual(len(lego["ports"]), 1)
            self.assertEqual(lego["ports"][0]["host_ip"], bind)
            self.assertEqual(lego["ports"][0]["published"], "443")
            self.assertEqual(lego["ports"][0]["target"], 443)

    def test_domain_cabinet_configuration(self):
        node = self.config()
        self.assertEqual(node.env["AUTH_MODE"], "ViewerV2")
        self.assertEqual(node.env["PUBLIC_ORIGIN"], "https://app.example.org")
        self.assertEqual(node.env["LANDING_ORIGIN"], "https://example.org")
        self.assertEqual(node.env["ALLOWED_HOSTS"], "app.example.org;example.org;localhost")
        self.assertEqual(node.env["OWNER_DID"], OWNER_DID)
        model = json.loads(node.run("--profile", "*", "config", "--format", "json",
                                    capture_output=True).stdout)
        env = model["services"]["geocontext"]["environment"]
        self.assertEqual(env["AuthenticationMode"], "ViewerV2")
        self.assertEqual(env["PublicOrigin"], "https://app.example.org")
        self.assertEqual(env["LandingOrigin"], "https://example.org")
        self.assertEqual(env["PublicAgents__0__Url"], "https://agent.example/")
        self.assertEqual(env["PublicAgents__0__Did"], OWNER_DID)
        self.assertEqual(env["AllowedHosts"], "app.example.org;example.org;localhost")

    def test_extra_public_agents_configuration(self):
        with tempfile.TemporaryDirectory() as folder:
            path = self.write_env(folder)
            local = Path(folder) / ".local"
            local.mkdir()
            (local / "agents.json").write_text(json.dumps([
                {"name": "Друг", "url": FRIEND_URL, "did": FRIEND_DID}
            ], ensure_ascii=False), encoding="utf-8")
            node = Node(settings(path))
            model = json.loads(node.run("--profile", "*", "config", "--format", "json",
                                        capture_output=True).stdout)
            env = model["services"]["geocontext"]["environment"]
            self.assertEqual(env["PublicAgents__0__Name"], "Агент")
            self.assertEqual(env["PublicAgents__0__Url"], "https://agent.example/")
            self.assertEqual(env["PublicAgents__0__Did"], OWNER_DID)
            self.assertEqual(env["PublicAgents__1__Name"], "Друг")
            self.assertEqual(env["PublicAgents__1__Url"], FRIEND_URL)
            self.assertEqual(env["PublicAgents__1__Did"], FRIEND_DID)
            self.assertEqual(env["PublicAgents__8__Did"], "")

    def test_extra_agents_add_remove_and_validation(self):
        with tempfile.TemporaryDirectory() as folder:
            path = self.write_env(folder)
            added = add_agent(path, "Друг", FRIEND_URL, FRIEND_DID)
            self.assertEqual("Друг", added["name"])
            cfg = settings(path)
            self.assertEqual(1, len(cfg["_agents"]))
            self.assertEqual(FRIEND_DID, cfg["_agents"][0]["did"])
            with self.assertRaises(ValueError):
                add_agent(path, "Дубль", FRIEND_URL, OWNER_DID)
            with self.assertRaises(ValueError):
                add_agent(path, "Дубль", "https://other.example", OWNER_DID)
            with self.assertRaises(ValueError):
                add_agent(path, "Дубль", "https://agent.example/", FRIEND_DID)
            with self.assertRaises(ValueError):
                add_agent(path, "Плохой", "http://agent.example/", "did:cybercore:" + "a" * 40)
            removed = remove_agent(path, FRIEND_DID)
            self.assertEqual(FRIEND_URL, removed["url"])
            self.assertEqual([], settings(path)["_agents"])
            with self.assertRaises(ValueError):
                remove_agent(path, FRIEND_URL)

    def test_invalid_extra_agents_rejected(self):
        bad_records = [
            [{"name": "", "url": FRIEND_URL, "did": FRIEND_DID}],
            [{"name": "Друг", "url": "http://agent.example/", "did": FRIEND_DID}],
            [{"name": "Друг", "url": "https://agent.example/", "did": OWNER_DID}],
            [{"name": "Друг", "url": "https://agent.example/", "did": "did:bad"}],
        ]
        for records in bad_records:
            with tempfile.TemporaryDirectory() as folder:
                path = self.write_env(folder)
                (Path(folder) / ".local").mkdir()
                (Path(folder) / ".local" / "agents.json").write_text(json.dumps(records), encoding="utf-8")
                with self.assertRaises(ValueError):
                    settings(path)
        with tempfile.TemporaryDirectory() as folder:
            path = self.write_env(folder)
            (Path(folder) / ".local").mkdir()
            (Path(folder) / ".local" / "agents.json").write_text(
                json.dumps([{"name": f"А{i}", "url": f"https://a{i}.example", "did": FRIEND_DID + str(i)}
                            for i in range(9)]), encoding="utf-8")
            with self.assertRaises(ValueError):
                settings(path)
        with tempfile.TemporaryDirectory() as folder:
            values = {"MODE": "ip", "PUBLIC_HOST": "1.1.1.1", "BIND_IP": "192.168.1.50",
                      "GEO_IMAGE": "geo:test", "FRONTEND_IMAGE": "geo-frontend:test",
                      "BACKUP_DIR": ".local", "ACME_EMAIL": "a@example.org"}
            path = Path(folder) / ".env"
            path.write_text("".join(f"{key}={value}\n" for key, value in values.items()), encoding="utf-8")
            (Path(folder) / ".local").mkdir()
            (Path(folder) / ".local" / "agents.json").write_text(json.dumps([
                {"name": "Друг", "url": FRIEND_URL, "did": FRIEND_DID}]), encoding="utf-8")
            with self.assertRaises(ValueError):
                settings(path)

    def test_invalid_configuration(self):
        for host in ("127.0.0.1", "192.168.0.1", "100.64.0.1", "203.0.113.42", "1.2.3.4:80"):
            with self.assertRaises(ValueError):
                self.config("ip", host)
        with self.assertRaises(ValueError):
            self.config(bind="0.0.0.0")
        with self.assertRaises(ValueError):
            self.config("funnel", "other.example")
        for overrides in (
            {"CABINET_HOST": ""}, {"CABINET_HOST": "example.org"},
            {"OWNER_DID": "did:cybercore:bad"}, {"PUBLIC_AGENT_URL": "http://agent.example/"},
            {"PUBLIC_AGENT_URL": "https://agent.example/path"},
            {"PUBLIC_AGENT_URL": "https://user@agent.example/"},
            {"FRONTEND_IMAGE": ""}, {"SESSION_TTL_SECONDS": "10"},
        ):
            with self.assertRaises(ValueError):
                self.config(**overrides)

    def test_acme(self):
        node = self.config("ip", "1.1.1.1")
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
        self.assertIn("https://{$CABINET_HOST}", config)
        self.assertIn("issuer acme", config)
        self.assertIn("email {$ACME_EMAIL}", config)
        self.assertIn("disable_http_challenge", config)
        self.assertIn("import public", config)
        self.assertIn("import cabinet", config)
        self.assertNotIn(":80", config)
        common = (ROOT / "deploy/production/caddy/common").read_text(encoding="utf-8")
        for needle in ("max_size 26MB", "max_size 16KB", "max_size 64KB", "Strict-Transport-Security",
                       "Permissions-Policy", "Content-Security-Policy", "reverse_proxy frontend:8080"):
            self.assertIn(needle, common)
        with tempfile.TemporaryDirectory() as folder:
            path = self.write_env(folder, {"ACME_EMAIL": ""})
            node = Node(settings(path))
            with self.assertRaises(ValueError):
                node.start()

    def test_renewal_frees_port_443(self):
        node = self.config("ip", "1.1.1.1")
        with patch.object(node, "run") as run:
            node.renew()
        calls = [call.args for call in run.call_args_list]
        self.assertEqual(calls[0], ("stop", "gateway"))
        self.assertEqual(calls[-1], ("up", "-d", "--wait", "gateway"))
        lego = next(args for args in calls if "lego" in args)
        self.assertIn("--tls", lego)
        self.assertIn("--service-ports", lego)

    def test_start_stops_only_for_ip(self):
        node = self.config("ip", "1.1.1.1")
        with patch.object(node, "running", return_value=True), \
                patch.object(node, "active_ip_gateway", return_value=True), \
                patch.object(node, "run") as run:
            node.start()
        calls = [call.args for call in run.call_args_list]
        self.assertEqual(calls[0], ("stop", "gateway"))
        self.assertEqual(calls[-1], ("up", "-d", "--wait", "geocontext", "frontend", "gateway"))
        self.assertTrue(any("lego" in args for args in calls))
        node = self.config("domain", "example.org")
        with patch.object(node, "run") as run:
            node.start()
        self.assertEqual(run.call_args.args, ("up", "-d", "--wait", "geocontext", "frontend", "gateway"))

    def test_status_checks_all_services_and_both_certificates(self):
        node = self.config()
        states = "\n".join(json.dumps({"Service": name, "State": "running",
                                       "Health": "healthy" if name != "gateway" else ""})
                           for name in ("geocontext", "frontend", "gateway"))
        with patch.object(node, "run") as run, \
                patch.object(node, "check_tls") as tls:
            run.side_effect = [type("R", (), {"stdout": states})(), type("R", (), {"stdout": b""})()]
            backups = Path(tempfile.mkdtemp())
            node.backups = backups
            (backups / "geo-20261222T000000Z.tar.age").touch()
            node.status()
            self.assertEqual([c.args[0] for c in tls.call_args_list], ["example.org", "app.example.org"])
        with patch.object(node, "run") as run, patch.object(node, "check_tls") as tls:
            run.side_effect = [type("R", (), {"stdout": states})(), type("R", (), {"stdout": b""})()]
            backups = Path(tempfile.mkdtemp())
            node.backups = backups
            (backups / "geo-20261222T000000Z.tar.age").touch()
            self.assertEqual(tls.call_count, 0)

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
