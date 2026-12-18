using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;

namespace PokretArena.EditorTools
{
    /// <summary>Lets the iPhone's Files app see the app's documents folder, where the log file is written.</summary>
    public static class IosBuildSettings
    {
        [PostProcessBuild(100)]
        public static void ShareDocuments(BuildTarget target, string projectPath)
        {
            if (target != BuildTarget.iOS) return;
            string plist = Path.Combine(projectPath, "Info.plist");
            string text = File.ReadAllText(plist);
            foreach (string key in new[] { "UIFileSharingEnabled", "LSSupportsOpeningDocumentsInPlace" })
            {
                if (text.Contains($"<key>{key}</key>")) continue;
                int end = text.LastIndexOf("</dict>");
                text = text.Insert(end, $"  <key>{key}</key>\n  <true/>\n");
            }
            File.WriteAllText(plist, text);
            UnityEngine.Debug.Log("[Build] Info.plist: documents folder shared with the Files app");
        }
    }
}
