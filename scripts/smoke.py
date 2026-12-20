"""Run from the project root after start.ps1. Python 3 standard library."""
import argparse
import base64
import hashlib
import http.client
import json
import ssl
import socket
import subprocess
from pathlib import Path
from urllib.parse import urlsplit, parse_qs

parser = argparse.ArgumentParser()
parser.add_argument("--secrets", type=Path, required=True, help="Test agent password directory")
parser.add_argument("--ca", type=Path, default=Path("../cybercore-gateway/.local/root.crt"))
parser.add_argument("--agents-only", action="store_true")
parser.add_argument("--research", action="store_true", help="Save synthetic research under test agent 1")
args = parser.parse_args()
tls = ssl.create_default_context(cafile=args.ca)
geo = "geocontext.localhost"


def client():
    cookies = {}

    def send(host, path, status=200, data=None, origin=None):
        conn = http.client.HTTPSConnection(host, context=tls, timeout=20)
        conn.sock = tls.wrap_socket(socket.create_connection(("127.0.0.1",443),timeout=20), server_hostname=host)
        jar = cookies.setdefault(host,{})
        headers = {"Cookie":"; ".join(k+"="+v for k,v in jar.items())}
        if data is not None:
            headers.update({"Origin":origin or "https://"+host,"Content-Type":"application/json"})
        conn.request("GET" if data is None else "POST",path,None if data is None else json.dumps(data),headers)
        res = conn.getresponse()
        body = res.read()
        conn.close()
        assert res.status == status, (host,path.split("?")[0],res.status,status)
        for c in res.headers.get_all("Set-Cookie",[]):
            k,v = c.split(";")[0].split("=",1)
            jar[k]=v
        if status==302:
            return urlsplit(res.headers["Location"])
        return json.loads(body) if body and "application/json" in res.headers.get("Content-Type","") else body
    return send,cookies


def login(n):
    host=f"agent{n}.localhost"
    send,cookies=client()
    send(geo,"/workspace",302)
    send(geo,"/workspace/new",302)
    send(geo,"/workspace/search",302)
    send(geo,"/history",302)
    send(geo,"/settings",302)
    send(geo,"/api/auth/me",401)
    send(geo,"/api/auth/history",401)
    send(geo,"/auth/start",422,{"agent":"log-canary-do-not-record"})
    send(geo,"/auth/login")
    send(host,"/login")
    agent="https://"+host
    url=urlsplit(send(geo,"/auth/start",data={"agent":agent})["url"])
    assert url.hostname==host
    path=url.path+"?"+url.query
    assert send(host,path,302).path=="/login"
    did=send(host,"/api/agents")["items"][0]["did"]
    send(host,"/api/auth/login",data={"did":did,"password":(args.secrets / f"agent{n}.txt").read_text().strip()})
    result=send(host,path,302)
    assert result.hostname==geo and result.fragment.startswith("a=")
    send(geo,result.path+"?"+result.query)
    proof=json.loads(base64.urlsafe_b64decode(result.fragment[2:]+"==="))
    exchange="/api/geocontext/viewer/session"
    state=parse_qs(result.query)["state"][0]
    data={"state":state,"assertion":proof}
    send(geo,exchange,403,data,"https://other.localhost")
    send(geo,exchange,401,dict(data,assertion=dict(proof,signature="log-canary-do-not-record")))
    send(geo,exchange,401,dict(data,state="0"*64))
    send(geo,exchange,204,data)
    retry=urlsplit(send(geo,"/auth/start",data={"agent":agent})["url"])
    callback=urlsplit(parse_qs(retry.query)["url"][0])
    send(geo,exchange,401,dict(data,state=parse_qs(callback.query)["state"][0]))
    workspace = send(geo,"/workspace")
    assert all(marker in workspace for marker in (b'id="tour"', b'id="theme"', b'id="lesson"', b'id="mine"', b'id="start"', b'id="menu"', b'id="collapse"', b'id="categories"'))
    assert b'id="import"' not in workspace and b'id="versions"' not in workspace
    assert b'id="session"' in workspace and b'id="more"' in workspace and b'<aside' not in workspace
    search = send(geo, "/workspace/search")
    assert all(field in search for field in (b'id="scope"', b'id="period"', b'id="source"', b'class="info"'))
    assert b'id="compact-toggle"' in send(geo, "/workspace/research")
    assert b'v@' not in search
    new_page = send(geo, "/workspace/new")
    assert b'id="import"' in new_page and b'id="preview"' in new_page and b'picker-choice' in new_page
    assert b'id="compound"' in send(geo, "/workspace/example")
    assert b'id="walkthrough"' in send(geo, "/workspace/example?lesson=park")
    assert b'id="retry"' in send(geo, "/workspace/example?lesson=sensor")
    for area in ("research", "problem", "context", "data", "run", "results", "claim"):
        assert b'id="versions"' in send(geo, "/workspace/" + area)
    assert b'id="history"' in send(geo, "/history")
    settings = send(geo, "/settings")
    assert all(field in settings for field in (b'id="compact"', b'id="appearance"', b'id="size"'))
    demo = [row for row in send(geo, "/api/research") if row["example"]]
    assert len(demo) == 27
    group = next(row for row in demo if row["kind"] == "group")
    assert len(group["links"]) == 3 and group["execution"] is None
    me=send(geo,"/api/auth/me")
    assert me["subject"]==did
    history=send(geo,"/api/auth/history?subject=ignored")
    assert history[0]["action"]=="SignedIn"
    assert all(set(row)=={"action","time"} for row in history)
    print(host,"OK",hashlib.sha256(did.encode()).hexdigest()[:16])
    return send,cookies,me


