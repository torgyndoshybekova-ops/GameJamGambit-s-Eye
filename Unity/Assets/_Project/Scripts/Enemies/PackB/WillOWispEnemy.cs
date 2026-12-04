using Horse.Core;
using UnityEngine;

namespace Horse.Gameplay.Enemies
{
    public sealed class WillOWispEnemy : PackBEnemy
    {
        [SerializeField] GameObject sparks;
        float phase;
        int turn;
        bool invisible;

        public const int DrainThreshold = 8;
        public override EnemyStats Stats => new(EnemyType.WillOWisp, "Блуждающий огонёк", 19, 22, 2, 3);
        public bool IsInvisible => IsAlive && invisible;
        public override bool IsDisguised => IsAlive && !invisible;

        protected override void ResetUnit()
        {
            phase = 0f;
            turn = 0;
            SetInvisible(false);
        }

        protected override void Turn(Cell playerCell)
        {
            SetInvisible(++turn % 3 == 0);
            if (invisible || Distance(Cell, playerCell) > 2) FlyToward(playerCell, Stats.speedCells, 1);
            EnterRange(playerCell);
        }

        protected override void EnterRange(Cell playerCell)
        {
            if (invisible || Cell != playerCell || !BeginAttack(playerCell)) return;
            bool drain = Energy() <= DrainThreshold;
            if (Motion) Motion.Lightning(new Vector3(playerCell.Col - Cell.Col, 0f, playerCell.Row - Cell.Row));
            Emit(PackBEffect.Shock);
            if (!drain) return;
            Heal(4);
            Emit(PackBEffect.LifeDrain);
        }

        protected override bool CanBeHit(DamageKind kind) => !invisible;
        protected override void Defeat()
        {
            base.Defeat();
            if (sparks) sparks.SetActive(false);
            Pulse();
        }

        protected override void Animate(float dt, Vector3 offset)
        {
            phase += dt;
            visual.localPosition = offset + Vector3.up * (.10f * Mathf.Sin(4f * phase));
            visual.Rotate(0f, 42f * dt, 0f);
            if (sparks)
            {
                sparks.transform.localPosition = visual.localPosition;
                sparks.transform.localRotation = visual.localRotation;
            }
        }

        void SetInvisible(bool state)
        {
            // Fades out and leaves only sparks behind.
            if (state && !invisible && Motion && visual && visual.gameObject.activeInHierarchy) Motion.Sparkle(14);
            invisible = state;
            if (visual) visual.gameObject.SetActive(!state);
            if (sparks) sparks.SetActive(state);
            if (state) Pulse();
        }
    }
}
