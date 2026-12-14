using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace VccMcp.Editor
{
    internal sealed class AgentConfig
    {
        const string Id = "vcc_mcp";
        const string Begin = "# VCC-MCP begin";
        const string End = "# VCC-MCP end";
        internal static readonly AgentConfig[] All = {
            new AgentConfig("Codex", ".codex/config.toml"),
            new AgentConfig("Claude Code", ".mcp.json"),
            new AgentConfig("Cursor", ".cursor/mcp.json"),
            new AgentConfig("VS Code / Copilot", ".vscode/mcp.json")
        };
        internal readonly string Name;
        internal readonly string Path;
        bool Toml => Path.EndsWith(".toml");
        string Key => Path.StartsWith(".vscode") ? "servers" : "mcpServers";
        JObject Entry
        {
            get
            {
                var obj = new JObject { ["url"] = McpServer.Endpoint };
                if (Name != "Cursor") obj["type"] = "http";
                return obj;
            }
        }
        internal string Snippet => Toml
            ? $"{Begin}\n[mcp_servers.{Id}]\nurl = \"{McpServer.Endpoint}\"\n{End}"
            : new JObject { [Key] = new JObject { [Id] = Entry } }.ToString();

        AgentConfig(string name, string path) { Name = name; Path = path; }

        internal string Merge(string input)
        {
            if (Toml)
            {
                var block = new Regex(@"(?ms)^# VCC-MCP begin\r?\n.*?^# VCC-MCP end(?=\r?$)");
                if (block.IsMatch(input))
                {
                    if (block.Matches(input).Count != 1 || !Regex.IsMatch(block.Match(input).Value,
                        @"\A# VCC-MCP begin\r?\n\[mcp_servers\.vcc_mcp\]\r?\nurl = ""http://127\.0\.0\.1:\d+/mcp/[a-f0-9]+""\r?\n# VCC-MCP end\z"))
                        throw new InvalidDataException("수동 편집된 VCC-MCP 설정을 확인하세요.");
                    return block.Replace(input, Snippet);
                }
                if (input.Contains(Id) || input.Contains(Begin) || input.Contains(End))
                    throw new InvalidDataException("이미 같은 이름의 설정이 있습니다. 복사 기능을 사용하세요.");
                return input + (input.Length == 0 ? "" : "\n\n") + Snippet + "\n";
            }

            var root = new JObject();
            if (!string.IsNullOrWhiteSpace(input))
            {
                using var reader = new JsonTextReader(new StringReader(input)) { DateParseHandling = DateParseHandling.None };
                while (reader.Read())
                    if (reader.TokenType == JsonToken.Comment) throw new InvalidDataException("주석이 있는 설정입니다. 복사 기능을 사용하세요.");
                using var parser = new JsonTextReader(new StringReader(input)) { DateParseHandling = DateParseHandling.None };
                root = JObject.Load(parser, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            }
            if (root[Key] == null) root[Key] = new JObject();
            if (!(root[Key] is JObject servers)) throw new InvalidDataException("서버 목록이 올바르지 않습니다.");
            if (servers[Id] != null && (!(servers[Id] is JObject existing) ||
                !Regex.IsMatch((string)existing["url"] ?? "", @"^http://127\.0\.0\.1:\d+/mcp/[a-f0-9]+$")))
                throw new InvalidDataException("이미 같은 이름의 서버가 있습니다.");
            if (servers[Id] is JObject current) current.Merge(Entry);
            else servers[Id] = Entry;
            return root.ToString(Formatting.Indented) + "\n";
        }

        internal void Install()
        {
            string dir = System.IO.Path.GetDirectoryName(Path);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
                if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0) throw new IOException("링크된 폴더는 수동으로 설정하세요.");
            }
            bool exists = File.Exists(Path);
            if (exists && (File.GetAttributes(Path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("링크된 파일은 수동으로 설정하세요.");
            string source = exists ? File.ReadAllText(Path) : "";
            string merged = Merge(source);
            if (merged == source) return;
            string tmp = Path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(tmp, merged, new UTF8Encoding(false));
                if (exists)
                {
                    Directory.CreateDirectory("Library/VCC-MCP");
                    string backup = $"Library/VCC-MCP/{Id}-{DateTime.UtcNow.Ticks}.bak";
                    File.Copy(Path, backup);
                    File.Replace(tmp, Path, null);
                }
                else File.Move(tmp, Path);
            }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }
    }
}
