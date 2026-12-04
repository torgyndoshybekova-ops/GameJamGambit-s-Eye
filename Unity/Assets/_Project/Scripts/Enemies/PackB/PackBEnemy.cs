using System;
using Horse.Core;
using UnityEngine;

namespace Horse.Gameplay.Enemies
{
    public enum PackBEffect { Ambush, Dagger, DeathFlash, Bite, Claws, Shock, LifeDrain }

    public abstract class PackBEnemy : MonoBehaviour, IEnemyUnit
    {
        [SerializeField] protected Transform visual;
        [SerializeField] protected Transform signal;

        Cell? player;
        Vector3 visualOffset;
        float pulse;
        bool attacked;
        internal Func<Cell, bool> Bright = _ => false;
        internal Func<int> Energy = () => int.MaxValue;

        public abstract EnemyStats Stats { get; }
        public EnemyType Type => Stats.id;
        public Cell Cell { get; private set; }
        public int Hp { get; private set; }
        public bool IsAlive => Hp > 0;
        public virtual bool IsDisguised => false;
        public event Action<PackBEffect> Effect;
        /// <summary>The visible body: smooth travel, idle, facing, strikes, hurt flash and death.</summary>
        protected EnemyMotion Motion { get; private set; }

        public void Initialize(Cell cell, ThemeData theme)
        {
            Hp = Stats.maxHp;
            player = null;
            attacked = false;
            pulse = 0f;
            visualOffset = Vector3.zero;
            MoveTo(cell);
            if (visual)
            {
                visual.gameObject.SetActive(true);
                visual.localPosition = Vector3.zero;
                visual.localRotation = Quaternion.Euler(0f, 180f, 0f);
                Motion = EnemyMotion.Attach(this, visual);
            }
            if (signal) signal.gameObject.SetActive(false);
            ResetUnit();
        }

        public void OnPlayerTurnStart(Cell playerCell)
        {
            player = playerCell;
            attacked = false;
            if (!IsAlive) return;
            if (Motion) Motion.Face(new Vector3(playerCell.Col - Cell.Col, 0f, playerCell.Row - Cell.Row));
            Turn(playerCell);
        }

        public void OnPlayerLandedOn(Cell playerCell)
        {
            player = playerCell;
            if (IsAlive) EnterRange(playerCell);
        }

        public bool TryHit(int attackRoll, int damage, DamageKind kind = DamageKind.Physical)
        {
            if (!IsAlive || damage <= 0 || attackRoll < Stats.ac || !CanBeHit(kind)) return false;
            Hp -= Mathf.Min(Hp, IncomingDamage(damage, kind));
            if (!IsAlive) Defeat();
            else if (Motion) Motion.Hurt();
            return true;
        }

        public void OnDefeated()
        {
            if (!IsAlive) return;
            Hp = 0;
            Defeat();
        }

        public void TickVisuals(float dt)
        {
            if (dt <= 0f) return;
            pulse = Mathf.Max(0f, pulse - dt);
            visualOffset = Vector3.MoveTowards(visualOffset, Vector3.zero, dt * 5f);
            if (signal)
            {
                signal.gameObject.SetActive(pulse > 0f);
                signal.localScale = Vector3.one * Mathf.Lerp(.77f, .14f, pulse);
            }
            if (visual && IsAlive) Animate(dt, visualOffset);
        }

        protected virtual void ResetUnit() { }
        protected virtual void Turn(Cell playerCell) => EnterRange(playerCell);
        protected virtual void EnterRange(Cell playerCell) { }
        protected virtual bool CanBeHit(DamageKind kind) => true;
        protected virtual int IncomingDamage(int damage, DamageKind kind) => damage;
        protected virtual void Animate(float dt, Vector3 offset) => visual.localPosition = offset;
        protected virtual void Defeat()
        {
            if (!visual) return;
            if (Motion) Motion.Die(() => { if (visual) visual.gameObject.SetActive(false); });
            else visual.gameObject.SetActive(false);
        }

        protected bool PlayerWithin(int radius) => player.HasValue && Distance(Cell, player.Value) <= radius;
        protected void Emit(PackBEffect effect) => Effect?.Invoke(effect);
        protected void Heal(int amount) => Hp = Mathf.Min(Stats.maxHp, Hp + amount);
        protected void Pulse() => pulse = 1f;

        protected bool BeginAttack(Cell target)
        {
            if (attacked) return false;
            attacked = true;
            var toward = new Vector3(target.Col - Cell.Col, 0f, target.Row - Cell.Row);
            if (Motion) Motion.Strike(toward);
            else
            {
                visualOffset = toward.normalized * .38f;
                if (visual && toward.sqrMagnitude > .001f) visual.localRotation = Quaternion.LookRotation(toward);
            }
            Pulse();
            return true;
        }

        protected void MoveTo(Cell cell)
        {
            Cell = cell;
            transform.localPosition = new Vector3(cell.Col, .006f, cell.Row);
        }

        protected void FlyToward(Cell target, int speed, int stop)
        {
            Cell previous = Cell;
            int step = Mathf.Clamp(Distance(Cell, target) - stop, 0, speed);
            MoveTo(new Cell(Cell.Col + Mathf.Clamp(target.Col - Cell.Col, -step, step),
                Cell.Row + Mathf.Clamp(target.Row - Cell.Row, -step, step)));
            var from = new Vector3(previous.Col - Cell.Col, 0f, previous.Row - Cell.Row);
            // The cell changes now; the body catches up with anticipation, overshoot and a spring.
            if (Motion) Motion.Travel(from);
            else visualOffset = from + Vector3.up * .22f;
        }

        protected static int Distance(Cell a, Cell b) =>
            Mathf.Max(Mathf.Abs(a.Col - b.Col), Mathf.Abs(a.Row - b.Row));
    }
}
