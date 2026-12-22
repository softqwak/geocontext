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
parser.add_argument("--ca", type=Path, default=Path(".local/root.crt"))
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
    assert b"<html" in send(geo, "/").lower()
    assert b"<html" in send(geo, "/workspace").lower()
    send(geo,"/api/auth/me",401)
    send(geo,"/api/auth/history",401)
    send(geo,"/api/v2/research",401)
    send(geo,"/auth/start",422,{"agent":"log-canary-do-not-record"})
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
    demo = send(geo, "/api/v2/research")
    assert demo["items"], "Синтетический набор API v2 не создан"
    assert {"research"} <= {row["type"] for row in demo["items"]}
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
    api = "/api/v2"
    client()[0](geo, api + "/research", 401)
    listing = a[0](geo, api + "/research")
    own = [row for row in listing["items"] if row["homeDid"] == a[2]["subject"]]
    assert own, "Нет собственного синтетического исследования"
    research = own[0]
    history = a[0](geo, f"{api}/research/{research['key']['id']}/runs")
    assert history["items"] and history["items"][-1]["report"]
    report_ref = history["items"][-1]["report"]
    report = a[0](geo, f"{api}/reports/{report_ref['id']}/{report_ref['version']}")
    assert report["report"]["signatures"][0]["verified"]
    assert report["summary"]["questionCount"] >= 1
    b[0](geo, f"{api}/reports/{report_ref['id']}/{report_ref['version']}", 404)
    statements = a[0](geo, api + "/statements?scope=accessible&limit=100")
    own_statement = next(row for row in statements["items"] if row["homeDid"] == a[2]["subject"])
    assert own_statement["type"] == "statement"
    assert own_statement["content"]["results"] and len(own_statement["content"]["results"]) >= 2
    assert own_statement["signatures"][0]["verified"]
    statement = a[0](geo, f"{api}/statements/{own_statement['key']['id']}/{own_statement['key']['version']}")
    assert statement["content"]["title"] == own_statement["content"]["title"]
    print("Service foundations OK")
for send,jar,me in (a,b):
    assert send(geo,"/api/auth/me")==me
    previous=jar[geo].copy()
    send(geo,"/api/auth/logout",204,{})
    jar[geo]=previous
    send(geo,"/api/auth/me",401)
    assert b"<html" in send(geo, "/workspace").lower()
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