if args.agents_only:
    for n in (1, 2):
        send, _ = client()
        host = f"agent{n}.localhost"
        send(host, "/health")
        did = send(host, "/api/agents")["items"][0]["did"]
        password = (args.secrets / f"agent{n}.txt").read_text().strip()
        send(host, "/api/auth/login", data={"did": did, "password": password})
        print(host, "independent login OK", hashlib.sha256(did.encode()).hexdigest()[:16])
    raise SystemExit(0)

a,b=login(1),login(2)
assert a[2]["subject"]!=b[2]["subject"] and a[2]["serviceDid"]==b[2]["serviceDid"]
if args.research:
    api = "/api/research"
    client()[0](geo, api, 401)

    def save(kind, text, **fields):
        return a[0](geo, api, 201, dict(kind=kind, text=text, **fields))[-1]["key"]

    def read(key):
        return a[0](geo, f"{api}/{key['id']}/{key['version']}")

    plan = "Учебный план сквера «Липы». Длина аллеи 120 м, скамьи через каждые 30 м, включая оба конца."
    data = save("data", plan)
    problem = save("problem", "Сколько скамей предусмотрено вдоль аллеи?")
    context = save("context", "Сквер «Липы» · исходный план благоустройства", links=[data])
    question = dict(problem=problem, context=context)
    result = save("run", "120 / 30 + 1 = 5. Отметки 0, 30, 60, 90 и 120 м.",
                  question=question, method="Ручной подсчёт", methodVersion="1")
    save("data", plan.replace("120", "150"), previous=data)
    claim = save("claim", "По исходному плану сквера «Липы» потребуется пять скамей.", links=[result])
    assert read(claim)["links"] == [result]
    assert read(read(result)["producedBy"])["execution"]["inputs"] == [data]
    assert read(data)["text"] == plan
    page = f"/workspace?id={result['id']}&version=1"
    html = a[0](geo, page)
    assert b"120 / 30" in html and claim["id"].encode() in html
    assert result["id"].encode() not in b[0](geo, page)
    assert result["id"].encode() not in b[0](geo, "/workspace/search")
    b[0](geo, f"{api}/{result['id']}/1", 404)
    b[0](geo, api, 422, dict(kind="claim", text="Forbidden", links=[result]))
    print("Research OK")
for send,jar,me in (a,b):
    assert send(geo,"/api/auth/me")==me
    previous=jar[geo].copy()
    send(geo,"/api/auth/logout",204,{})
    jar[geo]=previous
    send(geo,"/api/auth/me",401)
    send(geo,"/workspace",302)
print("Sessions OK, service",hashlib.sha256(a[2]["serviceDid"].encode()).hexdigest()[:16])

# Validate the actual JSON console sink without printing raw lines.
logs = subprocess.check_output(["docker", "compose", "logs", "--no-color", "--no-log-prefix", "geocontext"], encoding="utf-8")
for secret in ("log-canary-do-not-record", "did:cybercore:", "__Host-", "#a=", "cc_agent_session",
               (args.secrets / "agent1.txt").read_text().strip(), (args.secrets / "agent2.txt").read_text().strip()):
    assert secret not in logs, "Sensitive value in application logs"
events = [json.loads(line) for line in logs.splitlines() if line.strip()]
assert {1000, 1002, 1101, 1102, 1401, 1402, 1403, 1404, 1405, 1406} <= {e["EventId"] for e in events}
assert all(e["State"]["CorrelationId"] and e["State"]["Version"] and e["Timestamp"] for e in events)
print("Journal OK")
