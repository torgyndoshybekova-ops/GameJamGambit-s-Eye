using System;

namespace Horse.Gameplay
{
    /// <summary>The hero on the board. HorseGame supplies the captain from StoryState. Keys match DiceWalk_(key).fbx.</summary>
    public static class ActiveHero
    {
        public const string DefaultKey = "Fighter";
        public static Func<string> Provider;

        public static string Key
        {
            get
            {
                string key = Provider?.Invoke();
                return string.IsNullOrEmpty(key) ? DefaultKey : key;
            }
        }
    }
}
