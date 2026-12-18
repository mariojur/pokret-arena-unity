using System;
using System.IO;
using UnityEngine;

namespace PokretArena.Pose
{
    /// <summary>
    /// Writes the app's messages to pokret-log.txt in the app's documents folder. On the iPhone the file shows in the
    /// Files app under "Na mom iPhoneu > Pokret Arena", so it can be sent when something goes wrong.
    /// </summary>
    public static class FileLog
    {
        const long MaxBytes = 1024 * 1024;
        static readonly object Lock = new object();
        static string _path;

        public static string FilePath => _path;

        public static void Start()
        {
            if (_path != null) return;
            _path = Path.Combine(Application.persistentDataPath, "pokret-log.txt");
            Application.logMessageReceivedThreaded += OnLog;
            Write($"=== Start {DateTime.Now:yyyy-MM-dd HH:mm:ss}, {Application.version}, {SystemInfo.deviceModel}, {SystemInfo.operatingSystem}, screen {Screen.width}x{Screen.height}, orientation {Screen.orientation}");
        }

        static void OnLog(string message, string stackTrace, LogType type)
        {
            bool problem = type == LogType.Error || type == LogType.Exception || type == LogType.Assert;
            Write($"{type}: {message}{(problem && !string.IsNullOrEmpty(stackTrace) ? "\n" + stackTrace : "")}");
        }

        public static void Write(string line)
        {
            if (_path == null) return;
            try
            {
                lock (Lock)
                {
                    var file = new FileInfo(_path);
                    if (file.Exists && file.Length > MaxBytes)
                    {
                        // The older half is kept in a second file.
                        string old = _path + ".old";
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(_path, old);
                    }
                    File.AppendAllText(_path, $"{DateTime.Now:HH:mm:ss.fff} {line}\n");
                }
            }
            catch (Exception)
            {
                // Logging must never stop the game.
            }
        }
    }
}
