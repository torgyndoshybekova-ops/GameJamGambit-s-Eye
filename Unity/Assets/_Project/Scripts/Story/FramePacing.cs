using UnityEngine;

namespace Horse.Gameplay
{
    /// <summary>
    /// Frame pacing for every screen. On a PC the frame waits for the monitor (vsync, no fixed cap), so motion is even at
    /// 60, 75 or 144 Hz; a fixed 60 without vsync tears and stutters there. Phones keep the battery-friendly fixed 60.
    /// </summary>
    public static class FramePacing
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        public static void Apply()
        {
            if (Application.isMobilePlatform)
            {
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = 60;
            }
            else
            {
                QualitySettings.vSyncCount = 1;
                Application.targetFrameRate = -1;
            }
        }
    }
}
