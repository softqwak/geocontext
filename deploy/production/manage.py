"""Управление независимым публичным узлом. Python 3.11+."""
import argparse
import ipaddress
import json
import os
from pathlib import Path
import re
import socket
import sqlite3
import ssl
import subprocess
import sys
import time
import urllib.request

from snapshots import backup, restore

ROOT = Path(__file__).resolve().parent


def settings(path):
    cfg = {}
    for line in path.read_text(encoding="utf-8-sig").splitlines():
        if line.strip() and not line.lstrip().startswith("#"):
            key, value = line.split("=", 1)
            cfg[key.strip()] = value.strip()
    host, mode = cfg["PUBLIC_HOST"], cfg["MODE"]
    if mode == "ip":
        if not ipaddress.IPv4Address(host).is_global or ipaddress.ip_address(host).is_multicast:
            raise ValueError("Нужен публичный IPv4")
    elif mode in ("domain", "funnel"):
        if "." not in host or len(host) > 253 or not re.fullmatch(
                r"(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z]{2,63}", host):
            raise ValueError("Проверьте DNS-имя")
        if mode == "funnel" and not host.endswith(".ts.net"):
            raise ValueError("Укажите имя узла Funnel")
    else:
        raise ValueError("Неизвестный режим")
    bind = ipaddress.IPv4Address(cfg["BIND_IP"])
    if bind.is_unspecified or bind.is_multicast:
        raise ValueError("Нужен конкретный адрес интерфейса")
    return cfg


def environment(cfg):
    tunnel = cfg["MODE"] == "funnel"
    return dict(os.environ, SITE=cfg["MODE"], PUBLIC_HOST=cfg["PUBLIC_HOST"],
                GEO_IMAGE=cfg["GEO_IMAGE"], BIND_IP="127.0.0.1" if tunnel else cfg["BIND_IP"],
                HTTP_PORT="18080" if tunnel else "80", HTTPS_PORT="18443" if tunnel else "443")


