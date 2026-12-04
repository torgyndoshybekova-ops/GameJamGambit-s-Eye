using UnityEngine;

namespace Horse.Gameplay.Descent
{
    /// <summary>
    /// Resources/DescentKit.asset: assets the code-built descent needs in a player build.
    /// Written by Tools > Gambit's Eye > Wire descent kit (also run by the jam checks).
    /// </summary>
    public sealed class DescentKit : ScriptableObject
    {
        public const string ResourcePath = "DescentKit";

        public Shader descentShader;
        public GameObject eyeModel, heartModel;
        public AudioClip descentCue;
        public Material wallBasalt, floorBasalt, lavaCrackBed, bronzeMeander;

        internal bool HasBoardMaterials => wallBasalt && floorBasalt && lavaCrackBed && bronzeMeander;

        static DescentKit cached;

        public static DescentKit Load() => cached ? cached : cached = Resources.Load<DescentKit>(ResourcePath);
    }
}
