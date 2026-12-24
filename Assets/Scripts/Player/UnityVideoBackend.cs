using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Video;

namespace VrPlayer
{
    /// Unity VideoPlayer into a RenderTexture.
    public sealed class UnityVideoBackend : IVideoBackend
    {
        readonly GameObject _host;
        VideoPlayer _player;
        RenderTexture _texture;
        TaskCompletionSource<VideoInfo> _opening;
        long _pendingSeek = -1;

        public event Action<string> Error;
        public event Action Completed;

        public UnityVideoBackend(GameObject host) { _host = host; }

        public Task<VideoInfo> Open(string uriOrPath, long startPositionMs)
        {
            Close();
            var opening = _opening = new TaskCompletionSource<VideoInfo>();
            _player = _host.AddComponent<VideoPlayer>();
            _player.playOnAwake = false;
            _player.source = VideoSource.Url;
            // VideoPlayer takes a plain path as-is; escaping it would break names with spaces or '#'.
            _player.url = uriOrPath;
            _player.renderMode = VideoRenderMode.RenderTexture;
            _player.aspectRatio = VideoAspectRatio.Stretch;
            _player.audioOutputMode = VideoAudioOutputMode.Direct;
            _player.isLooping = false;
            _player.errorReceived += OnError;
            _player.loopPointReached += OnEnd;
            _player.prepareCompleted += p =>
            {
                _texture = new RenderTexture((int)p.width, (int)p.height, 0, RenderTextureFormat.ARGB32)
                { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                p.targetTexture = _texture;
                if (startPositionMs > 0) p.time = startPositionMs / 1000.0;
                opening.TrySetResult(new VideoInfo { Width = (int)p.width, Height = (int)p.height, DurationMs = DurationMs });
            };
            _player.seekCompleted += _ => _pendingSeek = -1;
            _player.Prepare();
            return opening.Task;
        }

        void OnError(VideoPlayer p, string message)
        {
            _opening?.TrySetException(new Exception(message));
            Error?.Invoke(message);
        }

        void OnEnd(VideoPlayer p) => Completed?.Invoke();

        public void Play() { if (_player) _player.Play(); }
        public void Pause() { if (_player) _player.Pause(); }

        public void SeekTo(long ms)
        {
            if (!_player || !_player.isPrepared) return;
            _pendingSeek = Math.Max(0, Math.Min(ms, DurationMs));
            _player.time = _pendingSeek / 1000.0;
        }

        public long PositionMs => _pendingSeek >= 0 ? _pendingSeek : _player && _player.isPrepared ? (long)(_player.time * 1000) : 0;
        public long DurationMs => _player && _player.isPrepared ? (long)(_player.length * 1000) : 0;
        public bool IsPlaying => _player && _player.isPlaying;
        public Texture Texture => _texture;

        void Close()
        {
            _opening?.TrySetCanceled();
            _opening = null;
            _pendingSeek = -1;
            if (_player) UnityEngine.Object.Destroy(_player);
            _player = null;
            if (_texture) { _texture.Release(); UnityEngine.Object.Destroy(_texture); }
            _texture = null;
        }

        public void Dispose() => Close();
    }
}
