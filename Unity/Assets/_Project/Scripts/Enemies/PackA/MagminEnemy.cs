using Horse.Core;
using UnityEngine;

namespace Horse.Gameplay.Enemies
{
    public sealed class MagminEnemy : PackAEnemy
    {
        public override EnemyStats Stats => new(EnemyType.Magmin, "Магмин", 14, 9, 1, 2);
        public bool IsBurningCell(Cell cell) => IsAlive && cell == Cell;
        public bool InBlastRadius(Cell cell) => Distance(Cell, cell) <= 1;
        Transform body, cracks, burst;
        float age;
        bool bursting;

        protected override void ResetVisual()
        {
            body = Part("Body");
            cracks = Part("Embers");
            burst = Part("Burst");
            age = 0;
            bursting = false;
            body.gameObject.SetActive(true);
            burst.gameObject.SetActive(false);
            cracks.localScale = Vector3.one;
        }

        protected override bool Rejects(DamageKind kind) => kind == DamageKind.Fire;

        protected override void Land(Cell player)
        {
            if (!IsBurningCell(player)) return;
            if (Motion) Motion.Strike(Vector3.zero);
            Apply(PlayerEffect.Burn);
        }

        protected override void Defeat()
        {
            // The blast is resolved at once; the body swells first and bursts a moment later.
            if (Player.HasValue && InBlastRadius(Player.Value)) Apply(PlayerEffect.LavaBlast);
            if (Motion) Motion.Die(Erupt);
            else Erupt();
        }

        void Erupt()
        {
            if (!Model) return;
            Model.gameObject.SetActive(true);
            age = 0;
            bursting = true;
            body.gameObject.SetActive(false);
            burst.gameObject.SetActive(true);
            TickVisuals(0);
        }

        public override void TickVisuals(float dt)
        {
            if (!Model || !Model.gameObject.activeSelf) return;
            age += dt;
            if (IsAlive)
            {
                // Warn before a lethal hit: glowing fissures reach neighbouring cells.
                // The lava cracks beat like a heart.
                float radius = Player.HasValue && InBlastRadius(Player.Value) ? 2.85f : 1;
                float pulse = radius * (1 + .09f * EnemyMotion.Heartbeat(age));
                cracks.localScale = new Vector3(pulse, 1, pulse);
                return;
            }
            if (!bursting) return;
            float wave = Ease(age / .4f);
            burst.localScale = new Vector3(1 + 2 * wave, 1 + 2.1f * Mathf.Sin(wave * Mathf.PI), 1 + 2 * wave);
            cracks.localScale = new Vector3(3, 1, 3);
            if (age >= .48f) Model.gameObject.SetActive(false);
        }
    }
}
