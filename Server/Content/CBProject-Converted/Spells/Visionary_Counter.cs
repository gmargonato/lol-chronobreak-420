namespace Buffs
{
    public class Visionary_Counter : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Visionary Counter",
            BuffTextureName = "Yeti_FrostNova_Charging.dds",
        };
        public override void OnActivate()
        {
            int count = GetBuffCountFromCaster(owner, owner, nameof(Buffs.Visionary_Counter));
            if (count >= 5) // 4.20: "After 5 basic attacks, Nunu's next spell will cost no Mana."
            {
                AddBuff((ObjAIBase)owner, owner, new Buffs.Visionary(), 1, 1, 25000, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
                SpellBuffRemoveStacks(owner, (ObjAIBase)owner, nameof(Buffs.Visionary_Counter), 0);
            }
        }
    }
}