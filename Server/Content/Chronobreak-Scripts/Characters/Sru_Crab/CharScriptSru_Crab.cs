using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using GameServerCore;
using GameServerLib.Services;

namespace CharScripts;

public class CharScriptSru_Crab : CharScript
{
    // Matches Sru_CrabShrineStats.ini: Effect1=75 (shrine duration s), Effect2=0.3 (+30% MS), Effect3=2 (buff duration s).
    private const float ShrineDurationSeconds = 75f;
    private const float SpeedBuffDurationSeconds = 2f;
    private const float ShrineVisionRadius = 525f;
    private const float ShrineBoostRadius = 225f;
    private const float ShrineTickSeconds = 0.25f;
    private const float CcResistanceShred = 50f;

    private static readonly Vector2 BotShrinePos = new(10500f, 5000f); // Dragon river (RiverRegions.lua CenterPos)
    private static readonly Vector2 TopShrinePos = new(4200f, 9800f);  // Baron river (RiverRegions.lua CenterPos)

    private bool _shredded;

    public override void OnActivate()
    {
        if (owner == null)
        {
            return;
        }

        ApiEventManager.OnDeath.AddListener(this, owner, OnCrabDeath);
    }

    public override void OnUpdateStats()
    {
        if (owner == null || owner.Stats.IsDead)
        {
            return;
        }

        // In Patch 4.20, hard/immobilizing CC permanently reduces Scuttler's Armor & MR by 50 (60 -> 10).
        if (!_shredded && HasHardCC(owner))
        {
            _shredded = true;
        }

        if (_shredded)
        {
            IncFlatArmorMod(owner, -CcResistanceShred);
            IncFlatSpellBlockMod(owner, -CcResistanceShred);
        }
    }

    private static bool HasHardCC(ObjAIBase unit)
    {
        return HasBuffOfType(unit, BuffType.STUN)
               || HasBuffOfType(unit, BuffType.SNARE)
               || HasBuffOfType(unit, BuffType.TAUNT)
               || HasBuffOfType(unit, BuffType.FEAR)
               || HasBuffOfType(unit, BuffType.CHARM)
               || HasBuffOfType(unit, BuffType.SUPPRESSION)
               || HasBuffOfType(unit, BuffType.FLEE)
               || HasBuffOfType(unit, BuffType.KNOCKUP)
               || HasBuffOfType(unit, BuffType.KNOCKBACK);
    }

    private void OnCrabDeath(DeathData data)
    {
        var team = data.Killer?.Team ?? TeamId.TEAM_UNKNOWN;
        if (team is not (TeamId.TEAM_ORDER or TeamId.TEAM_CHAOS))
        {
            return;
        }

        Vector2 shrinePos = GetShrinePosition(owner);
        SpawnSpeedShrine(shrinePos, team, data.Killer as ObjAIBase);
    }

    private static Vector2 GetShrinePosition(ObjAIBase crab)
    {
        if (crab is NeutralMinion neutral && neutral.Camp != null)
        {
            return neutral.Camp.CampIndex switch
            {
                15 => BotShrinePos,
                16 => TopShrinePos,
                _ => crab.Position
            };
        }

        return Vector2.DistanceSquared(crab.Position, BotShrinePos)
               <= Vector2.DistanceSquared(crab.Position, TopShrinePos)
            ? BotShrinePos
            : TopShrinePos;
    }

    /// <summary>Shows who holds the river for as long as they do: a blue ring to the team that killed the crab (the client
    /// calls it "Green"), a red one to the other team. Both see it through fog of war; it gives no vision.</summary>
    private static void ShowControlRing(Vector2 position, TeamId team, ObjAIBase? killer)
    {
        TeamId enemyTeam = team.GetEnemyTeam();
        EffectEmitter.CreateTeamEffects(
            out EffectEmitter ally, out EffectEmitter enemy,
            "SRU_Crab_VisionRing_Green.troy", "SRU_Crab_VisionRing_red.troy",
            team, enemyTeam, killer!,
            position: position, targetPosition: position,
            lifetime: ShrineDurationSeconds);
        SpecialEffectService.SpawnTeamFx(team, enemyTeam, [[ally]], [[enemy]], killer?.NetId ?? 0);
    }

    private static void SpawnSpeedShrine(Vector2 position, TeamId team, ObjAIBase? killer)
    {
        AddPosPerceptionBubble(position, ShrineVisionRadius, ShrineDurationSeconds, team, false);
        ShowControlRing(position, team, killer);

        float expiresAtMs = Chronobreak.GameServer.Game.Time.GameTime + ShrineDurationSeconds * 1000f;
        GameScriptTimer? timer = null;
        timer = Chronobreak.GameServer.API.ApiFunctionManager.CreateTimer(ShrineTickSeconds, () =>
        {
            if (Chronobreak.GameServer.Game.Time.GameTime >= expiresAtMs)
            {
                timer?.EndTimerWithoutCallback();
                return;
            }

            foreach (var champion in GetAllChampions())
            {
                if (champion.Team != team || champion.Stats.IsDead)
                {
                    continue;
                }

                if (Vector2.DistanceSquared(champion.Position, position) <= ShrineBoostRadius * ShrineBoostRadius)
                {
                    OldAPI.AddBuff("Sru_CrabSpeedBoost", SpeedBuffDurationSeconds, 1, null, champion, killer ?? champion);
                }
            }
        }, executeImmediately: true, repeat: true);
    }
}