class Node:
    def __init__(self, cfg):
        self.cfg = cfg
        self.env = environment(cfg)
        self.host = cfg["PUBLIC_HOST"]
        self.mode = cfg["MODE"]
        self.backups = ROOT / cfg["BACKUP_DIR"]
        self.command = ["docker", "compose", "-p", "geocontext-production",
                        "-f", str(ROOT / "compose.yaml")]

    def run(self, *args, **kwargs):
        return subprocess.run([*self.command, *args], env=self.env, cwd=ROOT, check=True, **kwargs)

    def running(self, service):
        return bool(self.run("ps", "-q", "--status", "running", service,
                             stdout=subprocess.PIPE).stdout.strip())

    def active_ip_gateway(self):
        state = self.run("ps", "--status", "running", "--format", "json", "gateway",
                         stdout=subprocess.PIPE).stdout
        return any("geo.site=ip" in json.loads(line)["Labels"].split(",")
                   for line in state.splitlines())

    def issue(self, staging=False):
        if self.mode != "ip" or "@" not in self.cfg["ACME_EMAIL"]:
            raise ValueError("Для IP требуется ACME_EMAIL")
        self.run("run", "--rm", "-T", "certbot", "certonly", "--non-interactive",
                 "--agree-tos", "--email", self.cfg["ACME_EMAIL"], "--preferred-profile",
                 "shortlived", "--webroot", "--webroot-path", "/challenge",
                 "--cert-name", "geo-" + self.host, "--ip-address", self.host,
                 *(["--dry-run"] if staging else ["--keep-until-expiring"]))

    def start(self, staging=False):
        if self.mode == "ip":
            if "@" not in self.cfg["ACME_EMAIL"]:
                raise ValueError("Для IP требуется ACME_EMAIL")
            self.bootstrap()
            self.issue(staging)
            if staging:
                return
        elif staging:
            raise ValueError("Пробная выдача только для IP")
        self.run("up", "-d", "--wait", "geocontext", "gateway")
        if self.mode == "ip":
            self.reload()

    def bootstrap(self):
        subprocess.run([*self.command, "up", "-d", "gateway"], cwd=ROOT,
                       env=dict(self.env, SITE="bootstrap"), check=True)

    def reload(self):
        self.run("exec", "-T", "gateway", "caddy", "reload", "--force",
                 "--adapter", "caddyfile", "--config", "/etc/geo/ip")

    def check_ip(self):
        url = self.cfg.get("IP_CHECK_URL")
        if self.mode == "ip" and url:
            if not url.startswith("https://"):
                raise ValueError("Для проверки IP требуется HTTPS")
            with urllib.request.urlopen(url, timeout=8) as response:
                actual = ipaddress.IPv4Address(response.read(64).decode().strip())
            if str(actual) != self.host:
                self.run("stop", "gateway")
                raise ValueError("Внешний IP изменился. Шлюз остановлен, обновите PUBLIC_HOST.")

    def check_tls(self):
        address = self.host if self.mode == "funnel" else self.env["BIND_IP"]
        with socket.create_connection((address, 443), timeout=8) as sock:
            with ssl.create_default_context().wrap_socket(sock, server_hostname=self.host) as tls:
                hours = (ssl.cert_time_to_seconds(tls.getpeercert()["notAfter"]) - time.time()) / 3600
                print(f"TLS: {hours:.1f} ч")
                if hours < 48:
                    raise ValueError("Сертификат истекает менее чем через 48 часов")

    def status(self):
        self.check_ip()
        states = self.run("ps", "-a", "--format", "json", stdout=subprocess.PIPE).stdout
        services = {row["Service"]: row for row in map(json.loads, states.splitlines())}
        for name in ("geocontext", "gateway"):
            row = services.get(name, {})
            print(name, row.get("State"), row.get("Health"))
            if row.get("State") != "running" or name == "geocontext" and row.get("Health") != "healthy":
                raise ValueError("Узел недоступен")
        self.run("exec", "-T", "geocontext", "df", "-h", "/data", "/audit", "/keys")
        try:
            self.check_tls()
        except ssl.SSLCertVerificationError:
            if self.mode == "ip":
                self.bootstrap()
            raise
        last = max((f.stat().st_mtime for f in self.backups.glob("geo-*.tar.age")), default=0)
        if time.time() - last > 36 * 3600:
            raise ValueError("Нет свежей резервной копии")
        print(f"Последняя копия: {(time.time() - last) / 3600:.1f} ч назад")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("action", choices=["config", "up", "stage", "maintain", "status",
                                           "stop", "backup", "restore"])
    parser.add_argument("--archive", type=Path)
    parser.add_argument("--identity", type=Path)
    args = parser.parse_args()
    node = Node(settings(ROOT / ".env"))
    if args.action in ("backup", "maintain"):
        # После сна оба пропущенных задания могут стартовать одновременно.
        local = ROOT / ".local"
        local.mkdir(exist_ok=True)
        with sqlite3.connect(local / "scheduler.db", timeout=600) as lock:
            lock.execute("BEGIN EXCLUSIVE")
            execute(node, args)
    else:
        if args.action == "restore" and (not args.archive or not args.identity):
            parser.error("Укажите --archive и --identity")
        execute(node, args)


def execute(node, args):
    if args.action == "config":
        node.run("config", "--quiet")
    elif args.action == "stop":
        node.run("stop", "gateway")
    elif args.action in ("stage", "up"):
        node.check_ip()
        node.start(args.action == "stage")
    elif args.action == "maintain":
        node.check_ip()
        if node.mode == "ip" and node.active_ip_gateway():
            try:
                node.issue()
                node.reload()
            except subprocess.CalledProcessError:
                node.status()
                raise
        node.status()
    elif args.action == "backup":
        backup(node)
    elif args.action == "restore":
        restore(node, args.archive, args.identity)
    else:
        node.status()


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError, KeyError, sqlite3.Error, subprocess.CalledProcessError) as error:
        print("Ошибка обслуживания:", type(error).__name__, file=sys.stderr)
        if isinstance(error, (ValueError, KeyError)):
            print(error, file=sys.stderr)
        sys.exit(1)
