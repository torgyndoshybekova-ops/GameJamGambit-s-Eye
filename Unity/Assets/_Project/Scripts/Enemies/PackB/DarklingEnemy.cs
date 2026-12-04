using Horse.Core;

namespace Horse.Gameplay.Enemies
{
    public sealed class DarklingEnemy : PackBEnemy
    {
        public const int StealthBonus = 7;
        public override EnemyStats Stats => new(EnemyType.Darkling, "Тенегран", 14, 13, 1, 2);
        public override bool IsDisguised => IsAlive && !Bright(Cell);

        protected override void EnterRange(Cell playerCell)
        {
            // In bright light the dagger only connects on the Darkling's own tile.
            int reach = IsDisguised ? 1 : 0;
            if (Distance(Cell, playerCell) <= reach && BeginAttack(playerCell))
                Emit(IsDisguised ? PackBEffect.Ambush : PackBEffect.Dagger);
        }

        protected override void Defeat()
        {
            base.Defeat();
            Pulse();
            if (PlayerWithin(2)) Emit(PackBEffect.DeathFlash);
        }
    }
}
