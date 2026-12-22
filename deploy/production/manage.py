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
import urllib.parse
import urllib.request

from snapshots import backup, restore

ROOT = Path(__file__).resolve().parent
DOMAIN = re.compile(r"(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z]{2,63}")
DID = re.compile(r"did:cybercore:[A-Za-z0-9_-]{20,200}")
MAX_EXTRA_AGENTS = 8


def _origin_key(value):
    url = urllib.parse.urlsplit(value)
    return f"{url.scheme}://{url.netloc}".lower()


def agents_path(root):
    return Path(root) / ".local" / "agents.json"


def read_extra_agents(root):
    path = agents_path(root)
    if not path.exists():
        return []
    try:
        data = json.loads(path.read_text(encoding="utf-8"))
    except (OSError, json.JSONDecodeError) as error:
        raise ValueError("Проверьте .local/agents.json") from error
    if not isinstance(data, list) or len(data) > MAX_EXTRA_AGENTS:
        raise ValueError("В .local/agents.json должен быть список не более чем из 8 агентов")
    return data


def write_extra_agents(root, agents):
    path = agents_path(root)
    path.parent.mkdir(parents=True, exist_ok=True)
    temporary = path.with_suffix(".tmp")
    temporary.write_text(json.dumps(agents, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    temporary.replace(path)


def _validate_extra_agents(cfg, raw):
    if len(raw) > MAX_EXTRA_AGENTS:
        raise ValueError(f"Можно добавить не более {MAX_EXTRA_AGENTS} дополнительных агентов")
    originals = {_origin_key(cfg["PUBLIC_AGENT_URL"]): cfg.get("PUBLIC_AGENT_NAME", "Основной агент")}
    dids = {cfg["OWNER_DID"]}
    cleaned = []
    for item in raw:
        if not isinstance(item, dict):
            raise ValueError("Запись агента в .local/agents.json должна быть объектом")
        name = item.get("name")
        url = item.get("url")
        did = item.get("did")
        if (not isinstance(name, str) or not name.strip() or len(name.strip()) > 200
                or any(ord(ch) < 32 for ch in name)):
            raise ValueError("Недопустимое имя агента в .local/agents.json")
        if not isinstance(url, str):
            raise ValueError("Укажите HTTPS-origin агента")
        _validate_origin(url, "URL агента")
        if not isinstance(did, str) or not DID.fullmatch(did):
            raise ValueError("Укажите корректный DID агента (did:cybercore:...)")
        origin = _origin_key(url)
        if origin in originals:
            raise ValueError("Адрес агента уже подтверждён: " + origin)
        if did in dids:
            raise ValueError("DID агента уже подтверждён")
        originals[origin] = name.strip()
        dids.add(did)
        cleaned.append({"name": name.strip(), "url": url, "did": did})
    return cleaned


def _validate_domain(host, label):
    if not isinstance(host, str) or "." not in host or len(host) > 253 or not DOMAIN.fullmatch(host):
        raise ValueError("Проверьте DNS-имя: " + label)


def _validate_image(value, label):
    if not isinstance(value, str) or not value.strip() or value != value.strip():
        raise ValueError("Не задан образ: " + label)
    if any(ch.isspace() for ch in value) or value.startswith("-"):
        raise ValueError("Недопустимая ссылка на образ: " + label)


def _validate_origin(value, label):
    try:
        url = urllib.parse.urlsplit(value)
    except ValueError as error:
        raise ValueError("Недопустимый адрес: " + label) from error
    if (url.scheme != "https" or not url.hostname or url.username or url.password
            or url.path not in ("", "/") or url.query or url.fragment
            or any(ch.isspace() for ch in value)):
        raise ValueError("Нужен HTTPS-origin без пути и параметров: " + label)


def settings(path):
    path = Path(path)
    cfg = {"_root": str(path.resolve().parent)}
    for line in path.read_text(encoding="utf-8-sig").splitlines():
        if line.strip() and not line.lstrip().startswith("#"):
            key, value = line.split("=", 1)
            cfg[key.strip()] = value.strip()
    host, mode = cfg["PUBLIC_HOST"], cfg["MODE"]
    if mode == "ip":
        if not ipaddress.IPv4Address(host).is_global or ipaddress.ip_address(host).is_multicast:
            raise ValueError("Нужен публичный IPv4")
    elif mode in ("domain", "funnel"):
        _validate_domain(host, "PUBLIC_HOST")
        if mode == "funnel" and not host.endswith(".ts.net"):
            raise ValueError("Укажите имя узла Funnel")
    else:
        raise ValueError("Неизвестный режим")
    bind = ipaddress.IPv4Address(cfg["BIND_IP"])
    if bind.is_unspecified or bind.is_multicast:
        raise ValueError("Нужен конкретный адрес интерфейса")
    _validate_image(cfg["GEO_IMAGE"], "GEO_IMAGE")
    _validate_image(cfg["FRONTEND_IMAGE"], "FRONTEND_IMAGE")
    if mode == "domain":
        cabinet = cfg.get("CABINET_HOST", "")
        _validate_domain(cabinet, "CABINET_HOST")
        if cabinet == host:
            raise ValueError("CABINET_HOST должен отличаться от PUBLIC_HOST")
        owner = cfg.get("OWNER_DID", "")
        if not DID.fullmatch(owner):
            raise ValueError("Укажите подтверждённый OWNER_DID")
        _validate_origin(cfg.get("PUBLIC_AGENT_URL", ""), "PUBLIC_AGENT_URL")
        name = cfg.get("PUBLIC_AGENT_NAME", "Cybercore Agent")
        if not name or len(name) > 200 or "\n" in name or "\r" in name:
            raise ValueError("Недопустимое имя агента")
        ttl = cfg.get("SESSION_TTL_SECONDS", "1800")
        if not ttl.isdigit() or not 300 <= int(ttl) <= 86400:
            raise ValueError("SESSION_TTL_SECONDS должен быть в диапазоне 300..86400")
        cfg["_agents"] = _validate_extra_agents(cfg, read_extra_agents(cfg["_root"]))
    else:
        if read_extra_agents(cfg["_root"]):
            raise ValueError("Дополнительные агенты поддерживаются только в MODE=domain")
        cfg["_agents"] = []
    return cfg


def environment(cfg):
    tunnel = cfg["MODE"] == "funnel"
    env = dict(os.environ, SITE=cfg["MODE"], PUBLIC_HOST=cfg["PUBLIC_HOST"],
               ACME_EMAIL=cfg.get("ACME_EMAIL", ""),
               GEO_IMAGE=cfg["GEO_IMAGE"], FRONTEND_IMAGE=cfg["FRONTEND_IMAGE"],
               BIND_IP="127.0.0.1" if tunnel else cfg["BIND_IP"],
               HTTP_PORT="18080" if tunnel else "80", HTTPS_PORT="18443" if tunnel else "443")
    if cfg["MODE"] == "domain":
        env.update(
            CABINET_HOST=cfg["CABINET_HOST"],
            AUTH_MODE="ViewerV2",
            PUBLIC_ORIGIN="https://" + cfg["CABINET_HOST"],
            LANDING_ORIGIN="https://" + cfg["PUBLIC_HOST"],
            ALLOWED_HOSTS=";".join([cfg["CABINET_HOST"], cfg["PUBLIC_HOST"], "localhost"]),
            OWNER_DID=cfg["OWNER_DID"],
            PUBLIC_AGENT_NAME=cfg.get("PUBLIC_AGENT_NAME", "Cybercore Agent"),
            PUBLIC_AGENT_URL=cfg["PUBLIC_AGENT_URL"],
            SESSION_TTL_SECONDS=cfg.get("SESSION_TTL_SECONDS", "1800"),
        )
        for index, agent in enumerate(cfg.get("_agents", []), start=1):
            env[f"EXTRA_AGENT_{index}_NAME"] = agent["name"]
            env[f"EXTRA_AGENT_{index}_URL"] = agent["url"]
            env[f"EXTRA_AGENT_{index}_DID"] = agent["did"]
    else:
        # Режимы ip и funnel сохраняют только витрину без входа.
        env.update(
            CABINET_HOST="",
            AUTH_MODE="Disabled",
            PUBLIC_ORIGIN="https://" + cfg["PUBLIC_HOST"],
            LANDING_ORIGIN="https://" + cfg["PUBLIC_HOST"],
            ALLOWED_HOSTS=";".join([cfg["PUBLIC_HOST"], "localhost"]),
            OWNER_DID="", PUBLIC_AGENT_NAME="", PUBLIC_AGENT_URL="",
            SESSION_TTL_SECONDS="1800",
        )
    return env


def add_agent(env_path, name, url, did):
    """Добавляет подтверждённого агента в .local/agents.json после проверки конфигурации."""
    cfg = settings(env_path)
    if cfg["MODE"] != "domain":
        raise ValueError("Дополнительные агенты поддерживаются только в MODE=domain")
    extras = list(cfg.get("_agents", []))
    extras.append({"name": name.strip() if isinstance(name, str) else name,
                   "url": url.strip() if isinstance(url, str) else url,
                   "did": did.strip() if isinstance(did, str) else did})
    cleaned = _validate_extra_agents(cfg, extras)
    write_extra_agents(cfg["_root"], cleaned)
    return cleaned[-1]


def remove_agent(env_path, key):
    """Удаляет дополнительного агента по URL, origin или DID."""
    cfg = settings(env_path)
    if cfg["MODE"] != "domain":
        raise ValueError("Дополнительные агенты поддерживаются только в MODE=domain")
    extras = list(cfg.get("_agents", []))
    normalized = key.strip().lower()
    found = None
    for index, agent in enumerate(extras):
        if (agent["url"].lower() == normalized or agent["did"].lower() == normalized
                or _origin_key(agent["url"]) == normalized):
            found = extras.pop(index)
            break
    if found is None:
        raise ValueError("Дополнительный агент не найден")
    write_extra_agents(cfg["_root"], extras)
    return found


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
        # Порт 443 публикуется только на время проверки TLS-ALPN-01: шлюз к этому
        # моменту остановлен. Пробная выдача пишет сертификат во временный каталог
        # контейнера и не заменяет рабочий сертификат в томе.
        self.run("run", "--rm", "-T", "--service-ports", "lego", "run",
                 "--accept-tos", "--email", self.cfg["ACME_EMAIL"],
                 "--server", "letsencrypt-staging" if staging else "letsencrypt",
                 "--profile", "shortlived", "--domains", self.host,
                 "--tls", "--tls.address", ":443",
                 "--path", "/tmp/lego" if staging else "/data",
                 "--cert.name", "geo-" + self.host)

    def start(self, staging=False):
        if self.mode == "ip":
            if "@" not in self.cfg["ACME_EMAIL"]:
                raise ValueError("Для IP требуется ACME_EMAIL")
            active = self.active_ip_gateway()
            if self.running("gateway"):
                self.run("stop", "gateway")
            try:
                self.issue(staging)
            except BaseException:
                if active:
                    self.run("up", "-d", "--wait", "gateway")
                raise
            if staging:
                if active:
                    self.run("up", "-d", "--wait", "gateway")
                return
        elif self.mode == "domain":
            if "@" not in self.cfg.get("ACME_EMAIL", ""):
                raise ValueError("Для домена требуется ACME_EMAIL")
        elif staging:
            raise ValueError("Пробная выдача только для IP")
        self.run("up", "-d", "--wait", "geocontext", "frontend", "gateway")

    def renew(self):
        # TLS-ALPN-01 принимает lego на 443, поэтому рабочий шлюз кратковременно
        # останавливается и запускается снова даже при ошибке выдачи: старый
        # сертификат остаётся в томе, пока lego не запишет новый.
        self.run("stop", "gateway")
        try:
            self.issue()
        finally:
            self.run("up", "-d", "--wait", "gateway")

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

    def check_tls(self, host=None):
        host = host or self.host
        if self.mode == "funnel":
            targets = [host]
        else:
            # Docker Desktop на Windows может не пропускать подключение с самого
            # хоста к собственному LAN-адресу, поэтому запасной вариант — PUBLIC_HOST.
            targets = [self.env["BIND_IP"], host]
        last_error = None
        for address in targets:
            try:
                with socket.create_connection((address, 443), timeout=8) as sock:
                    context = ssl.create_default_context()
                    with context.wrap_socket(sock, server_hostname=host) as tls:
                        not_after = tls.getpeercert()["notAfter"]
                break
            except (TimeoutError, ConnectionError) as error:
                last_error = error
        else:
            raise last_error
        hours = (ssl.cert_time_to_seconds(not_after) - time.time()) / 3600
        print(f"TLS {host}: {hours:.1f} ч")
        if hours < 48:
            raise ValueError("Сертификат истекает менее чем через 48 часов")

    def status(self):
        self.check_ip()
        states = self.run("ps", "-a", "--format", "json", stdout=subprocess.PIPE).stdout
        services = {row["Service"]: row for row in map(json.loads, states.splitlines())}
        for name in ("geocontext", "frontend", "gateway"):
            row = services.get(name, {})
            print(name, row.get("State"), row.get("Health"))
            if row.get("State") != "running":
                raise ValueError("Узел недоступен")
            if name in ("geocontext", "frontend") and row.get("Health") != "healthy":
                raise ValueError("Узел недоступен")
        self.run("exec", "-T", "geocontext", "df", "-h", "/data", "/audit", "/keys")
        if self.mode == "domain":
            self.check_tls(self.host)
            self.check_tls(self.cfg["CABINET_HOST"])
        else:
            self.check_tls()
        last = max((f.stat().st_mtime for f in self.backups.glob("geo-*.tar.age")), default=0)
        if time.time() - last > 36 * 3600:
            raise ValueError("Нет свежей резервной копии")
        print(f"Последняя копия: {(time.time() - last) / 3600:.1f} ч назад")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("action", choices=["config", "up", "stage", "maintain", "status",
                                           "stop", "backup", "restore", "agent"])
    parser.add_argument("operation", nargs="?")
    parser.add_argument("values", nargs="*")
    parser.add_argument("--archive", type=Path)
    parser.add_argument("--identity", type=Path)
    args = parser.parse_args()
    if args.action == "agent":
        env_path = ROOT / ".env"
        if args.operation == "list":
            cfg = settings(env_path)
            print(f"{cfg.get('PUBLIC_AGENT_NAME', 'Основной агент')}: {cfg['PUBLIC_AGENT_URL']} ({cfg['OWNER_DID']})")
            for item in cfg.get("_agents", []):
                print(f"{item['name']}: {item['url']} ({item['did']})")
            return
        if args.operation == "add":
            if len(args.values) != 3:
                parser.error("Формат: python manage.py agent add \"Имя\" https://agent.example did:cybercore:...")
            added = add_agent(env_path, *args.values)
            print(f"Добавлен агент: {added['name']} — {added['url']}")
            print("Выполните: python manage.py up")
            return
        if args.operation == "remove":
            if len(args.values) != 1:
                parser.error("Формат: python manage.py agent remove https://agent.example|did:cybercore:...")
            removed = remove_agent(env_path, args.values[0])
            print(f"Удалён агент: {removed['name']} — {removed['url']}")
            print("Выполните: python manage.py up")
            return
        parser.error("Используйте: python manage.py agent list|add|remove")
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
                node.renew()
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
