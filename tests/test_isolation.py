"""Regression checks for independently deployable Docker projects."""
from pathlib import Path
import json
import subprocess
import unittest

ROOT = Path(__file__).resolve().parents[1]


def config(directory):
    return json.loads(subprocess.check_output(
        ["docker", "compose", "--profile", "*", "config", "--format", "json", "--no-path-resolution"],
        cwd=directory))


class Isolation(unittest.TestCase):
    def test_application_does_not_manage_agents(self):
        model = config(ROOT)
        self.assertEqual(set(model["services"]), {"geocontext", "docs", "tests"})
        self.assertEqual(set(model["volumes"]), {"database", "audit", "keys"})
        self.assertFalse(model.get("secrets"))
        self.assertEqual(model["networks"]["default"]["name"], "cybercore-apps-net")

    def test_standalone_templates(self):
        base = ROOT / "deploy/standalone"
        agents = config(base / "cybercore-agents")
        gateway = config(base / "cybercore-gateway")
        self.assertEqual(set(agents["services"]), {"agent-1", "agent-2"})
        self.assertEqual(set(gateway["services"]), {"gateway"})
        self.assertEqual(agents["networks"]["default"]["name"], "cybercore-agents-net")
        for model in agents, gateway:
            self.assertTrue(all(v["external"] for v in model["volumes"].values()))
            self.assertTrue(all(n["external"] for n in model["networks"].values()))
            self.assertNotIn("../GeoContext", json.dumps(model))
