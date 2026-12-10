using System;
using System.IO;
using BeneathTheVeil.Data;
using UnityEngine;

namespace BeneathTheVeil.Environment
{
    /// <summary>One persistent save: the latest physical checkpoint plus all earned knowledge.</summary>
    [Serializable]
    public class SaveData
    {
        public int version;
        public string savedAt;
        public int restored;
        public GameSession.Snapshot checkpoint;
        public KnowledgeSave knowledge;
        public string ruleset;
        public int remainingLives;
        /// <summary>Journal discoveries not yet viewed (absent in older saves: everything counts as viewed).</summary>
        public string[] unseenDiscoveries;
        /// <summary>Guided tutorial: 0 finished, skipped or an older save; n resumes at page n - 1.</summary>
        public int tutorialPage;
        /// <summary>Page-layout revision, so older saves keep the same lesson when pages are consolidated.</summary>
        public int tutorialLayoutVersion;
        /// <summary>a restored sanctuary set a checkpoint (older saves: any restored sanctuary).</summary>
        public bool hasCheckpoint;
    }

    /// <summary>
    /// Single-slot JSON save file, separate from PlayerPrefs settings. Writes go through a temporary file
    /// and an atomic replace, so an interrupted save never leaves a half-written slot. Unreadable or invalid
    /// files are moved aside (".corrupt"); saves for a different ruleset are preserved and reported.
    /// </summary>
    public static class SaveGame
    {
        public const int Version = 1;
        public const string CurrentRuleset = "balanced-inscriptions-v3";
        /// <summary>Tests point this at a temporary file; null uses the normal location.</summary>
        public static string PathOverride;

        // The editor uses its own slot so Play Mode sessions and tests never overwrite a player's build save.
        public static string FilePath => PathOverride ??
            Path.Combine(Application.persistentDataPath, Application.isEditor ? "progress_editor.json" : "progress.json");

        public static bool HasFile => File.Exists(FilePath);

        public static bool Write(SaveData data, out string error)
        {
            error = null;
            string path = FilePath, temporary = path + ".tmp";
            try
            {
                data.version = Version;
                data.ruleset = CurrentRuleset;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(temporary, JsonUtility.ToJson(data));
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
                return true;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException || exception is NotSupportedException)
            {
                error = "Progress could not be written: " + exception.Message;
                Debug.LogWarning(error);
                try { if (File.Exists(temporary)) File.Delete(temporary); } catch (IOException) { }
                return false;
            }
        }

        /// <summary>Returns the saved data, or null when there is no save (error null) or it is unusable (error set).</summary>
        public static SaveData Read(out string error)
        {
            error = null;
            string path = FilePath;
            if (!File.Exists(path)) return null;
            SaveData data;
            try
            {
                data = JsonUtility.FromJson<SaveData>(File.ReadAllText(path));
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                error = "The save file could not be opened.";
                Debug.LogWarning(error + " " + exception.Message);
                return null;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("Invalid save file: " + exception.Message);
                data = null;
            }
            string problem = data == null ? "The save file is not valid." :
                data.version != Version ? $"The save file version ({data.version}) is not supported." :
                data.checkpoint == null || data.checkpoint.floors == null || data.checkpoint.floors.Length == 0 ? "The saved checkpoint is incomplete." :
                data.knowledge == null ? "The saved journal is missing." : null;
            if (problem == null)
            {
                if (string.IsNullOrEmpty(data.ruleset))
                {
                    error = "This save predates the balanced inscription configuration and does not record lives. It has been preserved; start a new game to use the current rules.";
                    return null;
                }
                if (data.ruleset != CurrentRuleset)
                {
                    error = $"This save uses inscription configuration '{data.ruleset}', which is incompatible with the current rules. It has been preserved; start a new game to continue.";
                    return null;
                }
                if (data.remainingLives < 1 || data.remainingLives > GameSession.MaximumLives)
                {
                    error = "The saved number of lives is invalid. The save has been preserved.";
                    return null;
                }
                return data;
            }
            Quarantine(problem);
            error = problem;
            return null;
        }

        /// <summary>Keeps the current slot before an explicitly confirmed New Game replaces it.</summary>
        public static bool PreserveExistingForNewRun(out string error)
        {
            error = null;
            string path = FilePath;
            if (!File.Exists(path)) return true;
            string backup = path + ".backup-" + Guid.NewGuid().ToString("N");
            try
            {
                File.Copy(path, backup, false);
                return true;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException || exception is NotSupportedException)
            {
                error = "The existing save could not be preserved, so New Game was not started: " + exception.Message;
                Debug.LogWarning(error);
                return false;
            }
        }

        /// <summary>Moves an unusable save aside so it is kept for inspection but no longer offered.</summary>
        public static void Quarantine(string reason)
        {
            string path = FilePath;
            try
            {
                if (!File.Exists(path)) return;
                string aside = path + ".corrupt";
                if (File.Exists(aside)) File.Delete(aside);
                File.Move(path, aside);
                Debug.LogWarning($"Save moved aside ({reason}): {aside}");
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                Debug.LogWarning("Could not move the unusable save aside: " + exception.Message);
            }
        }

        public static void Delete()
        {
            foreach (string path in new[] { FilePath, FilePath + ".tmp", FilePath + ".corrupt" })
                if (File.Exists(path)) File.Delete(path);
        }
    }
}
