using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace VccMcp.Editor
{
    internal static class McpServer
    {
        internal const string Package = "io.github.mcase28.vcc-mcp";
        const int MaxBody = 512 * 1024;
        const string SessionHeader = "Mcp-Session-Id";
        static readonly string[] Protocols = { "2025-11-25", "2025-06-18", "2025-03-26" };
        static readonly string Pref = "VccMcp." + Hash128.Compute(Application.dataPath) + ".";
        static readonly ConcurrentQueue<(bool status, Action dispatch)> Queue = new ConcurrentQueue<(bool, Action)>();
        internal static bool Reloading { get; private set; }
        static readonly Dictionary<string, Client> Clients = new Dictionary<string, Client>();
        static readonly List<Action> Pending = new List<Action>();
        static volatile HttpListener listener;
        static int active;
        static string secret;
        internal static string MaskKey(string text) =>
            string.IsNullOrEmpty(secret) ? text : text.Replace(secret, "[redacted]");

        [JsonObject(MemberSerialization.Fields)]
        internal sealed class Client
        {
            internal string Name, Last;
            internal int Calls;
            internal DateTime Seen;
        }

        internal static IEnumerable<Client> Sessions => Clients.Values.Where(c => c.Seen > DateTime.UtcNow.AddMinutes(-30));
        // Calls run synchronously on the editor thread. Expose identity, never the HTTP session key.
        internal static Client CallingClient { get; private set; }
        internal static string Error { get; private set; }
        internal static bool Running => listener?.IsListening == true;
        internal static int Port
        {
            get => EditorPrefs.GetInt(Pref + "port", 18100 + Convert.ToInt32(Pref.Substring(7, 4), 16) % 900);
            set => EditorPrefs.SetInt(Pref + "port", Mathf.Clamp(value, 1024, 65535));
        }
        internal static string Endpoint => $"http://127.0.0.1:{Port}/mcp/{secret}";

        internal static ProjectTools Tools { get; private set; }

        internal static void Initialize(ProjectTools tools)
        {
            if (Tools != null) throw new InvalidOperationException("Only one SDK can register VCC-MCP.");
            Tools = tools;
            secret = EditorPrefs.GetString(Pref + "key", "");
            if (secret.Length == 0) GenerateKey();
            EditorApplication.update += Pump;
            AssemblyReloadEvents.beforeAssemblyReload += () =>
            {
                if (!Running) return;
                Reloading = true;
                // Only service read-only status polls. Never run queued edits during teardown.
                while (Queue.TryDequeue(out var request))
                    if (request.status) request.dispatch();
                SessionState.SetString(Pref + "clients", JsonConvert.SerializeObject(Clients));
                Stop();
            };
            EditorApplication.quitting += Stop;
            if (!Application.isBatchMode)
            {
                EditorApplication.delayCall += PackageUpdates.OnEditorReady;
                // Rebind as soon as the new domain loads. Pump still runs on editor updates.
                if (SessionState.GetString(Pref + "clients", "").Length != 0) StartForSession();
                if (!Running) EditorApplication.delayCall += StartForSession;
            }
        }

        internal static void StartForSession()
        {
            // Keep manual stops across domain reloads, but start on every new editor session.
            string saved = SessionState.GetString(Pref + "clients", "");
            SessionState.EraseString(Pref + "clients");
            if (saved.Length != 0)
                foreach (var pair in JsonConvert.DeserializeObject<Dictionary<string, Client>>(saved))
                    Clients[pair.Key] = pair.Value;
            if (SessionState.GetBool(Pref + "running", true)) Start();
        }

        internal static void Rotate()
        {
            Disconnect();
            GenerateKey();
        }

        static void GenerateKey()
        {
            secret = Guid.NewGuid().ToString("N");
            EditorPrefs.SetString(Pref + "key", secret);
        }

        internal static void Start()
        {
            if (Running) return;
            try
            {
                Error = null;
                var http = new HttpListener();
                listener = http;
                http.Prefixes.Add($"http://127.0.0.1:{Port}/");
                http.Start();
                string endpoint = Endpoint;
                new Thread(() => Accept(http, endpoint)) { IsBackground = true, Name = "VCC-MCP" }.Start();
                SessionState.SetBool(Pref + "running", true);
            }
            catch (Exception e)
            {
                Stop();
                Error = e.Message;
            }
        }

        static void Stop()
        {
            foreach (var finish in Pending.ToArray()) finish();
            Pending.Clear();
            var old = listener;
            listener = null;
            old?.Close();
            Clients.Clear();
            while (Queue.TryDequeue(out _)) { }
        }

        internal static void Disconnect()
        {
            SessionState.SetBool(Pref + "running", false);
            SessionState.EraseString(Pref + "clients");
            Stop();
        }

        static void Accept(HttpListener http, string endpoint)
        {
            while (true)
            {
                try
                {
                    if (!http.IsListening) break;
                    var ctx = http.GetContext();
                    if (Interlocked.Increment(ref active) > 16)
                    {
                        Interlocked.Decrement(ref active);
                        Reply(ctx, 503);
                        continue;
                    }
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        try { Receive(http, ctx, endpoint); }
                        catch (Exception) { Reply(ctx, 400); }
                        finally { Interlocked.Decrement(ref active); }
                    });
                }
                catch (Exception) { break; } // Listener closes during domain reload.
            }
        }

        static void Receive(HttpListener http, HttpListenerContext ctx, string endpoint)
        {
            var req = ctx.Request;
            var expected = new Uri(endpoint);
            if (!IPAddress.IsLoopback(req.RemoteEndPoint.Address) || req.Headers["Origin"] != null ||
                req.Headers["Host"] != expected.Authority)
            {
                Reply(ctx, 403);
                return;
            }
            if (req.RawUrl != expected.AbsolutePath) { Reply(ctx, 404); return; }
            if (req.HttpMethod != "POST" && req.HttpMethod != "DELETE")
            {
                ctx.Response.Headers["Allow"] = "POST, DELETE";
                Reply(ctx, 405);
                return;
            }
            JObject body = null;
            if (req.HttpMethod == "POST")
            {
                if (!string.Equals(req.ContentType?.Split(';')[0].Trim(), "application/json", StringComparison.OrdinalIgnoreCase))
                { Reply(ctx, 415); return; }
                if (req.ContentLength64 > MaxBody) { Reply(ctx, 413); return; }
                using var bytes = new MemoryStream();
                var buf = new byte[8192];
                int n;
                while ((n = req.InputStream.Read(buf, 0, buf.Length)) > 0)
                {
                    if (bytes.Length + n > MaxBody) { Reply(ctx, 413); return; }
                    bytes.Write(buf, 0, n);
                }
                try
                {
                    body = JsonConvert.DeserializeObject<JObject>(Encoding.UTF8.GetString(bytes.ToArray()),
                        new JsonSerializerSettings { MaxDepth = 32, DateParseHandling = DateParseHandling.None });
                    if (body == null) throw new JsonException();
                }
                catch (JsonException) { Reply(ctx, 400, Failure(null, -32700, "Invalid JSON")); return; }
            }

            if (Queue.Count >= 32) { Reply(ctx, 503); return; }
            var until = DateTime.UtcNow.AddSeconds(20);
            bool status = (string)body?["method"] == "tools/call" &&
                          (string)(body?["params"] as JObject)?["name"] == Tools.StatusTool;
            Queue.Enqueue((status, () =>
            {
                if (http != listener || DateTime.UtcNow > until) { Reply(ctx, 503); return; }
                try { Dispatch(ctx, body); }
                catch (Exception e) { Reply(ctx, 200, Failure(body?["id"], -32602, e.Message)); }
            }));
        }

        static void Pump()
        {
            for (int i = 0; i < 4 && Queue.TryDequeue(out var work); i++) work.dispatch();
        }

        // Do not block the editor loop: Unity needs it to finish compiling or change modes.
        static void WaitForJob(Action reply)
        {
            if (Reloading || Pending.Count >= 16) { reply(); return; }
            var deadline = EditorApplication.timeSinceStartup + 5;
            string id = Tools.BusyJob;
            void Complete()
            {
                EditorApplication.update -= Tick;
                Pending.Remove(Complete);
                reply();
            }
            void Tick()
            {
                if (Tools.BusyJob != id || EditorApplication.timeSinceStartup >= deadline)
                    Complete();
            }
            Pending.Add(Complete);
            EditorApplication.update += Tick;
        }

        static object Failure(JToken id, int code, string message) =>
            new { jsonrpc = "2.0", id, error = new { code, message } };

        static void Dispatch(HttpListenerContext ctx, JObject msg)
        {
            string key = ctx.Request.Headers[SessionHeader] ?? "";
            if (msg == null) { Reply(ctx, Clients.Remove(key) ? 200 : 404); return; }
            var id = msg["id"];
            string method = (string)msg["method"];
            var args = msg["params"] as JObject ?? new JObject();
            if ((string)msg["jsonrpc"] != "2.0" || string.IsNullOrEmpty(method))
            { Reply(ctx, 400, Failure(id, -32600, "Invalid request")); return; }

            void Result(object result) => Reply(ctx, 200, new { jsonrpc = "2.0", id, result });
            if (method == "initialize")
            {
                foreach (var expired in Clients.Where(c => c.Value.Seen <= DateTime.UtcNow.AddMinutes(-30)).ToArray())
                    Clients.Remove(expired.Key);
                if (Clients.Count >= 64) { Reply(ctx, 503); return; }
                string requested = (string)args["protocolVersion"];
                string name = (string)args["clientInfo"]?["name"] ?? "MCP client";
                key = Guid.NewGuid().ToString("N");
                Clients.Add(key, new Client { Name = name.Substring(0, Math.Min(64, name.Length)), Seen = DateTime.UtcNow, Last = method });
                ctx.Response.Headers[SessionHeader] = key;
                Result(new {
                    protocolVersion = Protocols.Contains(requested) ? requested : Protocols[0],
                    capabilities = new { tools = new { }, resources = new { } },
                    serverInfo = new { name = "VCC-MCP", version = PackageUpdates.Installed },
                    instructions = Tools.Guide
                });
                return;
            }

            if (!Clients.TryGetValue(key, out Client client) || client.Seen <= DateTime.UtcNow.AddMinutes(-30))
            { Reply(ctx, 404); return; }
            string protocol = ctx.Request.Headers["MCP-Protocol-Version"];
            if (protocol != null && !Protocols.Contains(protocol)) { Reply(ctx, 400); return; }
            client.Seen = DateTime.UtcNow;
            client.Last = method;
            if (id == null) { Reply(ctx, 202); return; }
            switch (method)
            {
                case "ping": Result(new { }); break;
                case "tools/list": Result(new { tools = Tools.Catalog }); break;
                case "tools/call":
                    string tool = (string)args["name"];
                    client.Calls++;
                    client.Last = tool;
                    var arguments = args["arguments"] as JObject ?? new JObject();
                    void CallTool()
                    {
                        var previous = CallingClient;
                        try
                        {
                            CallingClient = client;
                            var output = Tools.Call(tool, arguments);
                            if (output is ViewCapture image) Result(new { content = image.Content });
                            else Result(new { content = new[] { new { type = "text", text = JsonConvert.SerializeObject(output) } } });
                        }
                        catch (Exception e)
                        {
                            Result(new { isError = true, content = new[] { new { type = "text", text = EditorLogs.Redact(e.Message) } } });
                        }
                        finally { CallingClient = previous; }
                    }
                    if (tool == Tools.StatusTool && Tools.BusyJob != null && arguments["waitFor"]?.Type == JTokenType.String &&
                        (string)arguments["waitFor"] == Tools.BusyJob) WaitForJob(CallTool);
                    else CallTool();
                    break;
                case "resources/list":
                    Result(new { resources = new[] { new { uri = Tools.Uri, name = Tools.Title, mimeType = "text/plain" } } });
                    break;
                case "resources/templates/list": Result(new { resourceTemplates = new object[0] }); break;
                case "resources/read":
                    if ((string)args["uri"] != Tools.Uri) throw new ArgumentException("Unknown resource");
                    Result(new { contents = new[] { new { uri = Tools.Uri, mimeType = "text/plain", text = Tools.Guide } } });
                    break;
                default: Reply(ctx, 200, Failure(id, -32601, "Unknown method")); break;
            }
        }

        static void Reply(HttpListenerContext ctx, int status, object result = null)
        {
            try
            {
                byte[] data = result == null ? Array.Empty<byte>() : Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(result));
                var res = ctx.Response;
                res.StatusCode = status;
                res.ContentType = "application/json";
                res.ContentLength64 = data.Length;
                res.KeepAlive = false;
                // Complete pending polls before Stop closes the listener and unloads the domain.
                res.Close(data, Reloading);
            }
            catch (Exception) { /* The client may already have disconnected. */ }
        }
    }
}
