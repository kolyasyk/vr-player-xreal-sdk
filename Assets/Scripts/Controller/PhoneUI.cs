using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace VrPlayer
{
    /// Everything on the Beam Pro screen: library, player controls, pickers. It never shows video.
    public sealed class PhoneUI : MonoBehaviour
    {
        MediaStore _store;
        PlayerController _player;
        VideoScreen _screen;
        ThumbnailService _thumbs;
        Hud _hud;

        RectTransform _root, _library, _playerView, _overlay, _list;
        Text _title, _time, _path, _toast, _hint, _libraryGlasses, _playerGlasses;
        float _glassesPollAt;
        readonly UploadServer _upload = new UploadServer();
        Text _libraryUpload, _uploadInfo;
        Button _favoriteButton, _formatButton, _playButton, _restartButton, _prevButton, _nextButton, _upButton;
        Segmented _filterSeg, _zoomSeg, _tabs;
        // Moving files: shared with the worker thread, shown on a progress screen.
        bool _moving, _moveCancel;
        long _moveDone, _moveTotal;
        volatile string _moveFile;
        int _moveIndex, _moveCount;
        float _moveSpeed, _moveSampleT;
        long _moveSampleBytes;
        Text _moveName, _moveLine1, _moveLine2;
        Image _moveBar;
        enum View { Folders, Favorites, Recent }
        View _view = View.Folders;
        string _scope;
        bool _selecting;
        readonly HashSet<string> _selected = new HashSet<string>();
        readonly Dictionary<string, Image> _checks = new Dictionary<string, Image>();
        Button _selectButton, _barFavorite, _barMove, _barDelete;
        RectTransform _selectBar;
        SwitchRow _trackingSwitch;
        bool _wasPlaying;
        static readonly float[] ZoomChoices = { 0.5f, 0.8f, 1.0f };
        List<string> _playlist = new List<string>();   // videos in the playing file's folder
        int _playIndex = -1;
        Slider _seek;
        string _folder;             // null = top level
        float _toastUntil, _restartUntil;
        bool _updatingSlider, _scrubbing;
        readonly List<Texture2D> _thumbTextures = new List<Texture2D>();

        public static string FormatSize(long bytes) =>
            bytes >= 1L << 30 ? (bytes / (double)(1L << 30)).ToString("0.00") + " GB"
            : bytes >= 1L << 20 ? (bytes / (double)(1L << 20)).ToString("0.0") + " MB"
            : Math.Max(1, bytes / 1024) + " KB";

        static string Clock(double seconds)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0) return "...";
            var t = TimeSpan.FromSeconds(Math.Round(seconds));
            return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");
        }

        static string Version => "v" + Application.version;

        public void Init(Canvas canvas, MediaStore store, PlayerController player, VideoScreen screen,
            ThumbnailService thumbs, Hud hud)
        {
            _store = store; _player = player; _screen = screen; _thumbs = thumbs; _hud = hud;
            Theme.SetMode((ThemeMode)store.Settings.theme);
            var background = UiFactory.Box("Background", canvas.transform, Role.Background);
            background.rectTransform.Stretch();
            _root = UiFactory.Rect("SafeArea", canvas.transform);
            _canvas = canvas;
            FitScreen();

            BuildLibrary();
            BuildPlayer();
            _toast = UiFactory.Label(_root, "", 32, TextAnchor.MiddleCenter);
            _toast.rectTransform.anchorMin = new Vector2(0, 0.14f); _toast.rectTransform.anchorMax = new Vector2(1, 0.22f);
            _toast.rectTransform.offsetMin = _toast.rectTransform.offsetMax = Vector2.zero;
            Theme.Use(_toast, Role.Accent);

            _player.Message += Toast;
            _player.Opened += OnOpened;
            _picker = FolderPicker.Create();
            _picker.Picked += OnFolderPicked;
            _folder = Directory.Exists(store.Settings.lastFolder) && IsInsideAddedFolder(store.Settings.lastFolder)
                ? store.Settings.lastFolder : null;
            ShowLibrary();
            ApplyUpload();
        }

        void OnDestroy() => _upload.Stop();

        // ---------- Upload from the computer ----------

        const int UploadPort = 8765;

        /// The library folder that receives uploads: the chosen one, or the first if none is chosen.
        string UploadTarget()
        {
            var folders = _store.Settings.libraryFolders;
            return (folders.FirstOrDefault(f => f.path == _store.Settings.uploadFolder) ?? folders.FirstOrDefault())?.path;
        }

        void ApplyUpload()
        {
            var s = _store.Settings;
            if (string.IsNullOrEmpty(s.uploadKey)) { s.uploadKey = UploadServer.NewKey(); _store.MarkDirty(); }
            if (s.uploadEnabled)
            {
                _upload.TargetFolder = UploadTarget();
                if (!_upload.Running)
                    for (int port = UploadPort; port < UploadPort + 5 && !_upload.Start(port, s.uploadKey); port++) { }
            }
            else _upload.Stop();
            UpdateUploadText();
        }

        void UpdateUploadText()
        {
            var s = _store.Settings;
            string line = "", info;
            if (!s.uploadEnabled)
                info = "Off. Turn it on to get a web page for sending videos from your computer's browser. " +
                       "Keep this app open and the phone awake while uploading.";
            else if (!_upload.Running)
            {
                line = "Upload page could not start";
                info = "The upload page could not start (the network ports are busy). Try turning it off and on.";
            }
            else
            {
                var ip = UploadServer.LocalAddress();
                var url = ip == null ? null : "http://" + ip + ":" + _upload.Port + "/?k=" + s.uploadKey;
                var target = UploadTarget();
                var where = target == null ? "No folder yet: add a directory first." : "Files go to: " + Path.GetFileName(target.TrimEnd('/'));
                line = url == null ? "Upload page: connect the phone to Wi-Fi" : "Upload page: " + url;
                info = url == null ? "Connect the phone to Wi-Fi, then reopen this page."
                    : "On your computer (same Wi-Fi) open:\n" + url + "\n" + where + "\nChoose the receiving folder with its radio button in My folders.";
            }
            if (_libraryUpload) { _libraryUpload.text = line; _libraryUpload.gameObject.SetActive(line.Length > 0); }
            if (_uploadInfo) _uploadInfo.text = info;
        }

        void OnUploaded(string path)
        {
            var folder = _store.Settings.libraryFolders.FirstOrDefault(f => path.StartsWith(f.path.TrimEnd('/') + "/"));
            if (folder != null && folder.videoCount >= 0)
            {
                folder.videoCount++;
                if (folder.totalBytes >= 0) try { folder.totalBytes += new FileInfo(path).Length; } catch (Exception) { }
                _store.MarkDirty();
            }
            Toast("Received " + Path.GetFileName(path));
            if (_library.gameObject.activeSelf && _overlay == null && (_folder == null || _folder == Path.GetDirectoryName(path))) Refresh();
        }

        Canvas _canvas;
        FolderPicker _picker;
        Vector2Int _fitted;
        string _sizes;
        float _nextSizeLog;

        /// Keeps the UI inside the safe area, and logs the sizes whenever they change.
        void FitScreen()
        {
            if (Time.unscaledTime >= _nextSizeLog)
            {
                _nextSizeLog = Time.unscaledTime + 1f;
                var sizes = $"screen {Screen.width}x{Screen.height}, canvas {_canvas.pixelRect.width}x{_canvas.pixelRect.height}";
                if (sizes != _sizes) Debug.Log("VrPlayer " + (_sizes = sizes));
            }
            var size = new Vector2Int(Screen.width, Screen.height);
            if (size == _fitted) return;
            _fitted = size;
            var safe = Screen.safeArea;
            _root.anchorMin = new Vector2(safe.xMin / Screen.width, safe.yMin / Screen.height);
            _root.anchorMax = new Vector2(safe.xMax / Screen.width, safe.yMax / Screen.height);
            _root.offsetMin = _root.offsetMax = Vector2.zero;
        }

        /// Diagnostics for "the screen does not respond": what each press hits, visible in adb logcat.
        void LogTouches()
        {
            var pointer = UnityEngine.InputSystem.Pointer.current;
            if (pointer == null || !(pointer.press.wasPressedThisFrame || pointer.press.wasReleasedThisFrame)) return;
            var events = UnityEngine.EventSystems.EventSystem.current;
            var position = pointer.position.ReadValue();
            var hits = new List<UnityEngine.EventSystems.RaycastResult>();
            events.RaycastAll(new UnityEngine.EventSystems.PointerEventData(events) { position = position }, hits);
            var hit = hits.Count == 0 ? "nothing" : hits[0].gameObject.GetComponentInChildren<Text>()?.text ?? hits[0].gameObject.name;
            Debug.Log($"VrPlayer {(pointer.press.wasPressedThisFrame ? "press" : "release")} {position} on {pointer.name}, " +
                      $"focused {Application.isFocused}, hit {hit}");
        }

        void Toast(string message)
        {
            _toast.text = message;
            _toast.transform.SetAsLastSibling();
            _toastUntil = Time.unscaledTime + 4;
        }

        // ---------- Library ----------

        void BuildLibrary()
        {
            _library = UiFactory.Rect("Library", _root).Stretch();
            UiFactory.Column(_library);

            var header = UiFactory.Row(_library, 100).transform;
            UiFactory.Label(header, Application.productName, 54).Bold().Size(flexWidth: 1);
            UiFactory.Label(header, Version, 28, TextAnchor.MiddleRight).Secondary().Size(width: 130);
            UiFactory.Button(header, "Settings", ShowSettings, 30).Size(width: 210);

            _libraryGlasses = UiFactory.Label(_library, "", 26);
            _libraryGlasses.Size(height: 40);
            _libraryUpload = UiFactory.Label(_library, "", 26).Secondary();
            _libraryUpload.Size(height: 40);

            var actions = UiFactory.Row(_library, 100).transform;
            _tabs = UiFactory.Segmented(actions, new[] { "My folders", "Favorites", "Recent" }, null, i =>
            {
                if (i == 0) { _folder = null; Refresh(); } else if (i == 1) ShowFavorites(); else ShowRecent();
            }, 100);
            UiFactory.Button(actions, "Paste URL", ShowUrlDialog, 30).Size(width: 250);

            var nav = UiFactory.Row(_library, 80).transform;
            _upButton = UiFactory.IconButton(nav, Icons.Get("back"), Up, Role.Fill, Role.Text, 44);
            _upButton.Size(width: 110);
            _path = UiFactory.Label(nav, "", 28).Secondary();
            _path.Size(flexWidth: 1);
            _selectButton = UiFactory.Button(nav, "Select", ToggleSelectMode, 28);
            _selectButton.Size(width: 230);

            _list = UiFactory.ScrollList(_library);

            // Actions for the selected videos; shown only in select mode.
            var bar = UiFactory.Row(_library, 110);
            _selectBar = (RectTransform)bar.transform;
            _barFavorite = UiFactory.Button(_selectBar, "Favorite", FavoriteSelected, 30);
            _barFavorite.Size(flexWidth: 1);
            _barMove = UiFactory.Button(_selectBar, "Move", () => ShowMoveChooser(null), 30);
            _barMove.Size(flexWidth: 1);
            _barDelete = UiFactory.Button(_selectBar, "Delete", ConfirmDelete, 30).Colored(Role.Fill, Role.Warn);
            _barDelete.Size(flexWidth: 1);
            _selectBar.gameObject.SetActive(false);
        }

        void ShowLibrary()
        {
            _playerView.gameObject.SetActive(false);
            _library.gameObject.SetActive(true);
            Refresh();
        }

        void Up()
        {
            if (_folder == null) return;
            _folder = _store.Settings.libraryFolders.Any(f => f.path == _folder) ? null : Path.GetDirectoryName(_folder);
            Refresh();
        }

        bool IsInsideAddedFolder(string path) =>
            _store.Settings.libraryFolders.Any(f => path == f.path || path.StartsWith(f.path.TrimEnd('/') + "/"));

        void AddFolder()
        {
            if (!_picker.Open()) Toast("Folder picking only works on the phone.");
        }

        void OnFolderPicked(string path)
        {
            if (string.IsNullOrEmpty(path)) return;   // cancelled
            var folders = _store.Settings.libraryFolders;
            if (folders.Any(f => f.path == path)) { Toast("Already in the list."); return; }
            var added = new LibraryFolder { path = path };
            folders.Add(added);
            _store.MarkDirty();
            Toast("Added " + Path.GetFileName(path));
            CountVideos(new[] { added });
            ShowListIfOnTop();
        }

        void ShowListIfOnTop()
        {
            if (_library.gameObject.activeSelf && _folder == null && _overlay == null && _path.text == "My directories") Refresh();
        }

        async void CountVideos(IEnumerable<LibraryFolder> folders)
        {
            var pending = folders.Where(f => !f.counting).ToList();
            foreach (var folder in pending) folder.counting = true;   // so another call does not count them twice
            foreach (var folder in pending)
            {
                var path = folder.path;
                var counted = await Task.Run(() => FileBrowser.CountVideos(path));
                folder.videoCount = counted.count;
                folder.totalBytes = counted.bytes;
                folder.counting = false;
                _store.MarkDirty();
                ShowListIfOnTop();
            }
        }

        void ClearList()
        {
            _thumbs.CancelPending();
            foreach (var t in _thumbTextures) Destroy(t);
            _thumbTextures.Clear();
            _checks.Clear();
            UiFactory.Clear(_list);
        }

        void Refresh()
        {
            ClearList();
            _path.text = _folder ?? "My directories";
            _tabs.Set(0);
            _upButton.SetEnabled(_folder != null);
            Arrive(View.Folders, _folder ?? "");
            if (!StorageAccess.Granted)
            {
                Note("To browse your videos, allow \"All files access\" for this app.");
                UiFactory.Button(_list, "Allow file access", StorageAccess.Request).Primary().Size(height: 120);
                return;
            }
            _store.Settings.lastFolder = _folder ?? "";
            _store.MarkDirty();
            if (_folder == null) { ShowAddedFolders(); return; }
            List<BrowseItem> items;
            try { items = FileBrowser.List(_folder); }
            catch (Exception e) { Note("Cannot read this folder: " + e.Message); return; }
            if (items.Count == 0) Note("No videos here.");
            foreach (var item in items)
            {
                var it = item;
                if (it.IsFolder)
                {
                    var folderRow = UiFactory.Button(_list, it.Name, () => { _folder = it.Path; Refresh(); }, 32,
                        TextAnchor.MiddleLeft, Role.Card);
                    folderRow.Size(height: 110);
                    folderRow.GetComponentInChildren<Text>().rectTransform.Stretch(28, 4, 100, 4);
                    var chevron = UiFactory.Icon(folderRow.transform, Icons.Get("chevron"), Role.Secondary);
                    var cr = chevron.rectTransform;
                    cr.anchorMin = cr.anchorMax = cr.pivot = new Vector2(1, 0.5f);
                    cr.anchoredPosition = new Vector2(-20, 0); cr.sizeDelta = new Vector2(52, 52);
                }
                else
                    MediaRow(it.Name, _store.Find(it.Path) ?? new MediaEntry
                        { key = it.Path, displayName = it.Name, sourceType = "local", sizeBytes = it.Size },
                        () => Play(it.Path, it.Name, "local"));
            }
        }

        void ShowAddedFolders()
        {
            var folders = _store.Settings.libraryFolders;
            UiFactory.Button(_list, "Add Directory", AddFolder).Primary().Size(height: 120);
            if (folders.Count == 0)
            {
                Note("No directories yet.\nTap Add Directory and choose a folder with your videos, on internal storage or an SD card.");
                return;
            }
            UiFactory.Button(_list, "Refresh video counts", () =>
            {
                foreach (var f in folders.Where(f => !f.counting)) { f.videoCount = -1; f.totalBytes = -1; }
                Refresh();   // lists the folders as "counting..." and starts the counts
            }, 30).Size(height: 100);
            foreach (var f in folders.ToList())
            {
                var folder = f;
                var row = UiFactory.Row(_list, 160).transform;
                bool receives = folder.path == UploadTarget();
                UiFactory.IconButton(row, Icons.Get(receives ? "radio-on" : "radio-off"), () =>
                {
                    _store.Settings.uploadFolder = folder.path;
                    _store.MarkDirty();
                    ApplyUpload();
                    Refresh();
                }, Role.Card, receives ? Role.Accent : Role.Secondary, 64).Size(width: 110);
                var label = Path.GetFileName(folder.path.TrimEnd('/'));
                if (string.IsNullOrEmpty(label)) label = folder.path;
                var count = folder.counting || folder.videoCount < 0 || folder.totalBytes < 0 ? "counting..."
                    : (folder.videoCount == 1 ? "1 video" : folder.videoCount + " videos") + "  -  " + FormatSize(folder.totalBytes);
                UiFactory.Button(row, label + "\n" + Small(count + "  -  " + folder.path + (receives ? "  -  receives uploads" : "")),
                    () => { _folder = folder.path; Refresh(); }, 34, TextAnchor.MiddleLeft, Role.Card).Rich().Size(flexWidth: 1);
                UiFactory.Button(row, "X", () =>
                {
                    folders.Remove(folder);
                    _store.MarkDirty();
                    Toast("Removed from the list. Your files are untouched.");
                    ApplyUpload();
                    Refresh();
                }, 34).Size(width: 110);
            }
            // Folders added before counts were stored, or never counted.
            CountVideos(folders.Where(f => f.videoCount < 0 || f.totalBytes < 0));
        }

        /// Second line of a row: smaller and in the secondary colour. Needs a Rich() button.
        static string Small(string text) => "<size=26><color=#" + Theme.Hex(Role.Secondary) + ">" + text + "</color></size>";

        void Note(string text) => UiFactory.Label(_list, text, 32, TextAnchor.MiddleCenter).Secondary().Size(height: 160);

        void MediaRow(string name, MediaEntry entry, Action onClick)
        {
            bool local = entry.sourceType == "local";
            var path = entry.key;
            long size = entry.sizeBytes;
            if (size <= 0 && local) try { if (File.Exists(path)) size = new FileInfo(path).Length; } catch (Exception) { }
            var info = size > 0 ? FormatSize(size) : "";
            if (entry.durationMs > 0)
                info += (info.Length > 0 ? "  -  " : "") + Time2Text(entry.lastPositionMs) + " / " + Time2Text(entry.durationMs) + (entry.completed ? "  -  watched" : "");
            var preset = FormatPresets.ById(entry.formatId) ?? FormatDetector.Guess(name);
            if (preset != null) info += (info.Length > 0 ? "  -  " : "") + preset.Label;
            var text = info.Length > 0 ? name + "\n" + Small(info) : name;
            bool thumbs = _store.Settings.showThumbnails;
            bool checkbox = _selecting && local;
            bool badge = entry.failed;
            var button = UiFactory.Button(_list, text, () =>
            {
                if (_selecting) { if (local) ToggleSelected(path); }
                else onClick();
            }, 30, TextAnchor.MiddleLeft, Role.Card).Rich();
            button.Size(height: thumbs ? 170 : 130);
            int left = thumbs ? 312 : (checkbox || badge ? 100 : 28);
            button.GetComponentInChildren<Text>().rectTransform.Stretch(left, 4, 104, 4);

            // Favorite star on the right.
            var star = UiFactory.IconButton(button.transform, Icons.Get(entry.favorite ? "star-on" : "star-off"), null, Role.Clear,
                entry.favorite ? Role.Accent : Role.Secondary, 48);
            star.onClick.AddListener(() =>
            {
                var e = _store.Find(path) ?? (local && File.Exists(path) ? _store.GetOrCreate(path, name, "local", entry.sizeBytes) : entry);
                e.favorite = !e.favorite;
                _store.MarkDirty();
                star.SetIcon(Icons.Get(e.favorite ? "star-on" : "star-off"));
                star.Colored(Role.Clear, e.favorite ? Role.Accent : Role.Secondary);
                if (_view == View.Favorites && !e.favorite) RefreshKeepScroll();
            });
            var sr = (RectTransform)star.transform;
            sr.anchorMin = sr.anchorMax = sr.pivot = new Vector2(1, 0.5f);
            sr.anchoredPosition = new Vector2(-12, 0); sr.sizeDelta = new Vector2(84, 84);

            RectTransform corner;   // where the check box and the error badge go
            if (thumbs)
            {
                // Thumbnail clipped to rounded corners by a mask.
                var frame = UiFactory.Box("ThumbFrame", button.transform, Color.white);
                frame.sprite = Sprites.Round; frame.type = Image.Type.Sliced; frame.raycastTarget = false;
                frame.gameObject.AddComponent<Mask>().showMaskGraphic = false;
                var r = frame.rectTransform;
                r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 0.5f);
                r.anchoredPosition = new Vector2(14, 0);
                r.sizeDelta = new Vector2(272, 153);
                var image = UiFactory.Rect("Thumb", frame.transform).gameObject.AddComponent<RawImage>();
                image.rectTransform.Stretch();
                image.color = Color.black;
                image.raycastTarget = false;
                corner = r;
                // Unplayed files get a throwaway entry until the thumbnail or playback stores one.
                var stored = _store.Find(entry.key) ?? (File.Exists(entry.key)
                    ? _store.GetOrCreate(entry.key, name, entry.sourceType, entry.sizeBytes) : entry);
                _thumbs.Request(stored, file =>
                {
                    if (!image) return;
                    var texture = new Texture2D(2, 2);
                    texture.LoadImage(File.ReadAllBytes(file));
                    _thumbTextures.Add(texture);
                    image.texture = texture;
                    image.color = Color.white;
                });
                if (badge) Badge(frame.transform, new Vector2(1, 0), new Vector2(-12, 12));
                if (checkbox) _checks[path] = Checkbox(frame.transform, new Vector2(0, 1), new Vector2(12, -12), _selected.Contains(path));
            }
            else
            {
                if (badge) Badge(button.transform, new Vector2(0, 0.5f), new Vector2(18, 0));
                if (checkbox) _checks[path] = Checkbox(button.transform, new Vector2(0, 0.5f), new Vector2(18, 0), _selected.Contains(path));
            }
        }

        /// Red exclamation mark on a white disc: the last attempt to play this file failed.
        static void Badge(Transform parent, Vector2 anchor, Vector2 offset)
        {
            var disc = UiFactory.Box("ErrorBadge", parent, Color.white);
            disc.sprite = Sprites.Pill; disc.type = Image.Type.Sliced; disc.pixelsPerUnitMultiplier = 50f / 28f; disc.raycastTarget = false;
            var r = disc.rectTransform;
            r.anchorMin = r.anchorMax = r.pivot = anchor;
            r.anchoredPosition = offset; r.sizeDelta = new Vector2(56, 56);
            var mark = UiFactory.Icon(disc.transform, Icons.Get("bang"));
            Theme.Pin(mark, new Color(0.86f, 0.12f, 0.12f));
            mark.rectTransform.Stretch(2, 2, 2, 2);
        }

        /// A round tick box on a white disc, filled blue when ticked.
        static Image Checkbox(Transform parent, Vector2 anchor, Vector2 offset, bool on)
        {
            var disc = UiFactory.Box("Check", parent, Color.white);
            disc.sprite = Sprites.Pill; disc.type = Image.Type.Sliced; disc.pixelsPerUnitMultiplier = 50f / 26f; disc.raycastTarget = false;
            var r = disc.rectTransform;
            r.anchorMin = r.anchorMax = r.pivot = anchor;
            r.anchoredPosition = offset; r.sizeDelta = new Vector2(52, 52);
            var mark = UiFactory.Icon(disc.transform, Icons.Get(on ? "check-on" : "radio-off"));
            Theme.Pin(mark, on ? new Color(0f, 0.48f, 1f) : new Color(0.55f, 0.55f, 0.6f));
            mark.rectTransform.Stretch(0, 0, 0, 0);
            return mark;
        }

        // ---------- Favorites, selecting, moving and deleting ----------

        /// Called by each list when it is shown. Selection belongs to one list; leaving it clears the ticks.
        void Arrive(View view, string scope)
        {
            _view = view;
            var id = view + ":" + scope;
            if (id != _scope) { _scope = id; _selected.Clear(); }
            UpdateSelectUi();
        }

        void UpdateSelectUi()
        {
            bool canSelect = !(_view == View.Folders && _folder == null);
            if (!canSelect) _selecting = false;
            _selectButton.gameObject.SetActive(canSelect);
            _selectButton.SetText(_selecting ? (_selected.Count > 0 ? "Done (" + _selected.Count + ")" : "Done") : "Select");
            _selectBar.gameObject.SetActive(_selecting);
            bool any = _selected.Count > 0;
            _barFavorite.SetEnabled(any); _barMove.SetEnabled(any); _barDelete.SetEnabled(any);
        }

        void ToggleSelectMode()
        {
            _selecting = !_selecting;
            if (!_selecting) _selected.Clear();
            RefreshKeepScroll();
        }

        void ToggleSelected(string path)
        {
            if (!_selected.Remove(path)) _selected.Add(path);
            if (_checks.TryGetValue(path, out var mark) && mark)
            {
                bool on = _selected.Contains(path);
                mark.sprite = Icons.Get(on ? "check-on" : "radio-off");
                Theme.Pin(mark, on ? new Color(0f, 0.48f, 1f) : new Color(0.55f, 0.55f, 0.6f));
            }
            UpdateSelectUi();
        }

        void RefreshCurrent()
        {
            if (_view == View.Favorites) ShowFavorites();
            else if (_view == View.Recent) ShowRecent();
            else Refresh();
        }

        void RefreshKeepScroll()
        {
            var scroll = _list.GetComponentInParent<ScrollRect>();
            float position = scroll ? scroll.verticalNormalizedPosition : 1;
            RefreshCurrent();
            if (!scroll) return;
            Canvas.ForceUpdateCanvases();
            scroll.verticalNormalizedPosition = position;
        }

        void ShowFavorites()
        {
            ClearList();
            _path.text = "Favorites";
            _tabs.Set(1);
            _upButton.SetEnabled(false);
            Arrive(View.Favorites, "favorites");
            var favorites = _store.Entries.Where(e => e.favorite && (e.sourceType != "local" || File.Exists(e.key)))
                .OrderBy(e => e.displayName, StringComparer.OrdinalIgnoreCase).ToList();
            if (favorites.Count == 0) Note("No favorites yet.\nTap the star on a video to add it here.");
            foreach (var e in favorites)
            {
                var entry = e;
                MediaRow(entry.displayName, entry, () => Play(entry.key, entry.displayName, entry.sourceType));
            }
        }

        void FavoriteSelected()
        {
            var entries = _selected.Where(File.Exists)
                .Select(p => _store.Find(p) ?? _store.GetOrCreate(p, Path.GetFileName(p), "local", new FileInfo(p).Length)).ToList();
            bool allFavorite = entries.All(e => e.favorite);
            foreach (var e in entries) e.favorite = !allFavorite;
            _store.MarkDirty();
            Toast(allFavorite ? "Removed from favorites" : "Added to favorites");
            RefreshKeepScroll();
        }

        void ConfirmDelete()
        {
            int n = _selected.Count;
            var overlay = Overlay("Delete " + n + (n == 1 ? " video?" : " videos?"));
            UiFactory.Label(overlay, "The " + (n == 1 ? "file is" : "files are") + " deleted from the phone for good. This cannot be undone.", 32)
                .Secondary().Size(height: 200);
            var row = UiFactory.Row(overlay, 120).transform;
            UiFactory.Button(row, "Cancel", CloseOverlay, 34).Size(flexWidth: 1);
            UiFactory.Button(row, "Delete", () => { CloseOverlay(); DeleteSelected(); }, 34).Colored(Role.Warn, Role.OnAccent).Size(flexWidth: 1);
        }

        async void DeleteSelected()
        {
            var paths = _selected.ToList();
            string error = null;
            await Task.Run(() =>
            {
                foreach (var p in paths)
                    try { File.Delete(p); } catch (Exception e) { error = e.Message; }
            });
            int deleted = 0;
            foreach (var p in paths)
            {
                if (File.Exists(p)) continue;
                deleted++;
                var entry = _store.Find(p);
                if (entry != null && !string.IsNullOrEmpty(entry.thumbPath))
                    try { File.Delete(entry.thumbPath); } catch (Exception) { }
                _store.Remove(p);
            }
            _selected.Clear();
            RecountFoldersOf(paths);
            Toast(error == null ? "Deleted " + deleted + (deleted == 1 ? " video" : " videos") : "Deleted " + deleted + ". Error: " + error);
            RefreshCurrent();
        }

        /// Chooser for where to move the selected videos: the added directories, then their subfolders.
        void ShowMoveChooser(string folder)
        {
            int n = _selected.Count;
            var overlay = Overlay("Move " + n + (n == 1 ? " video to" : " videos to"));
            if (folder != null)
            {
                UiFactory.Label(overlay, folder, 26).Secondary().Size(height: 50);
                UiFactory.Button(overlay, "Move here", () => { CloseOverlay(); MoveSelected(folder); }, 34).Primary().Size(height: 110);
            }
            var list = UiFactory.ScrollList(overlay);
            if (folder == null)
            {
                var roots = _store.Settings.libraryFolders;
                if (roots.Count == 0) UiFactory.Label(list, "Add a directory first.", 32, TextAnchor.MiddleCenter).Secondary().Size(height: 140);
                foreach (var f in roots.ToList())
                {
                    var root = f.path;
                    var label = Path.GetFileName(root.TrimEnd('/'));
                    UiFactory.Button(list, label + "\n" + Small(root), () => ShowMoveChooser(root), 34, TextAnchor.MiddleLeft, Role.Card)
                        .Rich().Size(height: 130);
                }
                return;
            }
            bool isRoot = _store.Settings.libraryFolders.Any(f => f.path == folder);
            var parent = isRoot ? null : Path.GetDirectoryName(folder);
            UiFactory.Button(list, isRoot ? "All directories" : "Up one level", () => ShowMoveChooser(parent), 32, TextAnchor.MiddleLeft, Role.Card)
                .Size(height: 100);
            List<BrowseItem> items;
            try { items = FileBrowser.List(folder).Where(i => i.IsFolder).ToList(); }
            catch (Exception e) { UiFactory.Label(list, "Cannot read this folder: " + e.Message, 30).Secondary(); return; }
            foreach (var item in items)
            {
                var sub = item.Path;
                UiFactory.Button(list, item.Name, () => ShowMoveChooser(sub), 32, TextAnchor.MiddleLeft, Role.Card).Size(height: 100);
            }
        }

        async void MoveSelected(string destination)
        {
            var paths = _selected.Where(p => File.Exists(p) && Path.GetDirectoryName(p) != destination.TrimEnd('/')).ToList();
            if (paths.Count == 0) { Toast("Those videos are already in that folder."); return; }
            long total = 0;
            foreach (var p in paths) try { total += new FileInfo(p).Length; } catch (Exception) { }
            _moveTotal = total; _moveDone = 0; _moveCancel = false; _moveCount = paths.Count; _moveIndex = 0;
            _moveSpeed = 0; _moveSampleT = Time.unscaledTime; _moveSampleBytes = 0;
            _moving = true;
            var screen = BuildMoveScreen();

            int moved = 0;
            string error = null;
            for (int i = 0; i < paths.Count && !_moveCancel; i++)
            {
                var source = paths[i];
                _moveIndex = i + 1;
                _moveFile = Path.GetFileName(source);
                var target = FileBrowser.UniquePath(destination, Path.GetFileName(source));
                try
                {
                    await Task.Run(() => MoveFile(source, target));
                    _store.Rename(source, target);
                    moved++;
                }
                catch (OperationCanceledException) { break; }
                catch (Exception e) { error = e.Message; }
            }
            _moving = false;
            if (_overlay == screen) CloseOverlay();
            _selected.Clear();
            RecountFoldersOf(paths.Concat(new[] { destination + "/x" }));
            var done = "Moved " + moved + (moved == 1 ? " video" : " videos");
            Toast(_moveCancel ? done + " (cancelled)" : error == null ? done : done + ". Error: " + error);
            RefreshCurrent();
        }

        RectTransform BuildMoveScreen()
        {
            var screen = Overlay("Moving videos", false);
            UiFactory.Label(screen, "", 10).Size(height: 20);
            _moveName = UiFactory.Label(screen, "", 34).Bold();
            _moveName.Size(height: 130);
            _moveBar = UiFactory.ProgressBar(screen, 28);
            _moveLine1 = UiFactory.Label(screen, "", 32, TextAnchor.MiddleCenter);
            _moveLine1.Size(height: 70);
            _moveLine2 = UiFactory.Label(screen, "", 30, TextAnchor.MiddleCenter).Secondary();
            _moveLine2.Size(height: 60);
            UiFactory.Label(screen, "Keep this screen open. Moves between the phone and an SD card copy the file first, which takes a while for big videos.", 26)
                .Secondary().Size(height: 130);
            Button cancel = null;
            cancel = UiFactory.Button(screen, "Cancel move", () => { _moveCancel = true; cancel.SetText("Cancelling..."); }, 34).Colored(Role.Fill, Role.Warn);
            cancel.Size(height: 120);
            UpdateMoveScreen();
            return screen;
        }

        void UpdateMoveScreen()
        {
            if (!_moving || !_moveLine1) return;
            long done = System.Threading.Interlocked.Read(ref _moveDone);
            float now = Time.unscaledTime, dt = now - _moveSampleT;
            if (dt >= 0.5f)
            {
                float instant = (done - _moveSampleBytes) / dt;
                _moveSpeed = _moveSpeed > 0 ? _moveSpeed * 0.7f + instant * 0.3f : instant;
                _moveSampleT = now; _moveSampleBytes = done;
            }
            float fraction = _moveTotal > 0 ? (float)done / _moveTotal : 0;
            _moveBar.SetProgress(fraction);
            _moveName.text = "File " + _moveIndex + " of " + _moveCount + "\n" + _moveFile;
            _moveLine1.text = FormatSize(done) + " of " + FormatSize(_moveTotal) + "  -  " + Mathf.RoundToInt(fraction * 100) + "%";
            _moveLine2.text = _moveSpeed > 1024
                ? FormatSize((long)_moveSpeed) + "/s  -  about " + Clock((_moveTotal - done) / _moveSpeed) + " left"
                : "Working...";
        }

        /// "/storage/emulated/0" for internal storage, "/storage/ABCD-1234" for an SD card or USB drive.
        static string VolumeOf(string path)
        {
            if (path.StartsWith("/sdcard/")) path = "/storage/emulated/0/" + path.Substring(8);
            var parts = path.Split('/');
            if (parts.Length > 3 && parts[1] == "storage") return parts[2] == "emulated" && parts.Length > 4 ? "/storage/emulated/" + parts[3] : "/storage/" + parts[2];
            return parts.Length > 1 ? "/" + parts[1] : "/";
        }

        /// On the same storage a move is just a rename. Between the phone and an SD card the system would copy the
        /// whole file in one blocking step, so copy it here instead, a piece at a time, to be able to show progress.
        void MoveFile(string source, string target)
        {
            long size = new FileInfo(source).Length;
            if (VolumeOf(source) == VolumeOf(target))
            {
                File.Move(source, target);
                System.Threading.Interlocked.Add(ref _moveDone, size);
                return;
            }

            long before = System.Threading.Interlocked.Read(ref _moveDone);
            try
            {
                using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 20))
                using (var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
                {
                    var buffer = new byte[1 << 20];
                    int n;
                    while ((n = input.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        if (_moveCancel) throw new OperationCanceledException();
                        output.Write(buffer, 0, n);
                        System.Threading.Interlocked.Add(ref _moveDone, n);
                    }
                }
                File.Delete(source);
            }
            catch (Exception)
            {
                try { if (File.Exists(source)) File.Delete(target); } catch (Exception) { }
                System.Threading.Interlocked.Exchange(ref _moveDone, before);
                throw;
            }
        }

        void RecountFoldersOf(IEnumerable<string> paths)
        {
            var affected = _store.Settings.libraryFolders
                .Where(f => !f.counting && paths.Any(p => p.StartsWith(f.path.TrimEnd('/') + "/"))).ToList();
            foreach (var f in affected) { f.videoCount = -1; f.totalBytes = -1; }
            CountVideos(affected);
        }

        void ShowRecent()
        {
            ClearList();
            _path.text = "Recent files and URLs";
            _tabs.Set(2);
            _upButton.SetEnabled(false);
            Arrive(View.Recent, "recent");
            var recent = _store.Entries.Where(e => e.lastPlayedAtUnixMs > 0)
                .OrderByDescending(e => e.lastPlayedAtUnixMs).Take(40).ToList();
            if (recent.Count == 0) Note("Nothing played yet.");
            foreach (var e in recent)
            {
                var entry = e;
                MediaRow(entry.displayName, entry, () => Play(entry.key, entry.displayName, entry.sourceType));
            }
        }

        async void Play(string key, string name, string sourceType)
        {
            _thumbs.CancelPending();
            _library.gameObject.SetActive(false);
            _playerView.gameObject.SetActive(true);
            _title.text = name;
            _restartUntil = 0;
            LoadPlaylist(key, sourceType);
            await _player.Open(key, name, sourceType);
            UpdateLabels();   // also when it could not open, so the favorite star matches this file
        }

        /// Next and previous move through the videos in the same folder, in the order the library lists them.
        void LoadPlaylist(string key, string sourceType)
        {
            _playlist = new List<string>();
            if (sourceType == "local")
            {
                try
                {
                    // Same scope the library counts: the added folder holding the file, including subfolders.
                    var root = _store.Settings.libraryFolders.Select(f => f.path)
                        .Where(p => key.StartsWith(p.TrimEnd('/') + "/")).OrderByDescending(p => p.Length).FirstOrDefault()
                        ?? Path.GetDirectoryName(key);
                    AddVideos(root, _playlist);
                }
                catch (Exception e) { Debug.LogWarning("Cannot list folder for next/previous: " + e.Message); }
            }
            _playIndex = _playlist.IndexOf(key);
            if (_prevButton) _prevButton.SetEnabled(_playIndex > 0);
            if (_nextButton) _nextButton.SetEnabled(_playIndex >= 0 && _playIndex < _playlist.Count - 1);
        }

        static void AddVideos(string folder, List<string> into)
        {
            foreach (var item in FileBrowser.List(folder))
            {
                if (item.IsFolder) { try { AddVideos(item.Path, into); } catch (Exception) { } }
                else into.Add(item.Path);
            }
        }

        float _lastStepAt = -10;

        void PlayRelative(int step)
        {
            // One finger arrives as two pointers and clicks twice; ignore the echo.
            if (Time.unscaledTime - _lastStepAt < 0.5f) return;
            _lastStepAt = Time.unscaledTime;
            int target = _playIndex + step;
            if (_playIndex < 0 || target < 0 || target >= _playlist.Count) return;
            var path = _playlist[target];
            Play(path, Path.GetFileName(path), "local");
        }

        void UpdateGlassesStatus()
        {
            if (Time.unscaledTime < _glassesPollAt) return;
            _glassesPollAt = Time.unscaledTime + 1f;
            GlassesMode.Poll();
            WatchGlassesChange();
            // First launch after install: ask the launcher once to put the app on the home screen.
            if (Time.unscaledTime > 3f && PlayerPrefs.GetInt("shortcutAsked", 0) == 0)
            {
                PlayerPrefs.SetInt("shortcutAsked", 1);
                PlayerPrefs.Save();
                PhoneDevice.AddHomeShortcut();
            }
            if (_store.Settings.uploadEnabled) UpdateUploadText();   // the address can change
            if (Theme.Refresh() && _library.gameObject.activeSelf && _overlay == null) Refresh();
            var text = GlassesMode.Describe();
            var role = GlassesMode.Current == GlassesMode.State.Full3D ? Role.Good : Role.Warn;
            foreach (var label in new[] { _libraryGlasses, _playerGlasses })
            {
                if (!label) continue;
                label.text = text;
                Theme.Use(label, role);
            }
        }

        // The XR session is built once at startup. If the glasses are plugged in or switched between 2D and
        // full 3D afterwards, the glasses show a mirror of the phone instead of video until the app restarts,
        // so do that restart automatically.
        GlassesMode.State? _glassesBaseline;
        int _glassesChangedPolls;

        void WatchGlassesChange()
        {
            var now = GlassesMode.Current;
            if (_glassesBaseline == null) { _glassesBaseline = now; return; }
            if (now == _glassesBaseline || now == GlassesMode.State.NoGlasses)
            {
                _glassesChangedPolls = 0;
                if (now == GlassesMode.State.NoGlasses) _glassesBaseline = now;
                return;
            }
            if (++_glassesChangedPolls < 2) return;   // wait until the new mode has settled
            Debug.Log("VrPlayer glasses changed " + _glassesBaseline + " -> " + now + ", restarting the app");
            _hud.Show("Glasses changed - restarting");
            _player.SaveNow();
            _store.Flush();
            PhoneDevice.Restart();
        }

        void OnOpened()
        {
            if (GlassesMode.Current == GlassesMode.State.TwoD) _hud.Show("Glasses are in 2D mode - switch to full 3D");
            UpdateLabels();
            if (_player.ResumedFromMs > 0) _restartUntil = Time.unscaledTime + 5;
            _hud.Show(_player.Preset.Label);
        }

        // ---------- Player ----------

        void BuildPlayer()
        {
            _playerView = UiFactory.Rect("Player", _root).Stretch();
            UiFactory.Column(_playerView);

            var top = UiFactory.Row(_playerView, 100).transform;
            UiFactory.IconButton(top, Icons.Get("back"), () => { _player.Close(); ShowLibrary(); }, Role.Fill, Role.Text, 44).Size(width: 110);
            _title = UiFactory.Label(top, "", 30).Bold();
            _title.Size(flexWidth: 1);
            _favoriteButton = UiFactory.IconButton(top, Icons.Get("star-off"), ToggleFavorite, Role.Fill, Role.Secondary, 52);
            _favoriteButton.Size(width: 110);
            _formatButton = UiFactory.Button(top, "Format", ShowFormats, 28);
            _formatButton.Size(width: 260);

            _playerGlasses = UiFactory.Label(_playerView, "", 26);
            _playerGlasses.Size(height: 40);

            var pad = UiFactory.Box("TouchPad", _playerView, Role.Card, Sprites.Round);
            pad.Size(flexHeight: 1).minHeight = 240;
            var touch = pad.gameObject.AddComponent<TouchPad>();
            var hint = _hint = UiFactory.Label(pad.transform, HintText, 30, TextAnchor.MiddleCenter).Secondary();
            hint.rectTransform.Stretch(24, 0, 24, 0);
            // Floats over the pad so showing it never changes the layout of the controls below.
            _restartButton = UiFactory.Button(pad.transform, "Restart from the beginning", () => { _player.SeekTo(0); _restartUntil = 0; }, 30).Primary();
            _restartButton.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            var rr = (RectTransform)_restartButton.transform;
            rr.anchorMin = new Vector2(0.05f, 0); rr.anchorMax = new Vector2(0.95f, 0);
            rr.pivot = new Vector2(0.5f, 0); rr.anchoredPosition = new Vector2(0, 16); rr.sizeDelta = new Vector2(0, 90);
            _restartButton.gameObject.SetActive(false);
            touch.Dragged += OnDrag;
            touch.Pinched += f => { _screen.Zoom *= f; UpdateLabels(); _hud.Show("Zoom " + _screen.Zoom.ToString("0.0") + "x"); };
            touch.DoubleTapped += Recenter;
            touch.LongPressed += ShowFormats;

            // Picture options.
            var card = UiFactory.Group(_playerView);
            var filterRow = UiFactory.FormRow(card, "Filter", 160);
            _filterSeg = UiFactory.Segmented(filterRow, VideoScreen.FilterNames,
                new[] { Icons.Get("filter-bilinear"), Icons.Get("filter-smooth"), Icons.Get("filter-sharp") }, SetFilter, 136);
            UiFactory.Separator(card);
            var zoomRow = UiFactory.FormRow(card, "Zoom", 108);
            _zoomSeg = UiFactory.Segmented(zoomRow, new[] { "0.5x", "0.8x", "1.0x" }, null, SetZoomChoice, 84);

            var tracking = UiFactory.Row(_playerView, 100).transform;
            _trackingSwitch = UiFactory.ToggleRow(tracking, "Head tracking", _screen.HeadTracking, SetTracking, 100);
            UiFactory.Button(tracking, "Recenter", Recenter, 30).Size(width: 270);

            _time = UiFactory.Label(_playerView, "", 30, TextAnchor.MiddleCenter).Secondary();
            _time.Size(height: 46);
            _seek = UiFactory.Slider(_playerView);
            _seek.Size(height: 80);
            _seek.onValueChanged.AddListener(v => { if (!_updatingSlider) _scrubbing = true; });

            var transport = UiFactory.Row(_playerView, 130).transform;
            _prevButton = UiFactory.IconButton(transport, Icons.Get("prev"), () => PlayRelative(-1));
            _prevButton.Size(flexWidth: 1);
            UiFactory.Button(transport, "-10 s", () => Skip(-10000), 32).Size(flexWidth: 1);
            _playButton = UiFactory.IconButton(transport, Icons.Get("play"), () => _player.TogglePlay(), Role.Accent, Role.OnAccent, 64);
            _playButton.Size(flexWidth: 1.5f);
            UiFactory.Button(transport, "+10 s", () => Skip(10000), 32).Size(flexWidth: 1);
            _nextButton = UiFactory.IconButton(transport, Icons.Get("next"), () => PlayRelative(1));
            _nextButton.Size(flexWidth: 1);
        }

        static string HintText =>
            "Drag to look around\nPinch to zoom\nDouble-tap to recenter\nLong-press for formats\n\n" + Version;

        void OnDrag(Vector2 delta)
        {
            // Full-width swipe = 90 degrees at 1x zoom; finer when zoomed in.
            float degrees = 90f * _store.Settings.dragSensitivity / _screen.Zoom;
            _screen.Yaw -= delta.x * degrees;
            _screen.Pitch -= delta.y * degrees;
        }

        void Recenter()
        {
            _screen.Recenter();
            _hud.Show("Recentered");
            _player.SaveNow();
        }

        void ToggleFavorite()
        {
            var entry = _player.Entry;
            if (entry == null) return;
            entry.favorite = !entry.favorite;
            _store.MarkDirty();
            UpdateLabels();
            _hud.Show(entry.favorite ? "Added to favorites" : "Removed from favorites");
        }

        void SetTracking(bool on)
        {
            _screen.HeadTracking = on;
            if (on) _screen.Recenter();
            UpdateLabels();
            _player.SaveNow();
        }

        void SetFilter(int index)
        {
            var s = _store.Settings;
            s.videoFilter = index;
            VideoScreen.SetFilter(index);
            _store.MarkDirty();
            UpdateLabels();
            _hud.Show("Filter: " + VideoScreen.FilterNames[index]);
        }

        void SetZoomChoice(int index)
        {
            _screen.Zoom = ZoomChoices[index];
            UpdateLabels();
            _hud.Show("Zoom " + ZoomChoices[index].ToString("0.0") + "x");
            _player.SaveNow();
        }

        void Skip(long delta)
        {
            _player.SeekTo(_player.PositionMs + delta);
            _hud.Show(Time2Text(_player.PositionMs));
        }

        void UpdateLabels()
        {
            _formatButton.SetText(_player.Preset.Label);
            bool favorite = _player.Entry != null && _player.Entry.favorite;
            _favoriteButton.SetIcon(Icons.Get(favorite ? "star-on" : "star-off"));
            _favoriteButton.Colored(Role.Fill, favorite ? Role.Accent : Role.Secondary);
            _filterSeg.Set(_store.Settings.videoFilter);
            _trackingSwitch.Set(_screen.HeadTracking);
            int zoom = -1;
            for (int i = 0; i < ZoomChoices.Length; i++) if (Mathf.Abs(_screen.Zoom - ZoomChoices[i]) < 0.02f) zoom = i;
            _zoomSeg.Set(zoom);
        }

        public static string Time2Text(long ms)
        {
            var t = TimeSpan.FromMilliseconds(ms);
            return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");
        }

        // ---------- Overlays ----------

        RectTransform Overlay(string title, bool closable = true)
        {
            CloseOverlay();
            var box = UiFactory.Box("Overlay", _root, Role.Background);
            _overlay = box.rectTransform.Stretch();
            UiFactory.Column(_overlay);
            var header = UiFactory.Row(_overlay, 100).transform;
            UiFactory.Label(header, title, 48).Bold().Size(flexWidth: 1);
            if (closable) UiFactory.Button(header, "Done", CloseOverlay, 34).Flat().Size(width: 200);
            return _overlay;
        }

        void CloseOverlay()
        {
            if (_overlay) Destroy(_overlay.gameObject);
            _overlay = null;
        }

        void ShowFormats()
        {
            var list = UiFactory.ScrollList(Overlay("Format"));
            foreach (var p in FormatPresets.All)
            {
                var preset = p;
                var button = UiFactory.Button(list, preset.Label, () =>
                {
                    _player.SetFormat(preset);
                    UpdateLabels();
                    _hud.Show(preset.Label);
                    CloseOverlay();
                });
                button.Size(height: 100);
                if (preset == _player.Preset) button.Primary();
            }
        }

        void ShowUrlDialog()
        {
            var overlay = Overlay("Play a URL");
            var box = UiFactory.Box("Input", overlay, Role.Card, Sprites.Round);
            box.Size(height: 110);
            var input = box.gameObject.AddComponent<InputField>();
            var text = UiFactory.Label(box.transform, "", 30);
            text.rectTransform.Stretch(16, 8, 16, 8);
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.raycastTarget = false;
            input.textComponent = text;
            box.gameObject.AddComponent<RectMask2D>();

            var row = UiFactory.Row(overlay, 110).transform;
            UiFactory.Button(row, "Paste", () => input.text = (GUIUtility.systemCopyBuffer ?? "").Trim()).Size(flexWidth: 1);
            UiFactory.Button(row, "Play", () => PlayUrl(input.text)).Primary().Size(flexWidth: 1);

            var list = UiFactory.ScrollList(overlay);
            foreach (var e in _store.Entries.Where(e => e.sourceType == "url").OrderByDescending(e => e.lastPlayedAtUnixMs).ToList())
            {
                var entry = e;
                var item = UiFactory.Row(list, 100).transform;
                UiFactory.Button(item, entry.key, () => PlayUrl(entry.key), 26, TextAnchor.MiddleLeft, Role.Card).Size(flexWidth: 1);
                UiFactory.Button(item, "X", () => { _store.Remove(entry.key); ShowUrlDialog(); }).Size(width: 100);
            }
        }

        void PlayUrl(string url)
        {
            url = (url ?? "").Trim();
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
            {
                Toast("Enter an http or https URL.");
                return;
            }
            CloseOverlay();
            var name = Path.GetFileName(Uri.UnescapeDataString(uri.AbsolutePath));
            Play(url, string.IsNullOrEmpty(name) ? uri.Host : name, "url");
        }

        void ShowSettings()
        {
            var overlay = Overlay("Settings");
            var s = _store.Settings;
            var list = UiFactory.ScrollList(overlay);

            UiFactory.SectionLabel(list, "  APPEARANCE");
            var look = UiFactory.Group(list);
            var themeRow = UiFactory.FormRow(look, "Theme", 112);
            Segmented themeSeg = null;
            themeSeg = UiFactory.Segmented(themeRow, new[] { "System", "Light", "Dark" }, null, i =>
            {
                s.theme = i;
                _store.MarkDirty();
                Theme.SetMode((ThemeMode)i);
                themeSeg.Set(i);
            }, 84);
            themeSeg.Set(s.theme);

            UiFactory.SectionLabel(list, "  PLAYBACK");
            var play = UiFactory.Group(list);
            UiFactory.ToggleRow(play, "Resume where I left off", s.autoResume, v => { s.autoResume = v; _store.MarkDirty(); });
            UiFactory.Separator(play);
            UiFactory.ToggleRow(play, "Head tracking for new files", s.headTracking, v => { s.headTracking = v; _store.MarkDirty(); });
            UiFactory.Separator(play);
            UiFactory.ToggleRow(play, "Show thumbnails", s.showThumbnails, v => { s.showThumbnails = v; _store.MarkDirty(); });
            UiFactory.Separator(play);
            var speedRow = UiFactory.FormRow(play, "Drag speed", 112);
            var speeds = new[] { 0.5f, 1f, 1.5f, 2f };
            Segmented speedSeg = null;
            speedSeg = UiFactory.Segmented(speedRow, new[] { "0.5x", "1x", "1.5x", "2x" }, null, i =>
            {
                s.dragSensitivity = speeds[i];
                _store.MarkDirty();
                speedSeg.Set(i);
            }, 84);
            int nearest = 0;
            for (int i = 1; i < speeds.Length; i++)
                if (Mathf.Abs(speeds[i] - s.dragSensitivity) < Mathf.Abs(speeds[nearest] - s.dragSensitivity)) nearest = i;
            speedSeg.Set(nearest);

            UiFactory.SectionLabel(list, "  UPLOAD FROM COMPUTER");
            var upload = UiFactory.Group(list);
            UiFactory.ToggleRow(upload, "Browser upload page", s.uploadEnabled, v => { s.uploadEnabled = v; _store.MarkDirty(); ApplyUpload(); });
            UiFactory.Separator(upload);
            _uploadInfo = UiFactory.InfoRow(upload, "");
            UiFactory.Separator(upload);
            UiFactory.ActionRow(upload, "New access code", () =>
            {
                s.uploadKey = UploadServer.NewKey();
                _store.MarkDirty();
                _upload.Stop();
                ApplyUpload();
                Toast("New access code. Old links no longer work.");
            });
            UpdateUploadText();

            UiFactory.SectionLabel(list, "  LIBRARY");
            var library = UiFactory.Group(list);
            UiFactory.ActionRow(library, "Add to home screen", () =>
            {
                if (!PhoneDevice.AddHomeShortcut()) Toast("This launcher does not allow adding shortcuts.");
            });
            UiFactory.Separator(library);
            var exportPath = Application.platform == RuntimePlatform.Android
                ? "/storage/emulated/0/Download/vrplayer-media.json"
                : Path.Combine(Application.persistentDataPath, "vrplayer-media.json");
            UiFactory.ActionRow(library, "Export history to Download", () =>
            {
                try { File.WriteAllText(exportPath, _store.ToJson()); Toast("Exported to " + exportPath); }
                catch (Exception e) { Toast("Export failed: " + e.Message); }
            });
            UiFactory.Separator(library);
            UiFactory.ActionRow(library, "Import history from Download", () =>
            {
                try { Toast("Imported " + _store.Merge(File.ReadAllText(exportPath), false) + " entries"); }
                catch (Exception e) { Toast("Import failed: " + e.Message); }
            });
        }

        // ---------- Frame ----------

        void Update()
        {
            FitScreen();
            LogTouches();
            UpdateGlassesStatus();
            UpdateMoveScreen();
            while (_upload.Received.TryDequeue(out var received)) OnUploaded(received);
            if (_toast && _toast.text.Length > 0 && Time.unscaledTime > _toastUntil) _toast.text = "";
            // Android back button.
            if (UnityEngine.InputSystem.Keyboard.current?.escapeKey.wasPressedThisFrame == true)
            {
                if (_overlay) CloseOverlay();
                else if (_playerView.gameObject.activeSelf) { _player.Close(); ShowLibrary(); }
                else Up();
            }
            if (!_playerView.gameObject.activeSelf) return;

            // A file that cannot play replaces the usage hint with the reason.
            var problem = _player.Problem;
            _hint.text = problem ?? HintText;
            Theme.Use(_hint, problem != null ? Role.Warn : Role.Secondary);
            _restartButton.gameObject.SetActive(Time.unscaledTime < _restartUntil);
            if (_player.IsPlaying != _wasPlaying || _playButton.transform.Find("Icon").GetComponent<Image>().sprite == null)
            {
                _wasPlaying = _player.IsPlaying;
                _playButton.SetIcon(Icons.Get(_wasPlaying ? "pause" : "play"));
            }
            long duration = _player.DurationMs, position = _player.PositionMs;

            // Seek once the finger lifts, not on every slider change.
            var pointer = UnityEngine.InputSystem.Pointer.current;
            if (_scrubbing && (pointer == null || !pointer.press.isPressed))
            {
                _scrubbing = false;
                _player.SeekTo((long)(_seek.value * duration));
                position = _player.PositionMs;
            }
            if (_scrubbing) position = (long)(_seek.value * duration);
            else
            {
                _updatingSlider = true;
                _seek.value = duration > 0 ? (float)position / duration : 0;
                _updatingSlider = false;
            }
            _time.text = _player.Ready ? Time2Text(position) + " / " + Time2Text(duration)
                : problem != null ? "Cannot play this file" : "Opening...";
        }

        // Coming back from the "All files access" settings page.
        void OnApplicationFocus(bool focus)
        {
            Debug.Log("VrPlayer focus " + focus);
            if (focus && _library && _library.gameObject.activeSelf && _path.text == "My directories") Refresh();
        }
    }
}
