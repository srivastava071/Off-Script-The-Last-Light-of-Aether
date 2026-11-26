using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using OffScript.Story;
using Unity.Profiling;
using UnityEngine;

namespace OffScript.Core
{
    /// <summary>
    /// Whole-story frame-rate log for the "done when" check (Phase 8): with -fpsLog &lt;path&gt; the game records every
    /// frame of a run — by place (where the camera's explorer is), by storm phase, and the render counters — and writes
    /// a report when the ending appears (then quits if -quitAtEnd). Off unless asked for.
    /// </summary>
    public class RunProfiler : MonoBehaviour
    {
        string _path;
        bool _quit, _written;
        readonly List<float> _all = new List<float>();
        readonly Dictionary<string, List<float>> _byPlace = new Dictionary<string, List<float>>();
        readonly Dictionary<string, List<float>> _byPhase = new Dictionary<string, List<float>>();
        ProfilerRecorder _batches, _setPass, _tris, _mainThread;
        long _maxBatches, _maxTris;
        double _sumBatches, _sumSetPass, _sumTris, _sumMain;
        int _samples;
        float _endAt = -1, _stopAfter = -1, _worst, _worstAt;
        int _worstFrame;
        // where the main thread's time goes (sampled every frame; markers that a release player doesn't expose read 0)
        static readonly (string cat, string name)[] Markers =
        {
            ("Scripts", "Update.ScriptRunBehaviourUpdate"), ("Scripts", "PreLateUpdate.ScriptRunBehaviourLateUpdate"),
            ("Animation", "PreLateUpdate.DirectorUpdateAnimationBegin"), ("Animation", "PreLateUpdate.DirectorUpdateAnimationEnd"),
            ("Physics", "FixedUpdate.PhysicsFixedUpdate"), ("AI", "PreUpdate.AIUpdatePostScript"),
            ("UI", "PostLateUpdate.PlayerUpdateCanvases"), ("UI", "PostLateUpdate.UpdateRectTransform"),
            ("Render", "PostLateUpdate.FinishFrameRendering"), ("Wait", "Gfx.WaitForPresentOnGfxThread"),
            ("Wait", "WaitForTargetFPS"), ("Audio", "PostLateUpdate.UpdateAudio"), ("Cinemachine", "PostLateUpdate.ScriptRunDelayedDynamicFrameRate"),
        };
        ProfilerRecorder[] _markers;
        double[] _markerSum;

