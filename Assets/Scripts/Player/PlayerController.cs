using System;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;

namespace VrPlayer
{
    /// Current file: opening, format, resume rules and saving.
    public sealed class PlayerController : MonoBehaviour
    {
        MediaStore _store;
        VideoScreen _screen;
        IVideoBackend _backend;
        float _lastPositionSave;
        bool _ready;

        public MediaEntry Entry { get; private set; }
        public FormatPreset Preset { get; private set; } = FormatPresets.Default;
        public bool Ready => _ready;
        public bool IsPlaying => _backend.IsPlaying;
        public long PositionMs => _backend.PositionMs;
        public long DurationMs => _backend.DurationMs;
        public long ResumedFromMs { get; private set; }
        /// Why the current file cannot be played, shown on the phone. Null when all is well.
        string _problem;
        /// Why the current file cannot play. Setting one also marks the file, so the library can show an error badge.
        public string Problem
        {
            get => _problem;
            private set
            {
                _problem = value;
                if (value != null && Entry != null) { Entry.failed = true; _store?.MarkDirty(); }
            }
        }
        public event Action<string> Message;
        public event Action Opened;

        public void Init(MediaStore store, VideoScreen screen)
        {
            _store = store;
            _screen = screen;
            _backend = new UnityVideoBackend(gameObject);
            _backend.Error += m => { Problem = "Playback error: " + m; Message?.Invoke("Playback error: " + m); };
            _backend.Completed += () => { if (Entry != null) { Entry.completed = true; Entry.lastPositionMs = 0; Save(false); } };
        }

        public async Task Open(string key, string name, string sourceType)
        {
            SaveNow();
            _ready = false;
            Problem = null;
            _screen.Show(false);
            long size = 0, modified = 0;
            if (sourceType == "local" && File.Exists(key))
            {
                var info = new FileInfo(key);
                size = info.Length;
                modified = new DateTimeOffset(info.LastWriteTimeUtc).ToUnixTimeMilliseconds();
            }
            var entry = Entry = _store.GetOrCreate(key, name, sourceType, size);
            if (entry.lastModified != 0 && entry.lastModified != modified) entry.thumbPath = null;
            entry.lastModified = modified;

            var probe = sourceType == "local" ? CodecCheck.Probe(key) : default;
            if (probe.Problem != null)
            {
                Problem = probe.Problem;
                Message?.Invoke("Cannot play " + name);
                return;
            }

            long start = ResumeRules.StartPosition(entry.lastPositionMs, entry.completed, _store.Settings.autoResume);
            VideoInfo video;
            try
            {
                var opening = _backend.Open(key, start);
                if (await Task.WhenAny(opening, Task.Delay(20000)) != opening)
                {
                    if (Entry == entry)
                        Problem = "The video did not start within 20 seconds." + (probe.Summary != null ? "\n(" + probe.Summary + ")" : "");
                    return;
                }
                video = await opening;
            }
            catch (OperationCanceledException) { return; }
            catch (Exception e)
            {
                if (Entry == entry)
                    Problem = "Cannot open " + name + ": " + e.Message + (probe.Summary != null ? "\n(" + probe.Summary + ")" : "");
                return;
            }
            if (Entry != entry) return;

            entry.videoWidth = video.Width;
            entry.videoHeight = video.Height;
            entry.durationMs = video.DurationMs;
            entry.lastPlayedAtUnixMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            entry.completed = false;
            entry.failed = false;

            var chosen = entry.formatSource == "user" ? FormatPresets.ById(entry.formatId) : null;
            if (chosen == null)
            {
                chosen = FormatDetector.Guess(name, video.Width, video.Height) ?? FormatPresets.Default;
                entry.formatId = chosen.Id;
                entry.formatSource = "auto";
            }
            Preset = chosen;
            _screen.Recenter();
            _screen.Yaw = entry.offsetYawDeg;
            _screen.Pitch = entry.offsetPitchDeg;
            _screen.Zoom = entry.zoom;
            _screen.HeadTracking = entry.headTracking;
            _screen.SetVideo(_backend.Texture, Preset, video.Width, video.Height);
            _backend.Play();
            _ready = true;
            ResumedFromMs = start;
            _store.MarkDirty();
            Opened?.Invoke();
        }

        /// Switching the format never restarts playback.
        public void SetFormat(FormatPreset preset)
        {
            Preset = preset;
            if (Entry == null) return;
            Entry.formatId = preset.Id;
            Entry.formatSource = "user";
            Entry.thumbPath = null;
            _screen.SetVideo(_backend.Texture, preset, Entry.videoWidth, Entry.videoHeight);
            _store.MarkDirty();
        }

        public void TogglePlay()
        {
            if (!_ready) return;
            if (_backend.IsPlaying) { _backend.Pause(); SaveNow(); }
            else _backend.Play();
        }

        public void Pause() { _backend.Pause(); SaveNow(); }

        public void SeekTo(long ms)
        {
            if (!_ready) return;
            _backend.SeekTo(ms);
            SaveNow();
        }

        public void SaveNow()
        {
            if (Entry == null) return;
            Save(_ready);
        }

        void Save(bool includePosition)
        {
            if (includePosition && DurationMs > 0)
            {
                Entry.lastPositionMs = PositionMs;
                Entry.completed = ResumeRules.IsCompleted(PositionMs, DurationMs);
            }
            if (_ready)
            {
                Entry.offsetYawDeg = _screen.Yaw;
                Entry.offsetPitchDeg = _screen.Pitch;
                Entry.zoom = _screen.Zoom;
                Entry.headTracking = _screen.HeadTracking;
            }
            _store.MarkDirty();
        }

        public void Close()
        {
            Pause();
            _screen.Show(false);
            _ready = false;
            _backend.Dispose();
            Entry = null;
            _store.Flush();
        }

        void Update()
        {
            if (_ready && _backend.IsPlaying && Time.unscaledTime - _lastPositionSave >= 5f)
            {
                _lastPositionSave = Time.unscaledTime;
                SaveNow();
            }
            _store.Tick(Time.unscaledTime);
        }

        void OnApplicationPause(bool paused)
        {
            if (!paused || _store == null) return;
            SaveNow();
            _store.Flush();
        }

        void OnApplicationQuit() { SaveNow(); _store?.Flush(); }
    }
}
