namespace VrPlayer
{
    public static class ResumeRules
    {
        public const long RewindMs = 3000;

        public static bool IsCompleted(long positionMs, long durationMs) =>
            durationMs > 0 && positionMs > durationMs * 95 / 100;

        public static long StartPosition(long lastPositionMs, bool completed, bool autoResume) =>
            !autoResume || completed ? 0 : System.Math.Max(0, lastPositionMs - RewindMs);
    }
}
