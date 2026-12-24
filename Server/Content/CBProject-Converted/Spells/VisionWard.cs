// Vision Ward (2043), patch 4.20 behaviour: visible, permanent until destroyed, reveals stealthed units,
// limited to one per player. Built on the shared ward bases in WardPlacement.cs.
namespace Spells
{
    public class VisionWard : WardPlacementBase
    {
        protected override string WardCharacter => "VisionWard";
        protected override Buffs.WardLifetimeBase CreateLifetimeBuff() => new Buffs.VisionWard();
        protected override float GetWardDuration() => 25000f; // >= 20000 is treated as infinite
        protected override WardKind Kind => WardKind.Vision;
    }
}
namespace Buffs
{
    public class VisionWard : WardLifetimeBase
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Ward_Vision_Idle.troy", },
            BuffName = "Magical Sight Ward",
            BuffTextureName = "096_Eye_of_the_Observer.dds",
        };
        protected override bool Stealthed => false;
        protected override bool RevealsStealth => true;
    }
}
