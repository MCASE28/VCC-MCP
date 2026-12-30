"""Run against tests/WorldSmoke.cs in an isolated, empty test-project only."""
import asyncio
import json
from pathlib import Path
import uuid
import urllib.error
import urllib.request

from mcp import ClientSession
from mcp.client.streamable_http import streamable_http_client

library = Path("test-project/Library")
url = (library / "endpoint.txt").read_text()
assert url.startswith("http://127.0.0.1:")


def rejected(target, status, **headers):
    try:
        urllib.request.urlopen(urllib.request.Request(target, data=b"{}", headers=headers), timeout=8)
    except urllib.error.HTTPError as error:
        assert error.code == status, error.code
    else:
        raise AssertionError("Unexpected HTTP success")


async def main():
    rejected(url, 403, Origin="https://example.org")
    rejected(url + "x", 404)
    rejected(url, 415)
    async with streamable_http_client(url) as streams:
        async with ClientSession(*streams[:2], read_timeout_seconds=25) as session:
            init = await session.initialize()
            print("Connected", init.protocol_version)
            tools = await session.list_tools()
            print(len(tools.tools), "tools")
            assert {tool.name for tool in tools.tools} == {
                "world_status", "world_setup", "world_find", "world_inspect", "world_assets",
                "world_place", "world_transform", "world_light", "world_interaction", "world_udon",
                "world_batch", "world_validate", "world_save",
                "world_refresh", "world_compile", "world_console", "world_play", "world_screenshot",
            }
            assert len((await session.list_resources()).resources) == 1
            guide = await session.read_resource("vcc-mcp://world/guide")
            assert guide.contents[0].text == init.instructions
            assert all(s in init.instructions for s in ("com.vrchat.worlds", "world_*", "world_status", "stop before editing"))
            assert "2davatar_" not in init.instructions
            wrong = await session.call_tool("2davatar_status", {})
            assert wrong.is_error and "world_status" in wrong.content[0].text

            async def call(tool, error=False, **kwargs):
                result = await session.call_tool(tool, kwargs)
                text = result.content[0].text
                print(tool, text[:160])
                assert result.is_error == error, text
                return None if error else json.loads(text)

            initial = await call("world_status")
            assert initial["package"]["installed"] == init.server_info.version
            assert not initial["canEdit"]
            assert initial["target"] == dict(projectType="world", sdkPackage="com.vrchat.worlds",
                                              toolPrefix="world_", statusTool="world_status")
            await call("world_place", shape="cube", error=True)
            await call("world_setup")
            await call("world_setup", error=True)
            assert (await call("world_status"))["canEdit"]
            await call("world_place", assetPath="../outside.prefab", error=True)
            await call("world_batch", commands=[
                dict(name="world_place", arguments=dict(name="Rollback", shape="cube")),
                dict(name="world_place", arguments=dict(shape="bad"))
            ], error=True)
            assert not (await call("world_find", query="Rollback"))["items"]
            root = await call("world_place", shape="empty", name="Room")
            lamp, _ = await call("world_batch", commands=[
                dict(name="world_place", arguments=dict(name="Lamp", shape="sphere", parent=root["id"])),
                dict(name="world_light", arguments=dict(name="Bulb", intensity=0.7))
            ])
            await call("world_transform", id=lamp["id"], position=[0, 3, 0])
            assert (await call("world_inspect", id=lamp["id"]))["position"] == [0, 3, 0]
            await call("world_interaction", action="toggle", target=lamp["id"], label="조명", position=[1, 1, 1])
            await call("world_interaction", action="show", trigger=True, restoreOnExit=True, size=[2, 2, 4], target=lamp["id"])
            await call("world_interaction", action="seat", position=[2, 0.45, 1])
            assert len((await call("world_find", component="WorldAction"))["items"]) == 3
            await call("world_udon", id=lamp["id"], className="UnityEngine.Transform", error=True)
            await call("world_udon", id=(await call("world_place", shape="empty", name="Follow"))["id"], className="UdonSharp.Examples.Utilities.BoneFollower")
            assets = await call("world_assets", query="VRCMirror.prefab")
            await call("world_place", assetPath=assets["items"][0], name="TestMirror", position=[0, 1, 3])
            suffix = uuid.uuid4().hex[:8]
            check = await call("world_validate")
            assert check["stations"] == 1 and check["issueCount"] == 0, check
            await call("world_save", scenePath="Assets/../invalid.unity", error=True)
            scene = (await call("world_save", scenePath=f"Assets/Test{suffix}.unity"))["saved"]
    (library / "verify.txt").write_text(scene)


asyncio.run(main())
