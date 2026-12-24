using System;
using System.Threading.Tasks;
using UnityEngine;

namespace VrPlayer
{
    public struct VideoInfo { public int Width, Height; public long DurationMs; }

    public interface IVideoBackend : IDisposable
    {
        Task<VideoInfo> Open(string uriOrPath, long startPositionMs);
        void Play();
        void Pause();
        void SeekTo(long ms);
        long PositionMs { get; }
        long DurationMs { get; }
        bool IsPlaying { get; }
        Texture Texture { get; }
        event Action<string> Error;
        event Action Completed;
    }
}
