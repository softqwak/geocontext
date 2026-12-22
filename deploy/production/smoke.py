"""Одноразовый стенд HTTPS на loopback с тестовым сертификатом для витрины и кабинета."""
import argparse
import http.client
import io
import json
from pathlib import Path
import ssl
import subprocess
import tarfile
import tempfile
import uuid

from manage import Node

PUBLIC_HOST = "geocontext.test"
CABINET_HOST = "app.geocontext.test"
SERVICE_DID = "did:cybercore:MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE0d6jpuB8xF9AF97HTeKp6EfEKnr4-8d9r47ErZEfv567nEWdit7fgKMb6-6cnOfbFMX1_Y4vAemz1qe3Q6_PGg"
AGENT_DID = "did:cybercore:MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEY0BJIx029FDxyOqNxnrO6_u2WymX2KblOxH3L81NFt0A21kVgy_42sfuF3C6glkwGeFsCSjjH5g0lO7fpXR5jg"
FRIEND_DID = "did:cybercore:MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE0d6jpuB8xF9AF97HTeKp6EfEKnr4-8d9r47ErZEfv567nEWdit7fgKMb6-6cnOfbFMX1_Y4vAemz1qe3Q6_PGg"
FRIEND_URL = "https://agent.geo-alpha.localhost:9443"


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--image", default="geocontext:public-1")
    parser.add_argument("--frontend-image", default="geocontext-frontend:public-1")
    args = parser.parse_args()
    node = Node(dict(MODE="domain", PUBLIC_HOST=PUBLIC_HOST, CABINET_HOST=CABINET_HOST,
                     BIND_IP="127.0.0.1", GEO_IMAGE=args.image, FRONTEND_IMAGE=args.frontend_image,
                     BACKUP_DIR=".local", ACME_EMAIL="a@example.org",
                     OWNER_DID=AGENT_DID, PUBLIC_AGENT_NAME="Агент",
                     PUBLIC_AGENT_URL="https://agent.example/", SESSION_TTL_SECONDS="1800"))
    node.command[3] = "geo-check-" + uuid.uuid4().hex
    node.env.update(HTTP_PORT="28080", HTTPS_PORT="28443", ACME_EMAIL="a@example.org",
                    EXTRA_AGENT_1_NAME="Друг", EXTRA_AGENT_1_URL=FRIEND_URL,
                    EXTRA_AGENT_1_DID=FRIEND_DID)
    site = "smoke-" + uuid.uuid4().hex
    site_path = Path(__file__).resolve().parent / "caddy" / site
    try:
        with tempfile.TemporaryDirectory() as directory:
            cert = Path(directory) / "geo.crt"
            key = Path(directory) / "geo.key"
            subprocess.run(["openssl", "req", "-x509", "-newkey", "rsa:2048", "-nodes",
                            "-days", "1", "-subj", "/CN=" + CABINET_HOST, "-addext",
                            f"subjectAltName=DNS:{PUBLIC_HOST},DNS:{CABINET_HOST}",
                            "-keyout", str(key), "-out", str(cert)],
                           check=True, stderr=subprocess.DEVNULL)
            site_path.write_text(f"""{{
    auto_https off
    log {{
        output discard
    }}
}}
import common
https://{PUBLIC_HOST} {{
    tls /etc/geo/smoke.crt /etc/geo/smoke.key
    import edge
    import public
}}
https://{CABINET_HOST} {{
    tls /etc/geo/smoke.crt /etc/geo/smoke.key
    import edge
    import cabinet
}}
:443 {{
    respond 404
}}
""", encoding="utf-8")
            (site_path.parent / "smoke.crt").write_bytes(cert.read_bytes())
            (site_path.parent / "smoke.key").write_bytes(key.read_bytes())
            node.env["SITE"] = site
            node.run("up", "-d", "--wait", "geocontext", "frontend", "gateway")
            context = ssl.create_default_context(cafile=str(cert))

            def request(path, status, method="GET", authority=CABINET_HOST, origin=None):
                import socket
                client = http.client.HTTPSConnection(authority, context=context, timeout=8)
                server_name = authority if authority in (PUBLIC_HOST, CABINET_HOST) else CABINET_HOST
                client.sock = context.wrap_socket(socket.create_connection(("127.0.0.1", 28443), 8),
                                                  server_hostname=server_name)
                headers = {"Host": authority}
                if origin:
                    headers["Origin"] = origin
                client.request(method, path, headers=headers)
                response = client.getresponse()
                body = response.read()
                headers_out = response.getheaders()
                client.close()
                assert response.status == status, (path, response.status, body[:120])
                return body, headers_out

            page, headers = request("/", 200, authority=PUBLIC_HOST)
            assert b"did:cybercore:" in page and b"<script" not in page
            assert b'id="features"' in page and b"https://app.geocontext.ru/" in page
            assert any(k.lower() == "strict-transport-security" for k, _ in headers)
            request("/", 404, authority="other.invalid")
            for path in ("/health", "/api/auth/me", "/api/v1/session"):
                request(path, 404, authority=PUBLIC_HOST)
            body, _ = request("/health", 200)
            assert body == b""
            for path in ("/api/v1/session", "/api/v2/node", "/api/v1/materials/", "/api/documents/"):
                request(path, 401)
            request("/api/account/unknown", 401)
            spa, _ = request("/", 200)
            assert b"<div id=\"app\">" in spa
            request("/login", 200)
            request("/auth/callback", 200)
            request("/assets/not-found.js", 404)
            request("/auth/start", 404)
            request("/api/geocontext/viewer/session", 403, "POST", origin="https://evil.example")
            login_body, login_headers = request("/api/v1/session/login", 200)
            assert b"\xd0\x92\xd1\x85\xd0\xbe\xd0\xb4" in login_body
            agents_body, _ = request("/api/v1/session/agents", 200)
            agents = json.loads(agents_body)["items"]
            assert {a["url"] for a in agents} == {"https://agent.example", FRIEND_URL}, agents
            node.run("up", "-d", "--wait", "--force-recreate", "geocontext")
            page2, _ = request("/", 200, authority=PUBLIC_HOST)
            assert page2 == page
            print("HTTPS, showcase, cabinet isolation and DID persistence OK")
    finally:
        try:
            node.run("down", "-v")
        finally:
            for path in (site_path, site_path.parent / "smoke.crt", site_path.parent / "smoke.key"):
                try:
                    path.unlink()
                except FileNotFoundError:
                    pass


if __name__ == "__main__":
    main()
