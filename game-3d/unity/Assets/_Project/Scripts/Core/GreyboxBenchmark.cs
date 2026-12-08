using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using OffScript.Characters;
using OffScript.World;
using UnityEngine;

namespace OffScript.Core
{
    /// <summary>
    /// Frame-rate benchmark for this laptop. Runs only when the player is started with -benchmark:
    /// shows fixed camera views of every place plus a fly-through, measures frame times, writes a report
    /// and quits. Optional: -benchmarkOut "path\to\report.txt".
    /// </summary>
    public class GreyboxBenchmark : MonoBehaviour
    {
        public Camera cam;
        public Behaviour cinemachineBrain;
        public GameObject debugHud;
        public float warmupSeconds = 1.5f;
        public float measureSeconds = 6f;

        struct Shot { public string Name; public Vector3 Pos; public Vector3 LookAt; }

        void Start()
        {
            if (!System.Environment.GetCommandLineArgs().Contains("-benchmark")) { enabled = false; return; }
            StartCoroutine(Run());
        }

        IEnumerator Run()
        {
            var party = OffScript.Brains.Party.Instance;
            if (party != null) party.player.InputEnabled = false;
            if (cinemachineBrain) cinemachineBrain.enabled = false;
            if (debugHud) debugHud.SetActive(false);
            // Optional: -quality Low|Medium|High, -storm 0..1 (0 golden hour, 0.9 heavy rain and lightning).
            string quality = ArgValue("-quality");
            if (quality != null) QualityApplier.Apply(quality);
            float storm = 0;
            if (float.TryParse(ArgValue("-storm"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var s))
                storm = s;
            // In a story run the story clock drives the sky; a fixed -storm value needs the clock paused.
            var story = OffScript.Story.StoryDirector.Instance;
            if (story != null && ArgValue("-storm") != null) story.enabled = false;
            var sc = OffScript.Environment.StormController.Instance;
            if (sc != null) { sc.autoPlay = false; sc.Progress = storm; }
            QualitySettings.vSyncCount = 0;          // after the quality level, which sets its own vSync
            Application.targetFrameRate = -1;
            yield return null;
            yield return new WaitForSeconds(1f);     // let rain and the storm settle

            var report = new StringBuilder();
            report.AppendLine("Off Script 3D benchmark");
            report.AppendLine($"Date: {DateTime.Now:yyyy-MM-dd HH:mm}");
            report.AppendLine($"GPU: {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}, {SystemInfo.graphicsMemorySize} MB)");
            report.AppendLine($"CPU: {SystemInfo.processorType} · RAM {SystemInfo.systemMemorySize} MB");
            report.AppendLine($"Resolution: {Screen.width}x{Screen.height} · Quality: {QualityApplier.Current} · Storm: {storm:0.00}" +
                              (sc != null ? $" ({sc.PhaseName}, rain {sc.RainAmount:0.00})" : ""));
            report.AppendLine();
            report.AppendLine($"{"View",-28} {"avg fps",8} {"1% low",8} {"worst ms",9}");

            var all = new List<float>();
            foreach (var shot in Shots())
            {
                cam.transform.position = shot.Pos;
                cam.transform.LookAt(shot.LookAt);
                yield return Measure(shot.Name, report, all, null);
            }

            // Fly-through along the forest path (streaming, culling, many trees).
            var line = IslandLayout.GetPath("forest_path").Points;
            yield return Measure("Fly-through: forest path", report, all, t =>
            {
                var p = Sample(line, t);
                var ahead = Sample(line, Mathf.Min(1, t + 0.03f));
                cam.transform.position = p + Vector3.up * 3f;
                cam.transform.LookAt(ahead + Vector3.up * 2f);
            });

            all.Sort();
            float avg = all.Count / all.Sum();
            float low = 1f / all[Mathf.Clamp((int)(all.Count * 0.99f), 0, all.Count - 1)];
            report.AppendLine();
            report.AppendLine($"{"OVERALL",-28} {avg,8:0.0} {low,8:0.0} {all[all.Count - 1] * 1000,9:0.0}");

            string outPath = ArgValue("-benchmarkOut") ?? Path.Combine(Application.persistentDataPath, "benchmark.txt");
            File.WriteAllText(outPath, report.ToString());
            Debug.Log("[Benchmark] wrote " + outPath + "\n" + report);
            Application.Quit();
        }

        IEnumerator Measure(string name, StringBuilder report, List<float> all, Action<float> move)
        {
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < warmupSeconds)
            {
                move?.Invoke(0);
                yield return null;
            }
            var frames = new List<float>();
            start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < measureSeconds)
            {
                move?.Invoke((Time.realtimeSinceStartup - start) / measureSeconds);
                yield return null;
                frames.Add(Time.unscaledDeltaTime);
            }
            all.AddRange(frames);
            frames.Sort();
            float avg = frames.Count / frames.Sum();
            float low = 1f / frames[Mathf.Clamp((int)(frames.Count * 0.99f), 0, frames.Count - 1)];
            report.AppendLine($"{name,-28} {avg,8:0.0} {low,8:0.0} {frames[frames.Count - 1] * 1000,9:0.0}");
        }

        IEnumerable<Shot> Shots()
        {
            Vector3 centre = new Vector3(450, 0, 260);
            foreach (var p in IslandLayout.Places)
            {
                var target = Ground(p.XZ) + Vector3.up * 1.5f;
                var back = (new Vector3(p.XZ.x, 0, p.XZ.y) - centre).normalized;
                if (back.sqrMagnitude < 0.01f) back = Vector3.back;
                var pos = target + back * 9f + Vector3.up * 3f;
                yield return new Shot { Name = p.Name, Pos = pos, LookAt = target };
            }
            var lamp = Ground(IslandLayout.GetPlace(IslandLayout.Lighthouse).XZ) + Vector3.up * 30f;
            yield return new Shot { Name = "Overview from lighthouse", Pos = lamp, LookAt = new Vector3(520, 20, 250) };
        }

        static Vector3 Ground(Vector2 xz)
        {
            var w = IslandLayout.ToWorld(xz, 0);
            w.y = CharacterBody.GroundHeight(w);
            return w;
        }

        static Vector3 Sample(Vector2[] line, float t)
        {
            float total = IslandLayout.PolylineLength(line), want = t * total, acc = 0;
            for (int i = 1; i < line.Length; i++)
            {
                float seg = Vector2.Distance(line[i - 1], line[i]);
                if (acc + seg >= want)
                    return Ground(Vector2.Lerp(line[i - 1], line[i], (want - acc) / Mathf.Max(seg, 1e-4f)));
                acc += seg;
            }
            return Ground(line[line.Length - 1]);
        }

        static string ArgValue(string key)
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == key) return args[i + 1];
            return null;
        }
    }
}
