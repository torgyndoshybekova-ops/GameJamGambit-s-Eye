using System;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using Object = UnityEngine.Object;

namespace Horse.Gameplay
{
    /// <summary>
    /// Dice hero on the board. A jump plays RollStart, RollA, RollB squeezed into the jump,
    /// then StopB (the clip for an even number of cells) and Idle.
    /// </summary>
    internal sealed class DiceHeroActor : IDisposable
    {
        public const float HopScale = .4f;
        const float ModelScale = 1f / 3.2f; // one roll cell is 3.2 model units
        const float StopSpeed = 2.6f;
        const int IdleClip = 0, StopClip = 4;

        readonly PlayableGraph graph;
        readonly AnimationMixerPlayable mixer;
        readonly AnimationClipPlayable[] clips = new AnimationClipPlayable[5];
        readonly float[] lengths = new float[5];
        int current = -1;
        float time;
        bool rolling;

        public string Key { get; }
        public Transform Root { get; }

        /// <summary>Returns null when the catalog or the hero is missing: the caller shows the old knight.</summary>
        public static DiceHeroActor Create(Transform parent, string key)
        {
            var catalog = Resources.Load<DiceHeroCatalog>("DiceHeroes");
            var entry = catalog ? catalog.Find(key) : null;
            if (entry == null || !entry.idle || !entry.rollStart || !entry.rollA || !entry.rollB || !entry.stopB)
            {
                Debug.LogWarning($"Dice hero '{key}' is not wired, using the knight.");
                return null;
            }
            return new DiceHeroActor(parent, entry);
        }

        DiceHeroActor(Transform parent, DiceHeroCatalog.Entry entry)
        {
            Key = entry.key;
            // The pivot turns, the model under it keeps the FBX rotation and its animated root.
            Root = new GameObject("DiceHero_" + Key).transform;
            Root.SetParent(parent, false);
            Root.localScale = Vector3.one * ModelScale;
            var model = Object.Instantiate(entry.model, Root, false);
            var animator = model.GetComponent<Animator>();
            if (!animator) animator = model.AddComponent<Animator>();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            graph = PlayableGraph.Create("DiceHero");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            mixer = AnimationMixerPlayable.Create(graph, clips.Length);
            var source = new[] { entry.idle, entry.rollStart, entry.rollA, entry.rollB, entry.stopB };
            for (int i = 0; i < clips.Length; i++)
            {
                clips[i] = AnimationClipPlayable.Create(graph, source[i]);
                lengths[i] = source[i].length;
                graph.Connect(clips[i], 0, mixer, i);
            }
            AnimationPlayableOutput.Create(graph, "Hero", animator).SetSourcePlayable(mixer);
            graph.Play();
            Idle();
        }

        public void Idle()
        {
            rolling = false;
            Show(IdleClip, 0);
        }

        public void BeginRoll()
        {
            rolling = true;
            Roll(0);
        }

        public void Roll(float progress)
        {
            if (!rolling) return;
            float t = Mathf.Clamp01(progress) * (lengths[1] + lengths[2] + lengths[3]);
            int clip = 1;
            while (clip < 3 && t > lengths[clip]) t -= lengths[clip++];
            Show(clip, t);
        }

        public void Land()
        {
            rolling = false;
            Show(StopClip, 0);
        }

        public void Tick(float dt)
        {
            if (rolling || dt <= 0) return;
            float next = time + dt * (current == StopClip ? StopSpeed : 1);
            if (current == StopClip && next >= lengths[StopClip]) Show(IdleClip, 0);
            else Show(current, current == IdleClip ? Mathf.Repeat(next, lengths[IdleClip]) : next);
        }

        void Show(int clip, float seconds)
        {
            if (clip != current)
            {
                for (int i = 0; i < clips.Length; i++) mixer.SetInputWeight(i, i == clip ? 1 : 0);
                current = clip;
            }
            time = Mathf.Min(seconds, lengths[clip]);
            clips[clip].SetTime(time);
            graph.Evaluate(0);
        }

        public void Dispose()
        {
            if (graph.IsValid()) graph.Destroy();
        }
    }
}
