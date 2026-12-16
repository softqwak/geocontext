"""Run from the project root after start.ps1. Python 3 standard library."""
import base64
import hashlib
import http.client
import json
import ssl
import socket
from pathlib import Path
from urllib.parse import urlsplit, parse_qs

tls = ssl.create_default_context(cafile=".local/root.crt")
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
    send(geo,"/api/auth/me",401)
    send(geo,"/auth/login")
    send(host,"/login")
    agent="https://"+host
    url=urlsplit(send(geo,"/auth/start",data={"agent":agent})["url"])
    assert url.hostname==host
    path=url.path+"?"+url.query
    assert send(host,path,302).path=="/login"
    did=send(host,"/api/agents")["items"][0]["did"]
    send(host,"/api/auth/login",data={"did":did,"password":Path(f".local/agent{n}.txt").read_text().strip()})
    result=send(host,path,302)
    assert result.hostname==geo and result.fragment.startswith("a=")
    send(geo,result.path+"?"+result.query)
    proof=json.loads(base64.urlsafe_b64decode(result.fragment[2:]+"==="))
    exchange="/api/geocontext/viewer/session"
    state=parse_qs(result.query)["state"][0]
    data={"state":state,"assertion":proof}
    send(geo,exchange,403,data,"https://other.localhost")
    send(geo,exchange,401,dict(data,state="0"*64))
    send(geo,exchange,204,data)
    retry=urlsplit(send(geo,"/auth/start",data={"agent":agent})["url"])
    callback=urlsplit(parse_qs(retry.query)["url"][0])
    send(geo,exchange,401,dict(data,state=parse_qs(callback.query)["state"][0]))
    send(geo,"/workspace")
    me=send(geo,"/api/auth/me")
    assert me["subject"]==did
    print(host,"OK",hashlib.sha256(did.encode()).hexdigest()[:16])
    return send,cookies,me


a,b=login(1),login(2)
assert a[2]["subject"]!=b[2]["subject"] and a[2]["serviceDid"]==b[2]["serviceDid"]
for send,jar,me in (a,b):
    assert send(geo,"/api/auth/me")==me
    previous=jar[geo].copy()
    send(geo,"/api/auth/logout",204,{})
    jar[geo]=previous
    send(geo,"/api/auth/me",401)
    send(geo,"/workspace",302)
print("Sessions OK, service",hashlib.sha256(a[2]["serviceDid"].encode()).hexdigest()[:16])
