"""Управление публичным узлом за Caddy с HTTPS и обязательным Basic Auth.

Экспериментальный режим без Tailscale. Требует Docker Desktop, Python 3.11+ и
проброса на роутере TCP 80, 443 и AGENT_PORT (по умолчанию 8443) на BIND_IP.
"""
import argparse
import base64
import ipaddress
import json
import os
from pathlib import Path
import re
import secrets
import socket
import ssl
import subprocess
import sys
import tempfile
import time

ROOT = Path(__file__).resolve().parent
REPO = ROOT.parents[1]
PROFILES = ["--profile", "rag", "--profile", "acme"]


def read_env(path):
    cfg = {}
    for line in path.read_text(encoding="utf-8-sig").splitlines():
        if line.strip() and not line.lstrip().startswith("#"):
            key, value = line.split("=", 1)
            cfg[key.strip()] = value.strip().strip("'\"")
    return cfg


def settings(path=ROOT / ".env"):
    if not path.exists():
        raise ValueError("Нет deploy/public-edge/.env (скопируйте .env.example)")
    cfg = read_env(path)
    host = cfg["PUBLIC_HOST"]
    try:
        address = ipaddress.IPv4Address(host)
    except ipaddress.AddressValueError as error:
        raise ValueError("PUBLIC_HOST должен быть IPv4-адресом") from error
    if not address.is_global or address.is_multicast:
        raise ValueError("Нужен публичный IPv4")
    bind = ipaddress.IPv4Address(cfg["BIND_IP"])
    if bind.is_unspecified or bind.is_multicast or bind.is_loopback:
        raise ValueError("BIND_IP должен быть конкретным адресом интерфейса")
    port = int(cfg.get("AGENT_PORT", "8443"))
    if not (1 <= port <= 65535) or port in (80, 443):
        raise ValueError("AGENT_PORT должен быть отдельным TCP-портом")
    user = cfg.get("BASIC_AUTH_USER", "admin")
    if not re.fullmatch(r"[A-Za-z0-9._-]{1,64}", user):
        raise ValueError("Недопустимое имя BASIC_AUTH_USER")
    cfg["AGENT_PORT"] = str(port)
    cfg["BASIC_AUTH_USER"] = user
    return cfg


def environment(cfg, site=None):
    local = ROOT / ".local"
    env = dict(os.environ)
    env.update(
        PUBLIC_HOST=cfg["PUBLIC_HOST"],
        BIND_IP=cfg["BIND_IP"],
        AGENT_PORT=cfg["AGENT_PORT"],
        AGENT_HTTPS_PORT=cfg["AGENT_PORT"],
        HTTP_PORT="80",
        HTTPS_PORT="443",
        SITE=site or "bootstrap",
        RAG_ENABLED="true",
        RAG_SCOPE_SECRET_FILE=str(local / "rag_scope_secret"),
    )
    return env


def compose(cfg, args, site=None, check=True, capture=False):
    command = ["docker", "compose", "-f", "compose.yaml",
               "-f", "deploy/public-edge/compose.yaml", *PROFILES, *args]
    return subprocess.run(command, cwd=REPO, env=environment(cfg, site), check=check,
                          stdout=subprocess.PIPE if capture else None,
                          stderr=subprocess.PIPE if capture else None, text=True)


def ensure_secret():
    local = ROOT / ".local"
    local.mkdir(exist_ok=True)
    secret = local / "rag_scope_secret"
    if not secret.exists():
        secret.write_text(secrets.token_hex(32), encoding="ascii")
    return secret


def ensure_auth(cfg, rotate=False):
    local = ROOT / ".local"
    local.mkdir(exist_ok=True)
    password_file = local / "edge_password.txt"
    auth_file = local / "basic-auth.caddy"
    user = cfg["BASIC_AUTH_USER"]
    if rotate or not password_file.exists():
        password_file.write_text(secrets.token_urlsafe(18), encoding="ascii")
    password = password_file.read_text(encoding="ascii").strip()
    if not rotate and auth_file.exists():
        text = auth_file.read_text(encoding="utf-8")
        if f"\n    {user} " in text:
            return
    result = subprocess.run(
        ["docker", "run", "--rm", "caddy:2.10-alpine", "caddy", "hash-password",
         "--algorithm", "bcrypt", "--plaintext", password],
        check=True, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True)
    password_hash = result.stdout.strip().splitlines()[-1].strip()
    if not re.fullmatch(r"\$2[aby]\$\d{2}\$[./A-Za-z0-9]{53}", password_hash):
        raise ValueError("Не удалось получить bcrypt-хеш пароля")
    auth_file.write_text(f"basic_auth {{\n    {user} {password_hash}\n}}\n", encoding="utf-8")


def issue(cfg, staging=False):
    if "@" not in cfg.get("ACME_EMAIL", ""):
        raise ValueError("Для сертификата IP укажите ACME_EMAIL")
    compose(cfg, [
        "run", "--rm", "-T", "certbot", "certonly", "--non-interactive", "--agree-tos",
        "--email", cfg["ACME_EMAIL"], "--preferred-profile", "shortlived",
        "--webroot", "--webroot-path", "/challenge",
        "--cert-name", "geo-" + cfg["PUBLIC_HOST"], "--ip-address", cfg["PUBLIC_HOST"],
        *(["--dry-run"] if staging else ["--keep-until-expiring"]),
    ])


