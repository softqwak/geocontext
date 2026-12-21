"""Одноразовый стенд HTTPS на loopback с тестовым сертификатом."""
import argparse
import http.client
import io
from pathlib import Path
import ssl
import subprocess
import tarfile
import tempfile
import uuid

from manage import Node


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--image", default="geocontext:public-1")
    args = parser.parse_args()
    node = Node(dict(MODE="ip", PUBLIC_HOST="192.0.2.1", BIND_IP="127.0.0.1",
                     GEO_IMAGE=args.image, BACKUP_DIR=".local"))
    node.command[3] = "geo-check-" + uuid.uuid4().hex
    node.env.update(SITE="bootstrap", HTTP_PORT="28080", HTTPS_PORT="28443")
    try:
        node.run("up", "-d", "--wait", "geocontext", "gateway")
        assert not node.active_ip_gateway()
        with tempfile.TemporaryDirectory() as directory:
            cert = Path(directory) / "fullchain.pem"
            key = Path(directory) / "privkey.pem"
            subprocess.run(["openssl", "req", "-x509", "-newkey", "rsa:2048", "-nodes",
                            "-days", "1", "-subj", "/CN=192.0.2.1", "-addext",
                            "subjectAltName=IP:192.0.2.1", "-keyout", str(key),
                            "-out", str(cert)], check=True, stderr=subprocess.DEVNULL)
            data = io.BytesIO()
            with tarfile.open(fileobj=data, mode="w") as archive:
                for file in cert, key:
                    archive.add(file, "live/geo-192.0.2.1/" + file.name)
            node.run("run", "--rm", "-T", "--entrypoint", "tar", "-v",
                     node.command[3] + "_certificates:/test", "gateway",
                     "xf", "-", "-C", "/test", input=data.getvalue())
            context = ssl.create_default_context(cafile=str(cert))
        node.env["SITE"] = "ip"
        node.run("up", "-d", "--wait", "gateway")
        assert node.active_ip_gateway()
        node.reload()

        def request(path, status, method="GET", authority="192.0.2.1"):
            import socket
            client = http.client.HTTPSConnection("192.0.2.1", context=context, timeout=8)
            client.sock = context.wrap_socket(socket.create_connection(("127.0.0.1", 28443), 8),
                                              server_hostname="192.0.2.1")
            client.request(method, path, headers={"Host": authority})
            response = client.getresponse()
            body = response.read()
            client.close()
            assert response.status == status, (path, response.status)
            return body

        page = request("/", 200)
        assert b"did:cybercore:" in page and b"agent1.localhost" not in page
        assert b"<script" not in page
        request("/", 404, authority="other.invalid")
        for path in ("/health", "/site.css", "/site.js", "/auth/login", "/auth/callback", "/workspace",
                     "/api/auth/me", "/api/auth/history"):
            request(path, 404)
        for path in ("/auth/start", "/api/geocontext/viewer/session", "/api/auth/logout"):
            request(path, 404, "POST")
        node.run("up", "-d", "--wait", "--force-recreate", "geocontext")
        assert request("/", 200) == page
        print("HTTPS, isolation and DID persistence OK")
    finally:
        node.run("down", "-v")


if __name__ == "__main__":
    main()
