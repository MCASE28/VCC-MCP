using System;
using Newtonsoft.Json;
using UdonSharp;
using UdonSharp.Compiler;
using UnityEditor;
using UnityEditor.Compilation;
using VRC.SDK3.ClientSim;

namespace VccMcp.Editor
{
    // A reload destroys the HTTP listener and all managed continuations. Keep the intent
    // and phase in SessionState so that the new domain can finish the same operation.
    [InitializeOnLoad]
    internal static class EditorJobs
    {
        const string Key = "VccMcp.EditorJob";
        internal sealed class Job
        {
            public string id, tool, scope, status, phase, error;
            public int after, compilerErrors;
            public double started;
            public bool reloaded;
        }

        internal static Job Current { get; private set; }
        internal static bool Busy => Current?.status == "running";
        static double settledAt;

        static EditorJobs()
        {
            string data = SessionState.GetString(Key, "");
            if (data.Length > 0) Current = JsonConvert.DeserializeObject<Job>(data);
            if (Busy)
            {
                Current.reloaded = true;
                Save();
            }
            EditorApplication.update += Tick;
            CompilationPipeline.compilationStarted += _ =>
            {
                if (Importing) Phase("csharp");
            };
            CompilationPipeline.assemblyCompilationFinished += (_, messages) =>
            {
                if (!Importing) return;
                foreach (var message in messages)
                    if (message.type == CompilerMessageType.Error) Current.compilerErrors++;
            };
            CompilationPipeline.compilationFinished += _ =>
            {
                if (Importing) Phase("reload");
            };
        }

        static bool Importing => Busy && (Current.phase == "refresh" || Current.phase == "csharp");
        static void Save() => SessionState.SetString(Key, JsonConvert.SerializeObject(Current));
        static void Phase(string phase)
        {
            Current.phase = phase;
            settledAt = EditorApplication.timeSinceStartup + .5;
            Save();
        }

        static void Finish(string error = null)
        {
            Current.status = error == null ? "succeeded" : "failed";
            Current.error = error == null ? null : EditorLogs.Redact(error);
            Save();
        }

        internal static Job Start(string tool, string scope)
        {
            if (Busy) throw new InvalidOperationException("Another editor job is running. Check world_status.");
            Current = new Job {
                id = Guid.NewGuid().ToString("N"), tool = tool, status = "running", phase = "queued",
                scope = scope ?? (tool == "world_compile" ? "all" : null),
                started = EditorApplication.timeSinceStartup, after = EditorLogs.Sequence
            };
            Save();
            return Current;
        }

        internal static object PlayStatus() => new {
            playing = EditorApplication.isPlaying,
            paused = EditorApplication.isPaused,
            changing = EditorApplication.isPlaying != EditorApplication.isPlayingOrWillChangePlaymode,
            clientSimEnabled = ClientSimSettings.Instance.enableClientSim,
            clientSimActive = EditorApplication.isPlaying && ClientSimMain.HasInstance()
        };

        internal static object Play(string action)
        {
            if (action == "status") return PlayStatus();
            if (action == "stop")
            {
                if (!EditorApplication.isPlaying && !EditorApplication.isPlayingOrWillChangePlaymode)
                    throw new InvalidOperationException("The editor is not playing.");
            }
            else
            {
                if (!ClientSimSettings.Instance.enableClientSim)
                    throw new InvalidOperationException("Enable ClientSim in Unity before starting.");
                if (EditorUtility.scriptCompilationFailed || UdonSharpProgramAsset.AnyUdonSharpScriptHasError())
                    throw new InvalidOperationException("Fix compiler errors before starting. Check world_console.");
            }
            return Start("world_play", action);
        }

        static void Tick()
        {
            if (!Busy) return;
            try
            {
                if (EditorApplication.timeSinceStartup - Current.started > 180)
                {
                    Finish("Timed out during " + Current.phase + ". Check world_status and world_console.");
                    return;
                }
                if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
                if (Current.tool == "world_play") { TickPlay(); return; }
                if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isPlaying)
                {
                    Finish("The editor left Edit Mode.");
                    return;
                }
                switch (Current.phase)
                {
                    case "queued":
                        if (Current.scope == "udonsharp") { Phase("udonsharp"); return; }
                        Phase("refresh");
                        AssetDatabase.Refresh();
                        return;
                    case "csharp":
                        // The compilation request starts on a later editor update.
                        return;
                    case "refresh":
                    case "reload":
                        if (EditorApplication.timeSinceStartup < settledAt) return;
                        // Refresh may already have requested compilation. Give Unity time to
                        // update its source list before requesting an otherwise idle compile.
                        if (Current.tool == "world_compile" && Current.phase == "refresh")
                        {
                            Phase("csharp");
                            CompilationPipeline.RequestScriptCompilation();
                            return;
                        }
                        if (EditorUtility.scriptCompilationFailed || Current.compilerErrors != 0)
                        {
                            Finish("C# compilation failed. Check world_console with level=error.");
                            return;
                        }
                        if (Current.scope == "all") Phase("udonsharp");
                        else Finish();
                        return;
                    case "udonsharp":
                        if (EditorUtility.scriptCompilationFailed)
                        {
                            Finish("Fix C# compiler errors before compiling UdonSharp.");
                            return;
                        }
                        UdonSharpCompilerV1.CompileSync();
                        Finish(UdonSharpProgramAsset.AnyUdonSharpScriptHasError()
                            ? "UdonSharp compilation failed. Check world_console with level=error." : null);
                        return;
                }
            }
            catch (Exception e) { Finish(e.Message); }
        }

        static void TickPlay()
        {
            if (Current.phase == "queued")
            {
                if (Current.scope == "start")
                {
                    Phase("enteringPlay");
                    EditorApplication.EnterPlaymode();
                }
                else
                {
                    Phase("exitingPlay");
                    EditorApplication.ExitPlaymode();
                }
                return;
            }
            if (Current.scope == "stop")
            {
                if (!EditorApplication.isPlaying && !EditorApplication.isPlayingOrWillChangePlaymode) Finish();
                return;
            }
            if (EditorApplication.isPlaying && ClientSimMain.HasInstance()) Finish();
            else if (!EditorApplication.isPlayingOrWillChangePlaymode && EditorApplication.timeSinceStartup > settledAt)
                Finish("ClientSim did not start. Check world_console.");
        }
    }
}