def start(cfg, staging=False):
    ensure_secret()
    ensure_auth(cfg)
    if "@" not in cfg.get("ACME_EMAIL", ""):
        raise ValueError("Для сертификата IP укажите ACME_EMAIL")
    compose(cfg, ["up", "-d", "--no-deps", "--wait", "--wait-timeout", "120", "edge"], site="bootstrap")
    issue(cfg, staging)
    if staging:
        return
    compose(cfg, ["up", "-d", "--wait", "--wait-timeout", "300",
                  "geocontext", "rag", "rag-relay", "qdrant"], site="ip")
    compose(cfg, ["up", "-d", "--force-recreate", "--wait", "--wait-timeout", "120", "edge"], site="ip")


def reload_edge(cfg):
    compose(cfg, ["exec", "-T", "edge", "caddy", "reload", "--force", "--adapter", "caddyfile",
                  "--config", "/etc/caddy/sites/ip"], site="ip")


def maintain(cfg):
    ensure_secret()
    ensure_auth(cfg)
    issue(cfg, False)
    reload_edge(cfg)
    status(cfg)


def check_https(cfg):
    context = ssl._create_unverified_context()
    with socket.create_connection((cfg["BIND_IP"], 443), timeout=8) as raw:
        with context.wrap_socket(raw, server_hostname=cfg["PUBLIC_HOST"]) as tls:
            cert = tls.getpeercert(binary_form=True)
    with tempfile.NamedTemporaryFile("w", suffix=".pem", delete=False) as file:
        file.write(ssl.DER_cert_to_PEM_cert(cert))
        name = file.name
    try:
        decoded = ssl._ssl._test_decode_cert(name)
    finally:
        Path(name).unlink(missing_ok=True)
    hours = (ssl.cert_time_to_seconds(decoded["notAfter"]) - time.time()) / 3600
    print(f"TLS: {hours:.1f} ч")
    if hours < 48:
        raise ValueError("Сертификат истекает менее чем через 48 часов")


def check_auth(cfg):
    user = cfg["BASIC_AUTH_USER"]
    password = (ROOT / ".local" / "edge_password.txt").read_text(encoding="ascii").strip()
    token = base64.b64encode(f"{user}:{password}".encode()).decode()
    context = ssl._create_unverified_context()
    for path, expected in (("/health", 200),):
        with socket.create_connection((cfg["BIND_IP"], 443), timeout=8) as raw:
            with context.wrap_socket(raw, server_hostname=cfg["PUBLIC_HOST"]) as tls:
                tls.sendall(f"GET {path} HTTP/1.1\r\nHost: {cfg['PUBLIC_HOST']}\r\n"
                            f"Authorization: Basic {token}\r\nConnection: close\r\n\r\n".encode())
                response = tls.recv(4096)
        if f" {expected} ".encode() not in response.split(b"\r\n", 1)[0]:
            raise ValueError("Проверка входа через шлюз не пройдена")
        with socket.create_connection((cfg["BIND_IP"], 443), timeout=8) as raw:
            with context.wrap_socket(raw, server_hostname=cfg["PUBLIC_HOST"]) as tls:
                tls.sendall(f"GET {path} HTTP/1.1\r\nHost: {cfg['PUBLIC_HOST']}\r\n"
                            "Connection: close\r\n\r\n".encode())
                response = tls.recv(4096)
        if b" 401 " not in response.split(b"\r\n", 1)[0]:
            raise ValueError("Шлюз отвечает без Basic Auth — проверьте конфигурацию")
    print("Basic Auth: 401 без пароля, 200 с паролем")


def status(cfg):
    states = compose(cfg, ["ps", "-a", "--format", "json"], site="ip", capture=True).stdout
    services = {row["Service"]: row for row in map(json.loads, states.splitlines()) if row.get("Service")}
    for name in ("geocontext", "rag", "rag-relay", "qdrant", "edge"):
        row = services.get(name, {})
        print(name, row.get("State"), row.get("Health"))
        if row.get("State") != "running" or name in ("geocontext", "rag", "edge") and row.get("Health") != "healthy":
            raise ValueError("Узел недоступен")
    check_https(cfg)
    check_auth(cfg)


def stop(cfg):
    compose(cfg, ["stop", "edge"], site="ip")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("action", choices=["config", "auth", "up", "stage", "maintain", "status", "stop"])
    parser.add_argument("--rotate", action="store_true")
    args = parser.parse_args()
    cfg = settings()
    if args.action == "config":
        ensure_secret()
        ensure_auth(cfg, args.rotate)
        compose(cfg, ["config", "--quiet"], site="ip")
        print("Конфигурация корректна; пароль Basic Auth:", ROOT / ".local" / "edge_password.txt")
    elif args.action == "auth":
        ensure_auth(cfg, args.rotate)
        print("Пароль Basic Auth:", ROOT / ".local" / "edge_password.txt")
    elif args.action == "up":
        start(cfg)
        status(cfg)
    elif args.action == "stage":
        start(cfg, staging=True)
        print("Пробная выдача certificate прошла; запустите up")
    elif args.action == "maintain":
        maintain(cfg)
    elif args.action == "status":
        status(cfg)
    elif args.action == "stop":
        stop(cfg)


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError, KeyError, ssl.SSLError, subprocess.CalledProcessError) as error:
        print("Ошибка обслуживания:", type(error).__name__, file=sys.stderr)
        if isinstance(error, (ValueError, KeyError)):
            print(error, file=sys.stderr)
        sys.exit(1)
