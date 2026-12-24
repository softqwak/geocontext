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
        self.assertEqual(model["name"], "geocontext-local")
        self.assertEqual(set(model["services"]), {
            "geocontext", "frontend", "gateway", "rag", "qdrant", "docs", "tests", "rag-relay",
        })
        self.assertEqual(set(model["volumes"]), {
            "database", "audit", "keys", "rag-data", "rag-qdrant-data", "gateway-tls",
        })
        self.assertFalse(model.get("secrets"))
        self.assertEqual(set(model["networks"]), {"local"})
        self.assertTrue(model["networks"]["local"]["external"])
        self.assertEqual(model["networks"]["local"]["name"], "cybercore-local-net")
        # Локальный шлюз — только для тестового стенда, порт опубликован лишь на loopback.
        for name in ("geocontext", "frontend", "rag", "qdrant", "rag-relay", "docs"):
            self.assertFalse(model["services"][name].get("ports"), name)
            self.assertEqual(set(model["services"][name]["networks"]), {"local"}, name)
        self.assertEqual(model["services"]["geocontext"]["container_name"], "geocontext-local-api")
        self.assertEqual(model["services"]["frontend"]["container_name"], "geocontext-local-frontend")
        gateway = model["services"]["gateway"]
        self.assertEqual(gateway["container_name"], "geocontext-local-gateway")
        self.assertEqual(set(gateway["networks"]), {"local"})
        self.assertEqual(gateway["depends_on"]["geocontext"]["condition"], "service_healthy")
        self.assertEqual(gateway["depends_on"]["frontend"]["condition"], "service_healthy")
        self.assertIn("/etc/caddy/Caddyfile", str(gateway["volumes"]))
        self.assertEqual(len(gateway["ports"]), 1)
        self.assertEqual(gateway["ports"][0]["host_ip"], "127.0.0.1")
        self.assertEqual(str(gateway["ports"][0]["published"]), "9443")
        self.assertEqual(gateway["ports"][0]["target"], 9443)
        self.assertEqual(model["services"]["geocontext"]["environment"]["LocalOrigin"],
                         "https://geocontext.localhost:9443")
        self.assertEqual(model["services"]["rag"]["profiles"], ["rag"])
        self.assertEqual(model["services"]["qdrant"]["profiles"], ["rag"])
        relay = model["services"]["rag-relay"]
        self.assertEqual(relay["profiles"], ["rag"])
        self.assertEqual(relay["environment"]["OPENAI_UPSTREAM"], "api.openai.com")
        self.assertEqual(model["services"]["geocontext"]["environment"]["Rag__Enabled"], "false")
