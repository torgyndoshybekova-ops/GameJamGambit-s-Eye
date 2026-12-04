using Horse.Core;
using UnityEngine;

namespace Horse.Gameplay.Enemies
{
    public sealed class GargoyleEnemy : PackBEnemy
    {
        [SerializeField] Transform leftWing, rightWing;
        [SerializeField] GameObject eyes;
        bool awake, recovering;
        int cooldown;
        float wingAngle = 42f, wingSpeed;

        public override EnemyStats Stats => new(EnemyType.Gargoyle, "Горгулья", 15, 52, 2, 3);
        public override bool IsDisguised => IsAlive && !awake;

        protected override void ResetUnit()
        {
            awake = recovering = false;
            cooldown = 0;
            if (eyes) eyes.SetActive(false);
            wingAngle = 42f;
            wingSpeed = 0f;
            SetWings(42f);
        }

        protected override void EnterRange(Cell playerCell)
        {
            if (recovering || Distance(Cell, playerCell) > 2 || !BeginAttack(playerCell)) return;
            if (!awake && Motion) Motion.Crumble();
            awake = true;
            cooldown = 1;
            if (eyes) eyes.SetActive(true);
            FlyToward(playerCell, Stats.speedCells, 1);
            Emit(PackBEffect.Bite);
            Emit(PackBEffect.Claws);
        }

        protected override void Turn(Cell playerCell)
        {
            recovering = cooldown > 0;
            if (recovering)
            {
                cooldown--;
                return;
            }
            if (awake && Distance(Cell, playerCell) > 2) FlyToward(playerCell, Stats.speedCells, 1);
            EnterRange(playerCell);
        }

        protected override int IncomingDamage(int damage, DamageKind kind) =>
            kind == DamageKind.Physical ? Mathf.Max(1, damage - 2) : damage;

        protected override void Animate(float dt, Vector3 offset)
        {
            base.Animate(dt, offset);
            if (!leftWing || !awake) return;
            // Wings snap open past their rest angle and settle on a damped spring; a slow beat while it hovers.
            float target = -6f * Mathf.Sin(Time.time * 9f);
            for (float left = dt; left > 0f; left -= 1f / 120f)
            {
                float h = Mathf.Min(left, 1f / 120f);
                wingSpeed += (-220f * (wingAngle - target) - 9f * wingSpeed) * h;
                wingAngle += wingSpeed * h;
            }
            SetWings(wingAngle);
        }

        void SetWings(float angle)
        {
            if (leftWing) leftWing.localRotation = Quaternion.Euler(0f, angle, 0f);
            if (rightWing) rightWing.localRotation = Quaternion.Euler(0f, -angle, 0f);
        }
    }
}
