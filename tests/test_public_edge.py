"""Проверки экспериментального публичного шлюза Caddy + Basic Auth без запуска Docker."""
import importlib.util
from pathlib import Path
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[1]
EDGE = ROOT / "deploy/public-edge"


def load_manage():
    spec = importlib.util.spec_from_file_location("public_edge_manage", EDGE / "manage.py")
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


class PublicEdge(unittest.TestCase):
    def test_files_and_caddy_guards(self):
        ip = (EDGE / "caddy/ip").read_text(encoding="utf-8")
        bootstrap = (EDGE / "caddy/bootstrap").read_text(encoding="utf-8")
        compose = (EDGE / "compose.yaml").read_text(encoding="utf-8")
        self.assertIn("(edge_auth)", ip)
        self.assertIn("import /etc/caddy/basic-auth.caddy", ip)
        self.assertIn("import edge_auth", ip)
        self.assertIn("not host {$PUBLIC_HOST}", ip)
        self.assertIn("tls /etc/letsencrypt/live/geo-{$PUBLIC_HOST}/fullchain.pem", ip)
        self.assertIn(":443 {", ip)
        self.assertIn(":8443 {", ip)
        self.assertIn("flush_interval -1", ip)
        self.assertIn("max_size 26MB", ip)
        self.assertIn("max_size 16KB", ip)
        self.assertIn("X-Forwarded-Proto https", ip)
        self.assertIn("header_up -Authorization", ip)
        self.assertIn("redir https://{host}{uri} permanent", ip)
        for forbidden in ("rag:8000", "qdrant:", "11434", "8081"):
            self.assertNotIn(forbidden, ip)
        self.assertIn("handle /.well-known/acme-challenge/*", bootstrap)
        self.assertNotIn("reverse_proxy", bootstrap)
        self.assertNotIn("basic_auth", bootstrap)

        self.assertIn("DeploymentMode: Edge", compose)
        self.assertIn('EdgeAuth: "true"', compose)
        self.assertIn('PublicOrigin: "https://${PUBLIC_HOST:?}"', compose)
        self.assertIn("certbot", compose)
        self.assertIn("profiles: [acme]", compose)
        self.assertIn("${BIND_IP:?}:${HTTPS_PORT:-443}:443", compose)
        self.assertIn("deploy/public-edge/caddy:/etc/caddy/sites:ro", compose)
        self.assertNotIn("docker.sock", compose)

    def test_edge_mode_is_explicit_in_application(self):
        deployment = (ROOT / "src/GeoContext.Web/Deployment.cs").read_text(encoding="utf-8")
        self.assertIn('mode == "Edge"', deployment)
        self.assertIn('config["EdgeAuth"]', deployment)
        self.assertIn("IsEdgeOrigin", deployment)
        self.assertIn("AllowedHostsContain", deployment)

    def test_settings_validation(self):
        manage = load_manage()
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / ".env"
            path.write_text("PUBLIC_HOST=1.1.1.1\nBIND_IP=192.168.1.50\nAGENT_PORT=8443\n"
                            "ACME_EMAIL=a@example.org\nBASIC_AUTH_USER=admin\n", encoding="utf-8")
            cfg = manage.settings(path)
            self.assertEqual(cfg["PUBLIC_HOST"], "1.1.1.1")
            self.assertEqual(cfg["AGENT_PORT"], "8443")
            for host in ("127.0.0.1", "192.168.1.10", "100.64.0.1", "203.0.113.42", "example.org"):
                path.write_text(f"PUBLIC_HOST={host}\nBIND_IP=192.168.1.50\nAGENT_PORT=8443\n", encoding="utf-8")
                with self.assertRaises(ValueError):
                    manage.settings(path)
            path.write_text("PUBLIC_HOST=1.1.1.1\nBIND_IP=0.0.0.0\nAGENT_PORT=8443\n", encoding="utf-8")
            with self.assertRaises(ValueError):
                manage.settings(path)
            path.write_text("PUBLIC_HOST=1.1.1.1\nBIND_IP=192.168.1.50\nAGENT_PORT=443\n", encoding="utf-8")
            with self.assertRaises(ValueError):
                manage.settings(path)

    def test_environment_uses_local_rag_secret(self):
        manage = load_manage()
        cfg = {"PUBLIC_HOST": "1.1.1.1", "BIND_IP": "192.168.1.50", "AGENT_PORT": "8443",
               "ACME_EMAIL": "a@example.org", "BASIC_AUTH_USER": "admin"}
        env = manage.environment(cfg, "ip")
        self.assertEqual(env["PUBLIC_HOST"], "1.1.1.1")
        self.assertEqual(env["SITE"], "ip")
        self.assertEqual(env["RAG_ENABLED"], "true")
        self.assertTrue(env["RAG_SCOPE_SECRET_FILE"].endswith("rag_scope_secret"))
        self.assertEqual(env["HTTPS_PORT"], "443")


if __name__ == "__main__":
    unittest.main()
