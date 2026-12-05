using System;
using System.Collections.Generic;
using Horse.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Horse.Gameplay.Enemies
{
    // One encounter per board. BeginTurn, TryBeginJump, Land, EndTurn.
    public sealed class PackBEncounter : IDisposable
    {
        readonly List<PackBEnemy> units = new();
        readonly Func<Cell, bool> isBright;
        readonly Func<int> energy;
        readonly Action<int> spendEnergy;
        bool open, jumped, landed, disposed;
        int blindTurns;

        public IReadOnlyList<PackBEnemy> Units => units;
        public event Action<PackBEffect> Effect;
        public bool HintsHidden => blindTurns > 0;
        public bool CanAct => open && !jumped;

        public PackBEncounter(Func<Cell, bool> isBright, Func<int> energy, Action<int> spendEnergy)
        {
            this.isBright = isBright ?? throw new ArgumentNullException(nameof(isBright));
            this.energy = energy ?? throw new ArgumentNullException(nameof(energy));
            this.spendEnergy = spendEnergy ?? throw new ArgumentNullException(nameof(spendEnergy));
        }

        public PackBEnemy Spawn(EnemyType type, Cell cell, Transform board, ThemeData theme)
        {
            if (disposed) throw new ObjectDisposedException(nameof(PackBEncounter));
            if (open) throw new InvalidOperationException("Spawn between turns.");
            var prefab = Resources.Load<GameObject>("PackB/" + type);
            if (!prefab) throw new ArgumentOutOfRangeException(nameof(type));
            var unit = Object.Instantiate(prefab, board, false).GetComponent<PackBEnemy>();
            unit.Bright = isBright;
            unit.Energy = energy;
            unit.Initialize(cell, theme);
            unit.Effect += Resolve;
            units.Add(unit);
            return unit;
        }

        public void BeginTurn(Cell player)
        {
            if (open || disposed) return;
            open = true;
            jumped = landed = false;
            foreach (var unit in units.ToArray()) if (unit && !disposed) unit.OnPlayerTurnStart(player);
        }

        public bool TryBeginJump()
        {
            if (!CanAct) return false;
            jumped = true;
            return true;
        }

        public void Land(Cell player)
        {
            if (!open || !jumped || landed) return;
            landed = true;
            // A landing can trigger effects that spawn or retire units: walk a snapshot of the pack.
            foreach (var unit in units.ToArray()) if (unit && !disposed) unit.OnPlayerLandedOn(player);
        }

        public void EndTurn()
        {
            if (!open) return;
            if (blindTurns > 0) blindTurns--;
            open = false;
        }

        public void TickVisuals(float dt)
        {
            foreach (var unit in units.ToArray()) if (unit) unit.TickVisuals(dt);
        }

        void Resolve(PackBEffect effect)
        {
            switch (effect)
            {
                case PackBEffect.Ambush: spendEnergy(4); break;
                case PackBEffect.Dagger: spendEnergy(1); break;
                case PackBEffect.Bite: spendEnergy(2); break;
                case PackBEffect.Claws: spendEnergy(2); break;
                case PackBEffect.Shock: spendEnergy(3); break;
                case PackBEffect.LifeDrain: spendEnergy(4); break;
                case PackBEffect.DeathFlash: blindTurns = 2; break;
            }
            Effect?.Invoke(effect);
        }

        public void Dispose() => Close(false);

        /// <summary>Like Dispose, but living units play their death first (the sweep swallowed them).</summary>
        public void Retire() => Close(true);

        void Close(bool dramatic)
        {
            if (disposed) return;
            disposed = true;
            open = false;
            foreach (var unit in units)
            {
                if (!unit) continue;
                unit.Effect -= Resolve;
                if (dramatic) EnemyMotion.Retire(unit.gameObject);
                else Object.Destroy(unit.gameObject);
            }
            units.Clear();
        }
    }
}