        void Start()
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-fpsLog");
            if (i < 0 || i + 1 >= args.Length) { enabled = false; return; }
            _path = args[i + 1];
            _quit = System.Array.IndexOf(args, "-quitAtEnd") >= 0;
            _batches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
            _setPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            _tris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            _mainThread = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 15);
            _markers = new ProfilerRecorder[Markers.Length];
            _markerSum = new double[Markers.Length];
            for (int m = 0; m < Markers.Length; m++) _markers[m] = ProfilerRecorder.StartNew(new ProfilerCategory(Markers[m].cat == "Wait" ? "Render" : "Scripts"), Markers[m].name);
            int si = System.Array.IndexOf(args, "-profileSeconds");
            if (si >= 0 && si + 1 < args.Length) float.TryParse(args[si + 1], out _stopAfter);
            DontDestroyOnLoad(gameObject);
        }

        void OnDestroy()
        {
            _batches.Dispose(); _setPass.Dispose(); _tris.Dispose(); _mainThread.Dispose();
            if (_markers != null) foreach (var m in _markers) m.Dispose();
        }

        void Update()
        {
            var d = StoryDirector.Instance;
            if (d == null || !d.Started || GameSession.Paused) return;
            float dt = Time.unscaledDeltaTime;
            if (d.Ended || (_stopAfter > 0 && d.Now > _stopAfter))
            {
                if (_endAt < 0) _endAt = Time.unscaledTime;
                if (Time.unscaledTime - _endAt > 4f && !_written) Write(d);
                return;
            }
            _all.Add(dt);
            if (dt > _worst) { _worst = dt; _worstAt = d.Now; _worstFrame = _all.Count; }
            var party = OffScript.Brains.Party.Instance;
            string place = party != null && party.Active != null ? StoryDirector.PlaceAt(party.Active.transform.position) ?? "between places" : "?";
            if (party != null && party.Switching) place = "sky switch";
            Add(_byPlace, place, dt);
            var storm = OffScript.Environment.StormController.Instance;
            Add(_byPhase, storm != null ? storm.PhaseName : "?", dt);
            if (_batches.Valid) { _sumBatches += _batches.LastValue; _maxBatches = System.Math.Max(_maxBatches, _batches.LastValue); }
            if (_setPass.Valid) _sumSetPass += _setPass.LastValue;
            if (_tris.Valid) { _sumTris += _tris.LastValue; _maxTris = System.Math.Max(_maxTris, _tris.LastValue); }
            if (_mainThread.Valid) _sumMain += _mainThread.LastValue * 1e-6;
            for (int m = 0; m < _markers.Length; m++) if (_markers[m].Valid) _markerSum[m] += _markers[m].LastValue * 1e-6;
            _samples++;
        }

        static void Add(Dictionary<string, List<float>> map, string key, float dt)
        {
            if (!map.TryGetValue(key, out var l)) map[key] = l = new List<float>();
            l.Add(dt);
        }

        static (float avg, float low, float worst) Stats(List<float> f)
        {
            if (f.Count == 0) return (0, 0, 0);
            var s = f.OrderBy(x => x).ToList();
            return (s.Count / s.Sum(), 1f / s[Mathf.Clamp((int)(s.Count * 0.99f), 0, s.Count - 1)], s[s.Count - 1] * 1000);
        }

        void Write(StoryDirector d)
        {
            _written = true;
            var sb = new StringBuilder();
            sb.AppendLine("Off Script 3D — whole-story frame rate");
            sb.AppendLine($"{System.DateTime.Now:yyyy-MM-dd HH:mm} · {SystemInfo.graphicsDeviceName} · {Screen.width}x{Screen.height} · quality {QualityApplier.Current} · {GameSession.Mode} as {d.party.Active.Current.Name}");
            sb.AppendLine(d.Ended ? $"Ending: {d.EndingTitle} at {d.Now:0} s story time, {_all.Count} frames" : $"Stopped at {d.Now:0} s story time, {_all.Count} frames");
            sb.AppendLine();
            var o = Stats(_all);
            sb.AppendLine($"{"",-26} {"avg fps",8} {"1% low",8} {"worst ms",9} {"frames",8}");
            sb.AppendLine($"{"WHOLE STORY",-26} {o.avg,8:0.0} {o.low,8:0.0} {o.worst,9:0.0} {_all.Count,8}");
            sb.AppendLine();
            foreach (var kv in _byPlace.OrderByDescending(k => k.Value.Count))
            {
                var s = Stats(kv.Value);
                string name = kv.Key.Length > 0 && OffScript.World.IslandLayout.Places.Any(p => p.Id == kv.Key) ? OffScript.World.IslandLayout.GetPlace(kv.Key).Name : kv.Key;
                sb.AppendLine($"{name,-26} {s.avg,8:0.0} {s.low,8:0.0} {s.worst,9:0.0} {kv.Value.Count,8}");
            }
            sb.AppendLine();
            foreach (var kv in _byPhase)
            {
                var s = Stats(kv.Value);
                sb.AppendLine($"{"phase: " + kv.Key,-26} {s.avg,8:0.0} {s.low,8:0.0} {s.worst,9:0.0} {kv.Value.Count,8}");
            }
            sb.AppendLine();
            if (_samples > 0)
                sb.AppendLine($"Render: batches avg {_sumBatches / _samples:0} (max {_maxBatches}) · SetPass avg {_sumSetPass / _samples:0} · " +
                              $"triangles avg {_sumTris / _samples / 1000:0}k (max {_maxTris / 1000}k) · main thread avg {_sumMain / _samples:0.0} ms");
            if (_samples > 0)
            {
                sb.AppendLine("Main thread per frame (ms):");
                for (int m = 0; m < Markers.Length; m++)
                    sb.AppendLine($"  {Markers[m].name,-48} {_markerSum[m] / _samples,6:0.00}{(_markers[m].Valid ? "" : "  (not available)")}");
            }
            sb.AppendLine($"Worst frame: {_worst * 1000:0} ms, frame #{_worstFrame} at {_worstAt:0.0} s story time");
            sb.AppendLine($"vSync {QualitySettings.vSyncCount} · target fps {Application.targetFrameRate}");
            File.WriteAllText(_path, sb.ToString());
            Debug.Log("[RunProfiler] wrote " + _path + "\n" + sb);
            if (_quit) Application.Quit();
        }
    }
}
