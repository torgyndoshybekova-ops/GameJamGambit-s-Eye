using Horse.Core;
using UnityEngine;

namespace Horse.Gameplay.Enemies
{
    public sealed class QuicklingEnemy : PackAEnemy
    {
        public const int SpeedFeet = 120;
        public override EnemyStats Stats => new(EnemyType.Quickling, "Скокрень", 16, 10, 3, 2);
        const float Duration = .54f;
        public bool IsEvading => IsAlive && age < Duration;
        Transform wake;
        Vector3 target;
        float age, ghost;

        protected override void ResetVisual()
        {
            wake = Part("Wake");
            age = Duration;
            Model.localPosition = Vector3.zero;
            Model.localRotation = Quaternion.identity;
            wake.gameObject.SetActive(false);
        }

        protected override bool Rejects(DamageKind kind) => IsEvading;

        protected override void Turn(Cell player)
        {
            int cells = Distance(Cell, player);
            if (cells > Stats.speedCells) return;
            target = Offset(Cell, player);
            age = 0;
            wake.gameObject.SetActive(true);
            // Resolve in turn order even if rendering skips a frame mid-combo.
            for (int i = 0; i < 3; i++) Apply(PlayerEffect.Dagger);
            // A whirl of three dagger strikes: each one lands with a beat of the camera.
            if (Motion)
            {
                Motion.QueueImpact(.17f, .035f, .035f);
                Motion.QueueImpact(.26f, .035f, .04f);
                Motion.QueueImpact(.35f, .07f, .065f);
            }
        }

        public override void TickVisuals(float dt)
        {
            if (Motion) Motion.HoldFacing = IsEvading;
            if (!IsEvading) return;
            age = Mathf.Min(Duration, age + dt);
            // Strobing afterimages while it darts in and out.
            ghost += dt;
            if (Motion && ghost >= .05f && age < .45f)
            {
                ghost = 0;
                Motion.Afterimage(.14f);
            }
            float dash = Ease(age / .12f) * (1 - Ease((age - .39f) / .15f));
            float combo = Mathf.Clamp01((age - .12f) / .27f);
            float slash = Mathf.Sin(combo * 6 * Mathf.PI);
            Vector3 direction = target.sqrMagnitude > 0 ? target.normalized : Vector3.back;
            Model.localPosition = (target - direction * (.35f - .12f * slash)) * dash;
            Model.localRotation = Quaternion.Slerp(Quaternion.identity,
                Quaternion.LookRotation(-direction) * Quaternion.Euler(0, 42 * slash, 0), dash);
            wake.localScale = new Vector3(1, 1, 1 + 1.3f * Mathf.Sin(Mathf.PI * dash));
            if (age >= Duration) wake.gameObject.SetActive(false);
        }
    }
}
