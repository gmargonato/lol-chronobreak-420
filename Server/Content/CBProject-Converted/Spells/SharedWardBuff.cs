namespace Buffs
{
    public class SharedWardBuff : BuffScript
    {
        public override void OnActivate()
        {
            foreach (AttackableUnit unit in GetClosestUnitsInArea(owner, owner.Position3D, 300, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions, 1, nameof(Buffs.ResistantSkin), true))
            {
                // A ward is not displaceable: this is the ward's own hop out of an epic monster (no distance travelled).
                owner.DashToLocation(owner.Position, 1000, 25, false, false, ignoreImmovable: true);
            }
        }
    }
}