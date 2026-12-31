using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using GameServerCore;
using GameServerCore.Enums;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;

namespace Chronobreak.GameServer.Scripting.CSharp;

/// <summary>Shared lane vocabulary. Trading owns the stance and Farming drives the wave.</summary>
public partial class GenericBot
{
    /// <summary>How the laner should play its lane right now (from <see cref="AssessLane"/>).</summary>
    internal enum LaneStance
    {
        /// <summary>Behind or in danger: farm only what is safe, stay far back (under turret if needed).</summary>
        Passive,
        /// <summary>Even: farm, trade back when traded on, take free trade windows.</summary>
        Neutral,
        /// <summary>Ahead: zone the opponent, trade whenever a window opens, stand forward.</summary>
        Aggressive,
        /// <summary>A kill is available: commit everything on <see cref="LaneTarget"/>.</summary>
        AllIn,
        /// <summary>Must leave now (gank incoming, losing the fight, low health): run to safety.</summary>
        Flee
    }

    /// <summary>What the laner wants its wave to do (from <see cref="LaneTick"/>, for trace and support).</summary>
    internal enum WaveIntent
    {
        /// <summary>No wave in lane yet / walking to lane.</summary>
        None,
        /// <summary>Last hit only; keep the wave near our turret side (enemy wave slightly bigger).</summary>
        Freeze,
        /// <summary>Last hit only, wave wherever it is.</summary>
        Hold,
        /// <summary>Last hit and also hit minions that are not near death (builds a big wave toward them).</summary>
        SlowPush,
        /// <summary>Clear the wave as fast as possible (autos and abilities), e.g. before recalling or to deny.</summary>
        FastPush,
        /// <summary>The enemy wave is at/under our turret: last hit around turret shots.</summary>
        UnderTurret,
        /// <summary>Our wave tanks the enemy turret: hit the turret.</summary>
        Siege
    }


    /// <summary>True for the laner roles this brain drives.</summary>
    private bool IsLaner => Owner.BotRole is BotRole.Top or BotRole.Mid or BotRole.Adc or BotRole.Support || _assignedLane is not null;
}
