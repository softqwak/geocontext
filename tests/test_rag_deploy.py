"""Конфигурационные проверки RAG: шлюз, compose, контракт и секреты."""
from pathlib import Path
import json
import unittest

ROOT = Path(__file__).resolve().parents[1]


class RagDeploy(unittest.TestCase):
    def test_gateway_does_not_route_rag_and_has_limits(self):
        caddy = (ROOT / "gateway/Caddyfile").read_text(encoding="utf-8")
        self.assertNotIn("rag:8000", caddy)
        self.assertNotIn("qdrant:", caddy)
        # Проверяем порты как отдельные числа: loopback-порт Tailscale 18081 не является 8081.
        self.assertNotRegex(caddy, r"(?<!\d)11434(?!\d)")
        self.assertNotRegex(caddy, r"(?<!\d)8081(?!\d)")
        self.assertIn("docs.geocontext.localhost", caddy)
        self.assertIn("geocontext.localhost", caddy)
        self.assertIn("reverse_proxy geocontext-local-frontend:8080", caddy)
        self.assertIn("reverse_proxy geocontext-local-api:8080", caddy)
        self.assertIn("/health /auth/start", caddy)
        self.assertNotIn("agent1.localhost", caddy)
        self.assertNotIn("agent2.localhost", caddy)
        self.assertIn("@rag_runs path /api/rag/runs", caddy)
        self.assertIn("response_header_timeout 180s", caddy)
        self.assertIn("flush_interval -1", caddy)
        self.assertIn("max_size 16KB", caddy)
        self.assertIn("max_size 26MB", caddy)
        self.assertIn("@rag_document_runs path /api/rag/document-runs", caddy)
        self.assertIn("max_size 64KB", caddy)
        self.assertIn("X-Request-ID", caddy)
        self.assertIn("format json", caddy)
        self.assertIn("-Forwarded", caddy)

    def test_rag_container_config_and_contract(self):
        config = json.loads((ROOT / "deploy/rag/rag.config.container.json").read_text(encoding="utf-8"))
        self.assertEqual(config["service"]["originals_root"], "/originals/documents")
        self.assertEqual(config["service"]["token_secret_file"], "/run/secrets/rag_scope_secret")
        self.assertEqual(config["qdrant"]["url"], "http://qdrant:6333")
        self.assertEqual(config["providers"]["mode"], "real")
        self.assertEqual(config["openai"]["base_url"], "http://rag-relay:11435/v1")
        relay = (ROOT / "deploy/rag/relay.Caddyfile").read_text(encoding="utf-8")
        self.assertIn(":11435", relay)
        self.assertIn("/v1/chat/completions", relay)
        self.assertIn("/v1/models", relay)
        spec = (ROOT / "contracts/rag.openapi.yaml").read_text(encoding="utf-8")
        for path in ("/v1/health:", "/v1/ingest:", "/v1/jobs/{job_id}:", "/v1/documents/{doc_id}/{version}:",
                     "/v1/search:", "/v1/generate:", "/v1/query:"):
            self.assertIn(path, spec)
        for name in ("ScopeToken:", "QueryEvent:", "Error:"):
            self.assertIn(name, spec)

    def test_scripts_and_example_secret(self):
        scripts = ROOT / "scripts/rag"
        for name in ("_common.ps1", "01-ollama-check.ps1", "02-ollama-restart.ps1",
                     "10-reranker-start.ps1", "24-qdrant-backup.ps1", "25-qdrant-restore.ps1",
                     "30-host-relay.ps1"):
            self.assertTrue((scripts / name).is_file(), name)
        common = (scripts / "_common.ps1").read_text(encoding="utf-8")
        self.assertIn("RAG_ROOT", common)
        self.assertIn("deploy\\rag\\qdrant\\production.yaml", common)
        self.assertNotIn("Documents\\RAG", common)
        secret = (ROOT / "deploy/rag/scope_secret.example").read_text(encoding="utf-8").strip()
        self.assertEqual(secret, "change-me-local-dev-secret-not-for-production")
        self.assertFalse((ROOT / "deploy/rag/scope_secret").exists())

    def test_minimal_rag_config_and_production_wiring(self):
        config = json.loads((ROOT / "deploy/rag/rag.config.minimal.json").read_text(encoding="utf-8"))
        self.assertEqual(config["providers"]["mode"], "minimal")
        self.assertEqual(config["ollama"]["url"], "http://rag-relay:11434")
        self.assertEqual(config["modes"]["fast"]["model"], "qwen2.5:7b-instruct")
        self.assertEqual(config["service"]["token_secret_file"], "/run/secrets/rag_scope_secret")
        compose = (ROOT / "deploy/production/compose.yaml").read_text(encoding="utf-8")
        for marker in ("geocontext-prod-rag", "geocontext-prod-rag-relay", "rag.config.minimal.json",
                       "Rag__Enabled", "Rag__SecretFile", "geocontext-prod-rag-net", "geocontext-prod-rag-egress",
                       "OLLAMA_UPSTREAM", "host.docker.internal:host-gateway"):
            self.assertIn(marker, compose)
        self.assertNotIn("ports:", compose.split("services:", 1)[1].split("networks:", 1)[0])

    def test_rag_project_is_dotnet(self):
        project = (ROOT / "rag/GeoContext.Rag/GeoContext.Rag.csproj").read_text(encoding="utf-8")
        self.assertIn('Sdk="Microsoft.NET.Sdk.Web"', project)
        self.assertTrue((ROOT / "rag/GeoContext.Rag/Service.cs").is_file())
        self.assertFalse((ROOT / "rag/pyproject.toml").exists())


if __name__ == "__main__":
    unittest.main()
