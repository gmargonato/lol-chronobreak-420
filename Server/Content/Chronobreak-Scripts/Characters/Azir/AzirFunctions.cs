#nullable enable
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using GameServerCore;
using GameServerLib.Services;

namespace ValkyrieScripts.Characters.Azir;

public class AzirFunctions
{
    // Azir_Base_P_Soldier_Ring.troy has p-scale=100 with the visible ring at ~0.871 of quad radius.
    public const float RingBaseScale = 100f * 0.871f;

    /// Permanent visual attachments for a Sand Servant (caller removes all handles on death).
    public static EffectEmitter[] SoldierSpawnFX(ObjAIBase azir, Minion soldier, float leashRadius)
    {
        EffectEmitter[] weapon =
        [
            new EffectEmitter("Azir", "Azir_Base_W_WeaponGlow.troy", azir, soldier, soldier,
                "", "Cstm_Buffbone_R_Weapon_Tip", soldier.Position, team: azir.Team),
        ];

        EffectEmitter[] spawnIn =
        [
            new EffectEmitter("Azir", "Azir_Base_W_SpawnIn.troy", azir, default, default,
                "", "", soldier.Position, flags: (FXFlags)160, team: azir.Team)
        ];

        EffectEmitter[] bib =
        [
            new EffectEmitter("Azir", "Azir_base_W_Sandbib.troy", azir, soldier, soldier,
                "", "C_Buffbone_Glb_Chest_Loc", soldier.Position, team: azir.Team),
        ];

        EffectEmitter[] cape =
        [
            new EffectEmitter("Azir", "Azir_Base_W_SoldierCape.troy", azir, soldier, soldier,
                "", "", soldier.Position, team: azir.Team),
        ];

        SpecialEffectService.SpawnFx([weapon, spawnIn, bib, cape], azir.NetId);

        var handles = new List<EffectEmitter>();
        handles.AddRange(weapon);
        handles.AddRange(spawnIn);
        handles.AddRange(bib);
        handles.AddRange(cape);

        // Azir-only leash range ring bound to the Servant (follows Q marches automatically).
        if (azir is Champion champ)
        {
            var ring = new EffectEmitter("Azir", "Azir_Base_P_Soldier_Ring.troy", azir, soldier, soldier,
                position: soldier.Position, scriptScale: leashRadius / RingBaseScale, visibilityOwner: champ);
            SpecialEffectService.SpawnFx([ring], azir.NetId);
            handles.Add(ring);
        }

        return [.. handles];
    }

    /// Creates a clean dual-sided tether between Azir and a Servant (visible only to Azir, readable from all angles).
    /// Swaps to the grey indicator while in the boundary warning zone; refreshed before its 80s particle life ends.
    public static EffectEmitter[] CreateSoldierLink(ObjAIBase azir, Minion soldier, bool warned)
    {
        if (azir is not Champion champ) return [];
        string fxName = warned ? "Azir_Base_Z_W_Sol_IndicatorGrey.troy" : "Azir_Base_W_SoldierIndicator.troy";
        EffectEmitter[] links =
        [
            new EffectEmitter("Azir", fxName, soldier, soldier, azir,
                "C_Buffbone_Glb_Chest_Loc", "Pelvis", azir.Position, flags: (FXFlags)160,
                team: azir.Team, visibilityOwner: champ),
            new EffectEmitter("Azir", fxName, soldier, azir, soldier,
                "Pelvis", "C_Buffbone_Glb_Chest_Loc", soldier.Position, flags: (FXFlags)160,
                team: azir.Team, visibilityOwner: champ),
        ];
        SpecialEffectService.SpawnFx(links, azir.NetId);
        return links;
    }

    /// Creates an Azir-only leash range circle around the Sand Tower.
    public static EffectEmitter? CreateSunDiscRangeRing(ObjAIBase azir, Minion disc, float leashRadius)
    {
        if (azir is not Champion champ) return null;
        var ring = new EffectEmitter("Azir", "Azir_Base_P_Soldier_Ring.troy", azir, disc, disc,
            position: disc.Position, scriptScale: leashRadius / RingBaseScale, visibilityOwner: champ);
        SpecialEffectService.SpawnFx([ring], azir.NetId);
        return ring;
    }

    public static void SoldierDeathFX(ObjAIBase azir, Minion soldier)
    {
        SpecialEffectService.SpawnFx(
        [
            new EffectEmitter("Azir", "Azir_Base_W_Soldier_Dissipate.troy", azir,
                position: soldier.Position, team: azir.Team)
        ]);
    }

    public static void SoldierMoveEnd(Minion soldier)
    {
        soldier.StopAnimation("Run", false, true);
        soldier.PlayAnimation("Run_Exit", flags: (AnimationFlags)128);
    }
}
