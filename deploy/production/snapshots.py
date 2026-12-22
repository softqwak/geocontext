"""Согласованные копии томов без открытого архива на диске."""
from datetime import datetime, timezone
from pathlib import Path
import re
import subprocess


def prune(directory):
    files = sorted((p for p in directory.iterdir()
                    if re.fullmatch(r"geo-\d{8}T\d{6}Z\.tar\.age", p.name)), reverse=True)
    days, weeks = set(), set()
    for path in files:
        stamp = datetime.strptime(path.name, "geo-%Y%m%dT%H%M%SZ.tar.age")
        week = stamp.isocalendar()[:2]
        daily = len(days) < 7 and stamp.date() not in days
        weekly = len(weeks) < 4 and week not in weeks
        if not daily and not weekly:
            path.unlink()
        days.add(stamp.date())
        weeks.add(week)


def pipe(producer, consumer, node, output=None):
    with subprocess.Popen(producer, env=node.env, stdout=subprocess.PIPE) as source:
        try:
            subprocess.run(consumer, env=node.env, stdin=source.stdout, stdout=output, check=True)
        finally:
            source.stdout.close()
        if source.wait():
            raise ValueError("Не удалось прочитать все данные")


def helper(node, script):
    return [*node.command, "run", "--rm", "--no-deps", "-T", "--entrypoint", "sh",
            "geocontext", "-ec", script]


def backup(node):
    recipient = node.cfg["AGE_RECIPIENT"]
    if not re.fullmatch("age1[a-z0-9]{58}", recipient):
        raise ValueError("Укажите открытый ключ age")
    subprocess.run(["age", "--version"], check=True)
    node.backups.mkdir(parents=True, exist_ok=True)
    target = node.backups / datetime.now(timezone.utc).strftime("geo-%Y%m%dT%H%M%SZ.tar.age")
    temporary = target.with_suffix(".partial")
    if not node.running("geocontext"):
        raise ValueError("Для копирования нужен работающий узел")
    try:
        node.run("stop", "geocontext")
        if node.running("geocontext"):
            raise ValueError("Не удалось остановить приложение")
        with temporary.open("xb") as output:
            pipe(helper(node, "cd /; test -s keys/service.pk8 && test -s data/geo.db && "
                        "test -s audit/events.db && tar cf - data keys audit"),
                 ["age", "-r", recipient], node, output)
        temporary.rename(target)
    finally:
        node.run("start", "geocontext")
    prune(node.backups)
    print(target.name)


def restore(node, archive: Path, identity: Path):
    if any(node.running(name) for name in ("geocontext", "frontend", "gateway")):
        raise ValueError("Восстановление возможно только на новом остановленном узле")
    decrypt = ["age", "-d", "-i", str(identity), str(archive)]
    subprocess.run(decrypt, stdout=subprocess.DEVNULL, check=True)
    pipe(decrypt, helper(node, """
        cd /
        for dir in data keys audit; do
            test -z "$(ls -A "$dir")" || exit 1
        done
        tar xf - --no-same-owner --skip-old-files data keys audit
        test -s keys/service.pk8 && test -s data/geo.db && test -s audit/events.db
    """), node)
