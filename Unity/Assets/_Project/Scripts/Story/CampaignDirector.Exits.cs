using UnityEngine;
using UnityEngine.SceneManagement;

namespace Horse.Gameplay.Story
{
    /// <summary>
    /// Where the standalone campaign (StoryCampaign.unity, no Ride host listening) goes when the player backs out of
    /// hero select or finishes the ending slides: the main menu if the build has it, otherwise a new descent.
    /// Without this both left an empty screen over the shaft.
    /// </summary>
    public sealed partial class CampaignDirector
    {
        public const string MainMenuScene = "Ride";

        /// <summary>Returns true when it took the player somewhere.</summary>
        private bool LeaveStandaloneCampaign(bool restart)
        {
            if (_horseGame != null || !Application.isPlaying) return false;
            if (Application.CanStreamedLevelBeLoaded(MainMenuScene))
            {
                Save();
                SceneManager.LoadScene(MainMenuScene);
                return true;
            }
            if (restart) StartCampaign(forceRestart: true);
            else _heroSelect.Show(State);
            return true;
        }
    }
}
