using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;

namespace BinItOrKeepIt
{
    internal sealed class SessionStore
    {
        private readonly string _stateFilePath;
        private AppStateData _state;

        public SessionStore()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string dir = Path.Combine(appData, "BinItOrKeepIt");
            _stateFilePath = Path.Combine(dir, "state.json");
            _state = LoadFromDisk();
        }

        public string LastFolderPath
        {
            get { return _state.LastFolderPath; }
            set
            {
                _state.LastFolderPath = value;
                SaveToDisk();
            }
        }

        public SavedSession FindSession(string folderPath, bool includeSubfolders)
        {
            string norm = NormalizeFolder(folderPath);
            for (int i = 0; i < _state.Sessions.Count; i++)
            {
                SavedSession s = _state.Sessions[i];
                if (string.Equals(NormalizeFolder(s.FolderPath), norm, StringComparison.OrdinalIgnoreCase)
                    && s.IncludeSubfolders == includeSubfolders)
                {
                    return s;
                }
            }
            return null;
        }

        public void SaveSession(string folderPath, bool includeSubfolders, int currentIndex, IList<string> photoPaths, Dictionary<string, PhotoDecision> decisions)
        {
            if (string.IsNullOrEmpty(folderPath)) return;

            string norm = NormalizeFolder(folderPath);
            SavedSession existing = FindSession(folderPath, includeSubfolders);
            if (existing == null)
            {
                existing = new SavedSession();
                existing.FolderPath = folderPath;
                existing.IncludeSubfolders = includeSubfolders;
                _state.Sessions.Add(existing);
            }

            existing.CurrentIndex = currentIndex;
            existing.LastUpdatedIso = DateTime.UtcNow.ToString("o");
            existing.Decisions = new List<SavedDecisionEntry>();

            foreach (KeyValuePair<string, PhotoDecision> kv in decisions)
            {
                if (kv.Value == PhotoDecision.Undecided) continue;
                SavedDecisionEntry entry = new SavedDecisionEntry();
                entry.RelativePath = MakeRelativePath(norm, kv.Key);
                entry.Decision = (int)kv.Value;
                existing.Decisions.Add(entry);
            }

            // Keep state compact: remember up to 25 recent folders
            while (_state.Sessions.Count > 25)
            {
                _state.Sessions.RemoveAt(0);
            }

            SaveToDisk();
        }

        public void ClearSession(string folderPath, bool includeSubfolders)
        {
            string norm = NormalizeFolder(folderPath);
            for (int i = _state.Sessions.Count - 1; i >= 0; i--)
            {
                SavedSession s = _state.Sessions[i];
                if (string.Equals(NormalizeFolder(s.FolderPath), norm, StringComparison.OrdinalIgnoreCase)
                    && s.IncludeSubfolders == includeSubfolders)
                {
                    _state.Sessions.RemoveAt(i);
                }
            }
            SaveToDisk();
        }

        public Dictionary<string, PhotoDecision> RestoreDecisions(SavedSession session, string folderPath, IList<string> currentPhotos)
        {
            Dictionary<string, PhotoDecision> restored = new Dictionary<string, PhotoDecision>(StringComparer.OrdinalIgnoreCase);
            if (session == null || session.Decisions == null || currentPhotos == null)
            {
                return restored;
            }

            string norm = NormalizeFolder(folderPath);
            HashSet<string> validPhotos = new HashSet<string>(currentPhotos, StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < session.Decisions.Count; i++)
            {
                SavedDecisionEntry entry = session.Decisions[i];
                if (entry == null || string.IsNullOrEmpty(entry.RelativePath)) continue;

                string fullPath = Path.IsPathRooted(entry.RelativePath)
                    ? entry.RelativePath
                    : Path.Combine(norm, entry.RelativePath);

                if (validPhotos.Contains(fullPath))
                {
                    if (entry.Decision == (int)PhotoDecision.Keep)
                    {
                        restored[fullPath] = PhotoDecision.Keep;
                    }
                    else if (entry.Decision == (int)PhotoDecision.Bin)
                    {
                        restored[fullPath] = PhotoDecision.Bin;
                    }
                }
            }

            return restored;
        }

        private static string NormalizeFolder(string path)
        {
            if (string.IsNullOrEmpty(path)) return string.Empty;
            return path.TrimEnd('\\', '/');
        }

        private static string MakeRelativePath(string rootFolder, string fullPath)
        {
            string prefix = rootFolder + Path.DirectorySeparatorChar;
            if (fullPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return fullPath.Substring(prefix.Length);
            }
            return fullPath;
        }

        private AppStateData LoadFromDisk()
        {
            try
            {
                if (!File.Exists(_stateFilePath))
                {
                    return new AppStateData();
                }

                byte[] bytes = File.ReadAllBytes(_stateFilePath);
                using (MemoryStream ms = new MemoryStream(bytes))
                {
                    DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(AppStateData));
                    AppStateData data = serializer.ReadObject(ms) as AppStateData;
                    if (data != null)
                    {
                        if (data.Sessions == null) data.Sessions = new List<SavedSession>();
                        return data;
                    }
                }
            }
            catch
            {
                // Corrupted state file: start clean safely
            }
            return new AppStateData();
        }

        private void SaveToDisk()
        {
            try
            {
                string dir = Path.GetDirectoryName(_stateFilePath);
                if (!Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                using (MemoryStream ms = new MemoryStream())
                {
                    DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(AppStateData));
                    serializer.WriteObject(ms, _state);
                    File.WriteAllBytes(_stateFilePath, ms.ToArray());
                }
            }
            catch
            {
                // Best-effort persistence
            }
        }
    }
}
