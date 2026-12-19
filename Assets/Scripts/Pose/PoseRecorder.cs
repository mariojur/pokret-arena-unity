using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace PokretArena.Pose
{
    /// <summary>
    /// Keeps the last five minutes of tracked joints, as numbers only (never camera pictures), and writes them to
    /// <c>pokret-snimka-&lt;date&gt;.json</c> next to the log file. With such a file the games can be tuned on a real
    /// player's movement in the editor (<see cref="PoseReplay"/>).
    /// Each frame: time, picture aspect, orientation, sides exchanged, person seen, then for each of the 33 joints
    /// picture x, y, body x, y, z and visibility, as the tracker gives them to the games.
    /// </summary>
    public static class PoseRecorder
    {
        public const int Values = 5 + PoseTracker.LandmarkCount * 6;
        const float KeepSeconds = 300f;
        const int KeepFiles = 3;

        static readonly Queue<float[]> Frames = new Queue<float[]>();
        static readonly Queue<(float time, string what)> Events = new Queue<(float, string)>();
        static readonly Dictionary<string, int> Counts = new Dictionary<string, int>();
        static string _path;
        static float _start = -1f;

        /// <summary>Recording runs while this is on; the results screen shows it.</summary>
        public static bool On { get; set; } = true;
        /// <summary>Which tracker the joints come from, written into the file.</summary>
        public static string Source { get; set; } = "mediapipe";
        public static int FrameCount => Frames.Count;
        public static string FilePath => _path;

        static float Now
        {
            get
            {
                if (_start < 0f) _start = Time.realtimeSinceStartup;
                return Time.realtimeSinceStartup - _start;
            }
        }

        /// <summary>Adds the tracker's current pose. Called once per tracking result.</summary>
        public static void Add(PoseTracker tracker)
        {
            if (!On || tracker == null) return;
            float now = Now;
            var frame = Frames.Count > 0 && Frames.Peek()[0] < now - KeepSeconds ? Frames.Dequeue() : new float[Values];
            frame[0] = now;
            frame[1] = tracker.PictureAspect;
            frame[2] = tracker.Orientation;
            frame[3] = tracker.SwapSides ? 1f : 0f;
            frame[4] = tracker.HasPose ? 1f : 0f;
            for (int i = 0, k = 5; i < PoseTracker.LandmarkCount; i++, k += 6)
            {
                Vector2 p = tracker.Picture[i];
                Vector3 b = tracker.Body[i];
                frame[k] = p.x; frame[k + 1] = p.y;
                frame[k + 2] = b.x; frame[k + 3] = b.y; frame[k + 4] = b.z;
                frame[k + 5] = tracker.Visibility[i];
            }
            Frames.Enqueue(frame);
            while (Frames.Count > 0 && Frames.Peek()[0] < now - KeepSeconds - 1f) Frames.Dequeue();
        }

        /// <summary>A move the game recognised (cut, punch, step, jump...), for the recording and the log.</summary>
        public static void Action(string what)
        {
            Counts.TryGetValue(what, out int count);
            Counts[what] = count + 1;
            if (!On) return;
            float now = Now;
            Events.Enqueue((now, what));
            while (Events.Count > 0 && Events.Peek().time < now - KeepSeconds) Events.Dequeue();
        }

        /// <summary>The moves since the last call, for the log line once a second.</summary>
        public static string TakeActions()
        {
            if (Counts.Count == 0) return "-";
            var text = new StringBuilder();
            foreach (var pair in Counts) text.Append(pair.Key).Append('=').Append(pair.Value).Append(' ');
            Counts.Clear();
            return text.ToString().TrimEnd();
        }

        /// <summary>Writes the kept frames to the file; called when a round ends and when the app goes to the background.</summary>
        public static void Save()
        {
            if (!On || Frames.Count == 0) return;
            try
            {
                if (_path == null)
                {
                    _path = Path.Combine(Application.persistentDataPath, $"pokret-snimka-{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.json");
                    RemoveOld();
                }
                var c = CultureInfo.InvariantCulture;
                var json = new StringBuilder(Frames.Count * Values * 6);
                json.Append("{\"version\":1,\"source\":\"").Append(Source).Append("\",\"device\":\"").Append(SystemInfo.deviceModel)
                    .Append("\",\"values\":\"t,aspect,orientation,swap,pose,then per joint px,py,bx,by,bz,vis\",\"frames\":[");
                bool first = true;
                foreach (var frame in Frames)
                {
                    if (!first) json.Append(',');
                    first = false;
                    json.Append('[');
                    for (int i = 0; i < frame.Length; i++)
                    {
                        if (i > 0) json.Append(',');
                        json.Append(frame[i].ToString(i == 0 ? "0.000" : "0.####", c));
                    }
                    json.Append(']');
                }
                json.Append("],\"events\":[");
                first = true;
                foreach (var (time, what) in Events)
                {
                    if (!first) json.Append(',');
                    first = false;
                    json.Append('[').Append(time.ToString("0.000", c)).Append(",\"").Append(what).Append("\"]");
                }
                json.Append("]}");
                File.WriteAllText(_path, json.ToString());
                FileLog.Write($"[PoseRecorder] Saved {Frames.Count} frames to {Path.GetFileName(_path)}");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PoseRecorder] Could not save: " + e.Message);
            }
        }

        /// <summary>Only the newest few recordings stay, so the phone does not fill up.</summary>
        static void RemoveOld()
        {
            var files = new List<string>(Directory.GetFiles(Application.persistentDataPath, "pokret-snimka-*.json"));
            files.Sort(StringComparer.Ordinal);
            for (int i = 0; i < files.Count - (KeepFiles - 1); i++) File.Delete(files[i]);
        }

        /// <summary>Reads a recording: the frames, each in the form <see cref="Add"/> keeps them.</summary>
        public static List<float[]> Load(string path)
        {
            var frames = new List<float[]>();
            string text = File.ReadAllText(path);
            int start = text.IndexOf("\"frames\":[", StringComparison.Ordinal);
            if (start < 0) return frames;
            int at = start + 10;
            var c = CultureInfo.InvariantCulture;
            while (at < text.Length && text[at] == '[' || (at < text.Length && text[at] == ','))
            {
                if (text[at] == ',') { at++; continue; }
                int end = text.IndexOf(']', at);
                var parts = text.Substring(at + 1, end - at - 1).Split(',');
                var frame = new float[Values];
                for (int i = 0; i < Mathf.Min(parts.Length, Values); i++) frame[i] = float.Parse(parts[i], c);
                frames.Add(frame);
                at = end + 1;
            }
            return frames;
        }
    }
}
