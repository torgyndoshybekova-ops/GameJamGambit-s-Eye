using System;
using System.Collections.Generic;
using Horse.Core;
using Horse.Gameplay.Enemies;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Horse.Gameplay
{
    /// <summary>Connects board enemies to a run. Placement depends only on the seed and the row number.</summary>
    internal sealed class EnemyDirector : IDisposable
    {
        const int FirstRow = 10, RowsPerEnemy = 7;
        // Pack B units chase the player and the player cannot strike back here: they give up this many rows later.
        const int PackBTerritory = 3;
        const int PackACount = 4;
        static readonly EnemyType[] Types =
        {
            EnemyType.Boggle, EnemyType.Quickling, EnemyType.Magmin, EnemyType.Mimic,
            EnemyType.Darkling, EnemyType.Gargoyle, EnemyType.WillOWisp
        };

        readonly Transform board;
        readonly Action<string> showEvent;
        readonly List<(EnemyType type, Cell cell)> queue = new List<(EnemyType, Cell)>();
        readonly List<PackAEnemy> units = new List<PackAEnemy>();
        // One encounter per Pack B unit, because Pack B has no way to remove a single unit.
        readonly List<(PackBEncounter encounter, int row)> packB = new List<(PackBEncounter, int)>();
        PackAEncounter packA;
        Action<int> spendEnergy;
        Func<int> energy;
        int seed;
        bool enabled, jumped;

        public string Status { get; private set; } = "";

        public EnemyDirector(Transform parent, Action<string> showEvent)
        {
            this.showEvent = showEvent;
            board = new GameObject("Enemy board").transform;
            board.SetParent(parent, false);
        }

        public void Begin(int runSeed, bool withEnemies, Func<int> energy, Action<int> spendEnergy)
        {
            Clear();
            this.energy = energy;
            this.spendEnergy = spendEnergy;
            seed = runSeed;
            enabled = withEnemies;
            packA = new PackAEncounter(spendEnergy);
            packA.Effect += effect => showEvent(Describe(effect));
        }

        public void RowSpawned(RowData row)
        {
            if (!enabled || row.Index < FirstRow) return;
            uint roll = Hash(seed, row.Index / RowsPerEnemy);
            if (row.Index % RowsPerEnemy != (int)(roll % RowsPerEnemy)) return;
            // Never on a mark: marks stay a choice about the Eye, not about a monster.
            int free = row.Columns - row.MarkCount;
            if (free <= 0) return;
            int pick = (int)((roll >> 8) % (uint)free);
            for (int col = 0; col < row.Columns; col++)
            {
                if (row.HasMark(col) || pick-- > 0) continue;
                queue.Add((Types[(roll >> 20) % (uint)Types.Length], new Cell(col, row.Index)));
                return;
            }
        }

        /// <summary>Call when a decision window opens. Closes the previous turn and opens the next one.</summary>
        public void NextTurn(Cell player, int sweepRow, ThemeData theme)
        {
            if (packA == null) return;
            if (jumped) packA.Land(player);
            packA.EndTurn();
            for (int i = packB.Count - 1; i >= 0; i--)
            {
                var (encounter, row) = packB[i];
                if (jumped) encounter.Land(player);
                encounter.EndTurn();
                if (row >= sweepRow && player.Row <= row + PackBTerritory) continue;
                encounter.Retire();
                packB.RemoveAt(i);
            }
            jumped = false;
            for (int i = units.Count - 1; i >= 0; i--)
            {
                if (units[i].Cell.Row >= sweepRow) continue;
                packA.Despawn(units[i], dramatic: true);
                units.RemoveAt(i);
            }
            foreach (var (type, cell) in queue)
            {
                if (Array.IndexOf(Types, type) < PackACount) units.Add(packA.Spawn(type, cell, board, theme));
                else packB.Add((SpawnPackB(type, cell, theme), cell.Row));
            }
            queue.Clear();
            packA.BeginTurn(player);
            foreach (var (encounter, _) in packB) encounter.BeginTurn(player);
        }

        public bool TryBeginJump()
        {
            if (packA == null) return true;
            if (!packA.TryBeginJump()) return false;
            foreach (var (encounter, _) in packB) encounter.TryBeginJump();
            jumped = true;
            return true;
        }

        /// <summary>
        /// The captain strikes back: after landing next to a living enemy it can see, one D20 roll (+4) against
        /// that enemy's armour class, 1d8+3 damage, double on a natural 20. The roll depends only on the seed and
        /// the landing cell, so a replayed run strikes the same way. Returns true when the blow connected.
        /// </summary>
        public bool StrikeAround(Cell player)
        {
            if (packA == null || !enabled) return false;
            foreach (PackAEnemy unit in units)
                if (Strike(unit, unit.Stats, player, out bool hit, (roll, damage) => unit.TryHit(roll, damage))) return hit;
            foreach (var (encounter, _) in packB)
                foreach (PackBEnemy unit in encounter.Units)
                    if (Strike(unit, unit.Stats, player, out bool hit, (roll, damage) => unit.TryHit(roll, damage))) return hit;
            return false;
        }

        bool Strike(IEnemyUnit unit, EnemyStats stats, Cell player, out bool hit, Func<int, int, bool> tryHit)
        {
            hit = false;
            if (unit == null || !unit.IsAlive) return false;
            int distance = Mathf.Max(Mathf.Abs(unit.Cell.Col - player.Col), Mathf.Abs(unit.Cell.Row - player.Row));
            // A chest, a statue or a shadow is not a target until it shows itself.
            if (distance != 1 || unit.IsDisguised && unit.Type != EnemyType.WillOWisp) return false;
            uint h = Hash(seed ^ 0x2545F491, player.Row * 131 + player.Col);
            int d20 = 1 + (int)(h % 20u);
            int damage = (4 + (int)((h >> 8) % 8u)) * (d20 == 20 ? 2 : 1);
            int total = d20 + 4;
            hit = tryHit(total, damage);
            string name = EnemyLook.NameRu(unit.Type);
            string roll = $"Капитан бьёт: d20 {d20} + 4 = {total} против КД {stats.ac}";
            string fallen = unit.Type == EnemyType.Gargoyle ? "повержена" : "повержен";
            showEvent(!hit ? roll + $" · {name}: промах"
                : !unit.IsAlive ? roll + $" · {name} {fallen}"
                : roll + (d20 == 20 ? " · крит! " : " · ") + $"{name} −{damage}");
            return true;
        }

        PackBEncounter SpawnPackB(EnemyType type, Cell cell, ThemeData theme)
        {
            var encounter = new PackBEncounter(c => RibbonView.IsLightSquare(c.Row, c.Col), energy, spendEnergy);
            encounter.Effect += effect => showEvent(Describe(effect));
            encounter.Spawn(type, cell, board, theme);
            return encounter;
        }

        public void Tick(float dt, Vector3 boardOrigin)
        {
            board.position = boardOrigin;
            if (packA == null) return;
            packA.TickVisuals(dt);
            foreach (var (encounter, _) in packB) encounter.TickVisuals(dt);
            Status = packA.DelaySeconds > 0 ? GameStrings.EnemyStatusHeld
                : packA.ExtraJumpCost > 0 ? string.Format(GameStrings.EnemyStatusGlueFormat, packA.ExtraJumpCost)
                : packA.BurningTurns > 0 ? string.Format(GameStrings.EnemyStatusBurnFormat, packA.BurningTurns)
                : "";
        }

        public void Clear()
        {
            packA?.Dispose();
            packA = null;
            foreach (var (encounter, _) in packB) encounter.Dispose();
            packB.Clear();
            units.Clear();
            queue.Clear();
            jumped = false;
            Status = "";
        }

        public void Dispose()
        {
            Clear();
            if (board) Object.Destroy(board.gameObject);
        }

        static uint Hash(int seed, int band)
        {
            unchecked
            {
                uint h = (uint)seed * 2654435761u ^ (uint)band * 2246822519u;
                h = (h ^ (h >> 15)) * 3266489917u;
                h = (h ^ (h >> 13)) * 668265263u;
                return h ^ (h >> 16);
            }
        }

        static string Describe(PackBEffect effect)
        {
            switch (effect)
            {
                case PackBEffect.Ambush: return GameStrings.EnemyAmbush;
                case PackBEffect.Dagger: return GameStrings.EnemyDarklingDagger;
                case PackBEffect.DeathFlash: return GameStrings.EnemyDeathFlash;
                case PackBEffect.Bite: return GameStrings.EnemyStoneBite;
                case PackBEffect.Claws: return GameStrings.EnemyClaws;
                case PackBEffect.Shock: return GameStrings.EnemyShock;
                default: return GameStrings.EnemyLifeDrain;
            }
        }

        static string Describe(PlayerEffect effect)
        {
            switch (effect)
            {
                case PlayerEffect.Slip: return GameStrings.EnemySlip;
                case PlayerEffect.Glue: return GameStrings.EnemyGlue;
                case PlayerEffect.Grab: return GameStrings.EnemyGrab;
                case PlayerEffect.Burn: return GameStrings.EnemyBurn;
                case PlayerEffect.Dagger: return GameStrings.EnemyDagger;
                case PlayerEffect.LavaBlast: return GameStrings.EnemyLavaBlast;
                case PlayerEffect.Pseudopod: return GameStrings.EnemyPseudopod;
                default: return GameStrings.EnemyAcidBite;
            }
        }
    }
}
