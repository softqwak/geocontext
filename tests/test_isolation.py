"""Regression checks for independently deployable Docker projects."""
from pathlib import Path
import json
import os
import subprocess
import unittest

ROOT = Path(__file__).resolve().parents[1]


def config(directory):
    return json.loads(subprocess.check_output(
        ["docker", "compose", "--profile", "*", "config", "--format", "json", "--no-path-resolution"],
        cwd=directory, env={**os.environ, "RAG_ENABLED": "false"}))


class Isolation(unittest.TestCase):
    def test_application_does_not_manage_agents(self):
        model = config(ROOT)
        self.assertEqual(set(model["services"]), {
            "geocontext", "frontend", "gateway", "rag", "qdrant", "docs", "tests", "rag-relay",
        })
        self.assertEqual(set(model["volumes"]), {"database", "audit", "keys", "rag-data", "rag-qdrant-data", "tls"})
        self.assertTrue(model["volumes"]["tls"]["external"])
        self.assertFalse(model.get("secrets"))
        self.assertEqual(model["networks"]["default"]["name"], "cybercore-apps-net")
        self.assertEqual(model["networks"]["agents"]["name"], "cybercore-agents-net")
        self.assertTrue(model["networks"]["agents"]["external"])
        self.assertEqual(model["networks"]["rag"]["name"], "cybercore-rag-net")
        self.assertTrue(model["networks"]["rag"]["internal"])
        self.assertEqual(model["networks"]["rag-egress"]["name"], "cybercore-rag-egress")
        self.assertFalse(model["networks"]["rag-egress"].get("internal"))
        frontend = model["services"]["frontend"]
        self.assertEqual(set(frontend["networks"]), {"default"})
        self.assertEqual(frontend["networks"]["default"]["aliases"], ["geocontext-frontend"])
        self.assertFalse(frontend.get("ports"))
        gateway = model["services"]["gateway"]
        self.assertEqual(set(gateway["networks"]), {"default", "agents"})
        self.assertEqual(gateway["depends_on"]["geocontext"]["condition"], "service_healthy")
        self.assertEqual(gateway["depends_on"]["frontend"]["condition"], "service_healthy")
        self.assertIn("/etc/caddy/Caddyfile", str(gateway["volumes"]))
        self.assertIn("127.0.0.1", str(gateway["ports"]))
        self.assertEqual(model["services"]["rag"]["profiles"], ["rag"])
        self.assertEqual(model["services"]["qdrant"]["profiles"], ["rag"])
        for name in ("rag", "qdrant"):
            service = model["services"][name]
            self.assertFalse(service.get("ports"))
            self.assertEqual(set(service["networks"]), {"rag"})
        relay = model["services"]["rag-relay"]
        self.assertEqual(relay["profiles"], ["rag"])
        self.assertFalse(relay.get("ports"))
        self.assertEqual(set(relay["networks"]), {"rag", "rag-egress"})
        self.assertEqual(relay["environment"]["OPENAI_UPSTREAM"], "api.openai.com")
        self.assertEqual(set(model["services"]["geocontext"]["networks"]), {"default", "rag"})
        self.assertEqual(model["services"]["geocontext"]["environment"]["Rag__Enabled"], "false")

    def test_standalone_templates(self):
        base = ROOT / "deploy/standalone"
        agents = config(base / "cybercore-agents")
        gateway = config(ROOT / "gateway")
        self.assertEqual(set(agents["services"]), {"agent-1", "agent-2"})
        self.assertEqual(set(gateway["services"]), {"gateway"})
        self.assertEqual(agents["networks"]["default"]["name"], "cybercore-agents-net")
        for model in agents, gateway:
            self.assertTrue(all(v["external"] for v in model["volumes"].values()))
            self.assertTrue(all(n["external"] for n in model["networks"].values()))
            self.assertNotIn("../GeoContext", json.dumps(model))
