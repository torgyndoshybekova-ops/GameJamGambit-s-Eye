using Horse.Core;
using UnityEngine;

namespace Horse.Gameplay.Enemies
{
    public sealed class BoggleEnemy : PackAEnemy
    {
        public override EnemyStats Stats => new(EnemyType.Boggle, "Смазень", 14, 18, 1, 1);
        public Cell PoolCell { get; private set; }
        public bool IsGlue { get; private set; }
        public bool HasPool { get; private set; }
        Transform pool, portal;
        Renderer surface;
        MaterialPropertyBlock tint;
        Vector3 portalOrigin;
        float pulse, spin;
        int turn;

        protected override void ResetVisual()
        {
            pool = Model.Find("Pool");
            if (!portal)
            {
                portal = Model.Find("Portal");
                portalOrigin = portal.localPosition;
            }
            surface = pool.GetComponent<Renderer>();
            tint ??= new MaterialPropertyBlock();
            turn = 0;
            pulse = spin = 0;
            Pour(false);
            TickVisuals(0);
        }

        void Pour(bool glue)
        {
            PoolCell = Cell;
            HasPool = true;
            IsGlue = glue;
            pool.gameObject.SetActive(true);
            pool.localPosition = Vector3.zero;
            tint.SetColor("_Color", glue ? new Color32(218, 112, 29, 255) : new Color32(25, 21, 36, 255));
            surface.SetPropertyBlock(tint);
        }

        // Relocate the same puddle, so the old tile stops being hazardous.
        public bool TransferPool(Cell target)
        {
            int cells = Distance(Cell, target);
            if (!IsAlive || !HasPool || PoolCell != Cell || cells < 2 || cells > 3 ||
                target.Col < 0 || target.Row < 0) return false;
            PoolCell = target;
            pool.localPosition = Offset(Cell, target);
            pulse = 1;
            return true;
        }

        protected override void Turn(Cell player)
        {
            turn++;
            if (!HasPool || PoolCell != Cell) Pour(!IsGlue);
            if (turn % 2 == 0)
            {
                // Forward on the same file: valid even on a narrow ribbon.
                TransferPool(new Cell(Cell.Col, Cell.Row + (player.Row > Cell.Row ? 3 : 2)));
            }
        }

        protected override void Land(Cell player)
        {
            if (!HasPool || player != PoolCell) return;
            HasPool = false;
            pool.gameObject.SetActive(false);
            Apply(IsGlue ? PlayerEffect.Glue : PlayerEffect.Slip);
        }

        protected override void Defeat()
        {
            HasPool = false;
            base.Defeat();
        }

        public override void TickVisuals(float dt)
        {
            if (!IsAlive) return;
            pulse = Mathf.Max(0, pulse - dt * 2);
            spin = (spin + dt * (85 + 460 * pulse)) % 360;
            portal.localRotation = Quaternion.AngleAxis(spin, new Vector3(0, .605f, -.796f));
            portal.localPosition = portalOrigin + Offset(Cell, PoolCell) * Ease(1 - pulse);
            portal.localScale = Vector3.one * (1 + .12f * pulse);
            pool.localScale = Vector3.one * (1 - .6f * pulse);
        }
    }
}
