"""Run only against tests/EditorSmoke.cs in the disposable test-project."""
import base64
import http.client
import json
from pathlib import Path
import struct
import time
import zlib
from urllib.parse import urlsplit

project = Path("test-project")
library = project / "Library"
ready = library / "editor-ready.txt"
url = urlsplit(ready.read_text())
assert url.hostname == "127.0.0.1" and url.scheme == "http"
headers = {"Content-Type": "application/json", "MCP-Protocol-Version": "2025-11-25"}


def rpc(method, **params):
    body = json.dumps(dict(jsonrpc="2.0", id=1, method=method, params=params))
    deadline = time.monotonic() + 60
    backoff = 1
    while True:
        connection = http.client.HTTPConnection(url.hostname, url.port, timeout=40)
        try:
            connection.request("POST", url.path, body, headers)
            response = connection.getresponse()
            if response.status == 503:
                raise ConnectionError()
            assert response.status == 200, (method, response.status)
            if method == "initialize":
                headers["Mcp-Session-Id"] = response.getheader("Mcp-Session-Id")
            result = json.loads(response.read())
            assert "result" in result, method
            return result["result"]
        except (ConnectionError, TimeoutError, http.client.IncompleteRead):
            if params.get("name") != "world_status" or time.monotonic() > deadline:
                raise
            print("Retrying status after transport interruption", backoff)
            time.sleep(backoff)
            backoff = min(8, backoff * 2)
        finally:
            connection.close()


def call(name, error=False, **arguments):
    result = rpc("tools/call", name=name, arguments=arguments)
    raw = result["content"][0]["text"]
    assert bool(result.get("isError")) == error, (name, raw[:160])
    if error:
        return
    data = json.loads(raw)
    if name == "world_screenshot":
        image = result["content"][1]
        assert image["type"] == "image" and image["mimeType"] == "image/png"
        png = base64.b64decode(image["data"], validate=True)
        assert png[:8] == b"\x89PNG\r\n\x1a\n"
        size = struct.unpack(">II", png[16:24])
        assert size == (data["width"], data["height"]) and max(size) <= arguments["maxSize"]
        chunks, pos = [], 8
        while pos < len(png):
            length = int.from_bytes(png[pos:pos+4], "big")
            if png[pos+4:pos+8] == b"IDAT":
                chunks.append(png[pos+8:pos+8+length])
            pos += 12 + length
        # The fixture contains contrasting objects. A black RGB image has only
        # zero sample bytes and row filters (0..4) after PNG decompression.
        assert max(zlib.decompress(b"".join(chunks))) > 4, "Blank capture"
        (library / (arguments["view"] + ".png")).write_bytes(png)
        print("PNG", arguments["view"], size, data["source"])
    return data


def wait(name, fail=False, **arguments):
    job = call(name, **arguments)
    assert job["status"] == "running"
    end = time.monotonic() + 200
    last = None
    if name == "world_compile" and arguments.get("scope") != "udonsharp":
        assert job["retryAfterMs"] == 15000
        time.sleep(job["retryAfterMs"] / 1000)
    else:
        assert not job.get("retryAfterMs")
    while time.monotonic() < end:
        state = call("world_status", waitFor=job["id"])
        current = state["job"]
        assert current["id"] == job["id"]
        delay = state["retryAfterMs"]
        assert delay in (0, 12000)
        if delay:
            assert current["status"] == "running" and not state["canEdit"]
        stage = current["phase"], current["status"]
        if stage != last:
            print(name, arguments, *stage, "reload", current["reloaded"])
            last = stage
        if current["status"] != "running":
            assert current["status"] == ("failed" if fail else "succeeded"), current["error"]
            return state
        time.sleep(delay / 1000 if delay else .25)
    raise TimeoutError(name)


def main():
    init = rpc("initialize", protocolVersion="2025-11-25", clientInfo=dict(name="editor-smoke", version="1"))
    print("Connected", init["serverInfo"]["version"])
    guide = rpc("resources/read", uri="vcc-mcp://world/guide")["contents"][0]["text"]
    assert guide == init["instructions"]
    for term in ("retryAfterMs", "without their own lights", "PlayerLocal", "MirrorReflection", "Build & Test"):
        assert term in guide
    tools = {t["name"]: t for t in rpc("tools/list")["tools"]}
    assert len(tools) == 18
    assert "retryAfterMs" in tools["world_compile"]["description"]
    assert "retryAfterMs" in tools["world_status"]["description"]
    assert "without self-lighting" in tools["world_light"]["description"]
    state = call("world_status")
    assert state["project"] == "test-project" and state["canEdit"] and state["retryAfterMs"] == 0
    messages = call("world_console", level="warning", query="VccTest.Marker", limit=1, stackTrace=True)
    assert messages["items"] and not any(s in str(messages) for s in ("NEVERRETURN", "example.invalid"))
    call("world_console", limit=0, error=True)
    call("world_status", waitFor="unknown", error=True)
    call("world_play", action="toggle", error=True)
    call("world_play", action="stop", error=True)
    call("world_screenshot", view="game", maxSize=9999, error=True)
    call("world_screenshot", view="scene", maxSize=480)
    call("world_screenshot", view="game", maxSize=480)
    assert call("world_status")["dirty"] == state["dirty"]
    probe = project / "Assets/VccSmokeRefreshProbe.txt"
    assert not probe.exists()
    probe.write_text("refresh", encoding="utf-8")
    refreshed = wait("world_refresh")
    assert call("world_console", after=refreshed["job"]["after"], query="VccTest.Imported")["items"]
    wait("world_compile", scope="csharp")
    wait("world_compile", scope="udonsharp")
    path = project / "Assets/VccSmokeCompilerProbe.cs"
    assert not path.exists()
    path.write_text("#error VccSmokeBroken\n", encoding="utf-8")
    failed = wait("world_compile", fail=True)
    assert failed["csharpFailed"] and failed["job"]["compilerErrors"]
    found = call("world_console", level="error", after=failed["job"]["after"], query="VccSmokeBroken")
    assert found["items"], "Missing compiler diagnostic"
    call("world_play", action="start", error=True)
    path.write_text("public class VccSmokeCompilerProbe { }\n", encoding="utf-8")
    fixed = wait("world_compile")
    assert not fixed["csharpFailed"] and fixed["job"]["reloaded"]
    active = wait("world_play", action="start")
    assert active["play"]["clientSimActive"] and not active["canEdit"]
    assert call("world_play", action="status")["playing"]
    call("world_place", shape="cube", error=True)
    call("world_refresh", error=True)
    call("world_compile", error=True)
    call("world_save", error=True)
    call("world_console", limit=5)
    call("world_screenshot", view="game", maxSize=720)
    stopped = wait("world_play", action="stop")
    assert stopped["canEdit"] and not stopped["play"]["playing"]
    assert call("world_validate")["issueCount"] == 0
    print("Editor lifecycle PASS")


if __name__ == "__main__":
    try:
        main()
    finally:
        (library / "editor-done.txt").touch()
