using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace VrPlayer
{
    [Serializable] public class MediaEntry
    {
        public string key;          // absolute path or URL
        public string displayName;
        public string sourceType;   // "local" | "url"
        public long sizeBytes, lastModified, durationMs;
        public int videoWidth, videoHeight;
        public string formatId;
        public string formatSource; // "auto" | "user"
        public long lastPositionMs;
        public bool completed;
        public bool favorite;
        public bool failed;   // the last attempt to play it showed an error
        public long lastPlayedAtUnixMs;
        public float offsetYawDeg, offsetPitchDeg, zoom = 1f;
        public bool headTracking = true;
        public string thumbPath;
        public long thumbPositionMs = -1;
    }

    [Serializable] public class LibraryFolder
    {
        public string path;
        public int videoCount = -1;          // -1 = not counted yet
        public long totalBytes = -1;         // size of all the videos inside, -1 = not counted yet
        [NonSerialized] public bool counting;
    }

    [Serializable] public class Settings
    {
        public float defaultZoom = 1f;
        public float dragSensitivity = 1f;
        public int videoFilter = 1;   // VideoScreen.FilterNames
        public bool autoResume = true;
        public bool uploadEnabled;
        public string uploadFolder = "";   // one of libraryFolders; empty = the first
        public string uploadKey = "";
        public int theme;   // ThemeMode: 0 system, 1 light, 2 dark
        public bool headTracking = true;
        public bool showThumbnails = true;
        public string lastFolder = "";
        public List<LibraryFolder> libraryFolders = new List<LibraryFolder>();   // directories added by the user
    }

    [Serializable] public class MediaFile
    {
        public Settings settings = new Settings();
        public List<MediaEntry> entries = new List<MediaEntry>();
    }

    /// In-memory dictionary saved to media.json with an atomic replace, at most every 2 s.
    public sealed class MediaStore
    {
        readonly string _path;
        readonly Dictionary<string, MediaEntry> _entries = new Dictionary<string, MediaEntry>();
        bool _dirty;
        float _lastSave;

        public Settings Settings { get; private set; } = new Settings();
        public IEnumerable<MediaEntry> Entries => _entries.Values;

        public MediaStore(string path)
        {
            _path = path;
            if (!File.Exists(path)) return;
            try { Merge(File.ReadAllText(path), true); }
            catch (Exception e)
            {
                Debug.LogWarning("media.json unreadable: " + e.Message);
                File.Copy(path, path + ".bad", true);
            }
        }

        /// Loads or imports entries from JSON in the same shape as media.json.
        public int Merge(string json, bool includeSettings)
        {
            var file = JsonUtility.FromJson<MediaFile>(json);
            if (includeSettings && file.settings != null) Settings = file.settings;
            foreach (var e in file.entries) if (!string.IsNullOrEmpty(e.key)) _entries[e.key] = e;
            if (!includeSettings) MarkDirty();
            return file.entries.Count;
        }

        public string ToJson()
        {
            var file = new MediaFile { settings = Settings };
            file.entries.AddRange(_entries.Values);
            return JsonUtility.ToJson(file, true);
        }

        /// Finds the entry, re-keying a moved local file by name and size.
        public MediaEntry GetOrCreate(string key, string name, string sourceType, long size)
        {
            if (_entries.TryGetValue(key, out var found)) return found;
            if (sourceType == "local" && size > 0)
                foreach (var e in _entries.Values)
                    if (e.sourceType == "local" && e.sizeBytes == size && e.displayName == name && !File.Exists(e.key))
                    {
                        _entries.Remove(e.key);
                        e.key = key;
                        _entries[key] = e;
                        MarkDirty();
                        return e;
                    }
            var entry = new MediaEntry
            {
                key = key, displayName = name, sourceType = sourceType, sizeBytes = size,
                zoom = Settings.defaultZoom, headTracking = Settings.headTracking,
            };
            _entries[key] = entry;
            MarkDirty();
            return entry;
        }

        /// Keeps the history of a file that was moved.
        public void Rename(string oldKey, string newKey)
        {
            if (!_entries.TryGetValue(oldKey, out var e)) return;
            _entries.Remove(oldKey);
            e.key = newKey;
            e.displayName = Path.GetFileName(newKey);
            _entries[newKey] = e;
            MarkDirty();
        }

        public MediaEntry Find(string key) => _entries.TryGetValue(key, out var e) ? e : null;
        public void Remove(string key) { if (_entries.Remove(key)) MarkDirty(); }
        public void MarkDirty() => _dirty = true;

        public void Tick(float now) { if (_dirty && now - _lastSave >= 2f) { _lastSave = now; Flush(); } }

        public void Flush()
        {
            if (!_dirty) return;
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, ToJson());
            if (File.Exists(_path)) File.Replace(tmp, _path, null);
            else File.Move(tmp, _path);
            _dirty = false;
        }
    }
}
