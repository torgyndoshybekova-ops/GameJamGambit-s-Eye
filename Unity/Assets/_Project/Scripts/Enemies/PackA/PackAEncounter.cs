using System;
using System.Collections.Generic;
using Horse.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Horse.Gameplay.Enemies
{
    /// <summary>
    /// One encounter per ribbon. BeginTurn, TryBeginJump (once the move is legal),
    /// Land, EndTurn. On timeout call EndTurn directly. Tick using gameplay time.
    /// spendEnergy takes a positive cost in the host's energy units.
    /// </summary>
    public sealed class PackAEncounter : IDisposable
    {
        readonly List<PackAEnemy> units = new();
        readonly Action<int> spendEnergy;
        bool turnOpen, jumped, landed;
        public float DelaySeconds { get; private set; }
        public int ExtraJumpCost { get; private set; }
        public int BurningTurns { get; private set; }
        public event Action<PlayerEffect> Effect;

        public PackAEncounter(Action<int> spendEnergy)
        {
            this.spendEnergy = spendEnergy ?? throw new ArgumentNullException(nameof(spendEnergy));
        }

        public PackAEnemy Spawn(EnemyType type, Cell cell, Transform board, ThemeData theme)
        {
            if (turnOpen) throw new InvalidOperationException("Spawn between turns.");
            var prefab = Resources.Load<GameObject>("PackA/" + type);
            if (!prefab) throw new ArgumentOutOfRangeException(nameof(type));
            var unit = Object.Instantiate(prefab, board, false).GetComponent<PackAEnemy>();
            unit.Initialize(cell, theme);
            unit.Effect += Resolve;
            units.Add(unit);
            return unit;
        }

        public void BeginTurn(Cell player)
        {
            if (turnOpen) return;
            turnOpen = true;
            jumped = landed = false;
            foreach (var unit in units) unit.OnPlayerTurnStart(player);
        }

        public bool TryBeginJump()
        {
            if (!turnOpen || jumped || DelaySeconds > 0) return false;
            jumped = true;
            int cost = ExtraJumpCost;
            ExtraJumpCost = 0;
            if (cost > 0) spendEnergy(cost);
            return true;
        }

        public void Land(Cell player)
        {
            if (!turnOpen || !jumped || landed) return;
            landed = true;
            foreach (var unit in units) unit.OnPlayerLandedOn(player);
        }

        public void EndTurn()
        {
            if (!turnOpen) return;
            turnOpen = false;
            if (BurningTurns > 0)
            {
                BurningTurns--;
                spendEnergy(2);
            }
        }

        void Resolve(PlayerEffect effect)
        {
            switch (effect)
            {
                case PlayerEffect.Slip: DelaySeconds = Mathf.Max(DelaySeconds, .32f); break;
                case PlayerEffect.Glue: ExtraJumpCost = 3; break;
                case PlayerEffect.Grab: DelaySeconds = Mathf.Max(DelaySeconds, .65f); break;
                case PlayerEffect.Burn: BurningTurns = 2; break;
                case PlayerEffect.Dagger: spendEnergy(1); break;
                case PlayerEffect.Pseudopod: spendEnergy(2); break;
                case PlayerEffect.AcidBite: spendEnergy(4); break;
                case PlayerEffect.LavaBlast: spendEnergy(5); break;
            }
            Effect?.Invoke(effect);
        }

        public void TickVisuals(float dt)
        {
            if (dt <= 0) return;
            DelaySeconds = Mathf.Max(0, DelaySeconds - dt);
            foreach (var unit in units) unit.TickVisuals(dt);
        }

        /// <summary>dramatic: a living unit plays its death before it leaves (the sweep swallowed its row).</summary>
        public void Despawn(PackAEnemy unit, bool dramatic = false)
        {
            if (!units.Remove(unit) || !unit) return;
            unit.Effect -= Resolve;
            if (dramatic) EnemyMotion.Retire(unit.gameObject);
            else Object.Destroy(unit.gameObject);
        }

        public void Dispose()
        {
            for (int i = units.Count - 1; i >= 0; i--) Despawn(units[i]);
        }
    }
}
