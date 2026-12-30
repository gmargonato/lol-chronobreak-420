using System;
using Newtonsoft.Json;
using Chronobreak.GameServer.Content;
using JO = Newtonsoft.Json.JsonObjectAttribute;
using MS = Newtonsoft.Json.MemberSerialization;

namespace Chronobreak.GameServer.GameObjects.StatsNS
{
    public class BaseStats
    {
        [JO(MS.OptIn)]
        public abstract class SimpleStat : Stat
        {
            public float BaseValue { set => _baseFlatPerm = value; }
            public float PercentBase { set => _basePercentPerm = value; }
            public float FlatBonus { set => _flatBonusPerm = value; }
            public float PercentBonus { set => _percentBonusPerm = value; }

            public void IncBaseValuePerm(float by) => _baseFlatPerm += by;
            public void MulBaseValuePerm(float by) => _baseFlatPerm *= by;
            public void IncPercentBasePerm(float by) => _basePercentPerm += by;
            public void IncFlatBonus(float by) => _flatBonusTemp += by;
            public void IncFlatBonusPerm(float by) => _flatBonusPerm += by;
            public void IncPercentBonus(float by) => _percentBonusTemp += by;
            public void IncPercentBonusPerm(float by) => _percentBonusPerm += by;
        }
        [JO(MS.OptIn)]
        public abstract class SimplePercentStat : Stat
        {
            public float PercentBase { set => _baseFlatPerm = value; }
            public float PercentBonus { set => _flatBonusPerm = value; }
            public float PercentMultiplicativeBase { set => _basePercentPerm = value; }
            public float PercentMultiplicativeBonus { set => _percentBonusPerm = value; }

            public void IncPercentBasePerm(float by) => _baseFlatPerm += by;
            public void IncPercentBonus(float by) => _flatBonusTemp += by;
            public void IncPercentBonusPerm(float by) => _flatBonusPerm += by;
            public void IncPercentMultiplicativeBasePerm(float by) => _basePercentPerm += by;
            public void IncPercentMultiplicativeBonus(float by) => _percentBonusTemp += by;
            public void IncPercentMultiplicativeBonusPerm(float by) => _percentBonusPerm += by;
        }

        public ADStat AttackDamage { get; } = new();
        [JO(MS.OptIn)]
        public class ADStat : SimpleStat
        {
            // Raises base and bonus AD alike; what it adds counts as bonus AD.
            [JsonProperty] private float _percentTotalTemp;

            public float Total => _totalBase + TotalBonus;
            public float TotalBase => _totalBase;
            public float TotalBonus => _totalBonus * (1 + _percentTotalTemp) + _totalBase * _percentTotalTemp;

            public void IncPercentTotal(float by) => _percentTotalTemp += by;

            // The client only knows base + flat * (1 + percent), so the share of the total goes into the flat part.
            internal float ClientFlatBonus =>
                _flatBonus * (1 + _percentTotalTemp) + _totalBase * _percentTotalTemp / (1 + _percentBonus);

            internal override void ResetToPermanent()
            {
                base.ResetToPermanent();
                _percentTotalTemp = 0;
            }
            public new float FlatBonus
            {
                set => base.FlatBonus = value;
                get => _flatBonus;
            }
            public new float PercentBonus
            {
                set => base.PercentBonus = value;
                get => _percentBonus;
            }
        }

        public APStat AbilityPower { get; } = new();
        [JO(MS.OptIn)]
        public class APStat : SimpleStat
        {
            public float Total => _totalFlat * (1 + _totalPercent);
            public float TotalBase => _baseFlat * (1 + _basePercent);
        }

        public ResistStat Armor { get; } = new();
        public ResistStat MagicResist { get; } = new();
        [JO(MS.OptIn)]
        public class ResistStat : SimpleStat
        {
            public float Total => _totalFlat * (1 + _totalPercent);
        }

        public DividedStat PhysicalReduction { get; } = new();
        public DividedStat MagicalReduction { get; } = new();
        public DividedStat ExpBonus { get; } = new();
        [JO(MS.OptIn)]
        public class DividedStat : SimpleStat
        {
            public float TotalFlat => _totalFlat;
            public float TotalPercent => _totalPercent;
        }
        public PenetrationStat ArmorPenetration { get; } = new();
        public PenetrationStat MagicPenetration { get; } = new();
        [JO(MS.OptIn)]
        public class PenetrationStat : DividedStat
        {
            public new float PercentBonus
            {
                set => base.PercentBonus = value;
                get => _percentBonus;
            }
        }

        public CDRStat CooldownReduction { get; } = new();
        [JO(MS.OptIn)]
        public class CDRStat : SimplePercentStat
        {
            // Stored as a positive reduction, while the game constant is a negative modifier (-0.4 = 40% cap).
            public float Total => Math.Min(
                -GlobalData.GlobalCharacterDataConstants.PercentCooldownModMinimum,
                _totalFlat * (1 + _totalPercent)
            );
        }

        public PercentStat CriticalDamage { get; } = new();
        public PercentStat LifeSteal { get; } = new();
        public PercentStat SpellVamp { get; } = new();
        public PercentStat Tenacity { get; } = new();
        [JO(MS.OptIn)]
        public class PercentStat : SimplePercentStat
        {
            public float Total => _totalFlat * (1 + _totalPercent);
        }

        public ChanceStat CriticalChance { get; } = new();
        public ChanceStat DodgeChance { get; } = new();
        public ChanceStat MissChance { get; } = new();
        [JO(MS.OptIn)]
        public class ChanceStat : SimplePercentStat
        {
            public float Total => Math.Clamp(_totalFlat * (1 + _totalPercent), 0, 1);
        }

        public PoolStat HealthPoints { get; } = new();
        public PoolStat ManaPoints { get; } = new();
        [JO(MS.OptIn)]
        public class PoolStat : SimpleStat
        {
            public float Total => _totalFlat * (1 + _totalPercent);
            public new float FlatBonus
            {
                set => base.FlatBonus = value;
                get => _flatBonus;
            }
        }

        public RegenStat HealthRegeneration { get; } = new();
        public RegenStat ManaRegeneration { get; } = new();
        public RegenStat ExpGivenOnDeath { get; } = new(); //TODO:
        public RegenStat GoldGivenOnDeath { get; } = new(); //TODO:
        public RegenStat GoldPerSecond { get; } = new();
        [JO(MS.OptIn)]
        public class RegenStat : SimpleStat
        {
            // "% Base Regen" from items (PercentBase) scales the champion's own regeneration, not the flat bonuses.
            // The percent bonus (Spirit Visage, Grievous Wounds) scales all of it.
            public float Total => (_baseFlat * (1 + _totalPercent - _percentBonus) + _flatBonus) * (1 + _percentBonus);
            public float TotalBase => _baseFlat;
        }

        public RangeStat AcquisitionRange { get; } = new();
        public RangeStat PerceptionRange { get; } = new();
        public RangeStat Range { get; } = new(); //TODO: Rename back to AttackRange
        [JO(MS.OptIn)]
        public class RangeStat : SimpleStat
        {
            public float Total => _totalFlat * (1 + _totalPercent);
            public float TotalPercent => _totalPercent;
            public float TotalBonus => Total - _baseFlat;
            public new float FlatBonus
            {
                set => base.FlatBonus = value;
                get => _flatBonus;
            }
        }

        public MultiplierStat AttackSpeedMultiplier { get; } = new();
        public MultiplierStat Size { get; } = new();
        [JO(MS.OptIn)]
        public class MultiplierStat : SimplePercentStat
        {
            /// <summary>A ceiling set by a script that no item, rune or buff goes past.</summary>
            public float? MaxTotal;
            public float Total => Math.Min((1 + _totalFlat) * (1 + _totalPercent), MaxTotal ?? float.MaxValue);
        }

        public MoveSpeed MoveSpeed { get; } = new();

        [JsonIgnore] protected internal Stat[] Stats;

        public BaseStats()
        {
            Stats ??= new Stat[]
            {
                AbilityPower,
                AcquisitionRange,
                Armor,
                ArmorPenetration,
                AttackDamage,
                AttackSpeedMultiplier,
                CooldownReduction,
                CriticalChance,
                CriticalDamage,
                GoldGivenOnDeath,
                GoldPerSecond,
                HealthPoints,
                HealthRegeneration,
                LifeSteal,
                MagicPenetration,
                MagicResist,
                ManaPoints,
                ManaRegeneration,
                PerceptionRange,
                Range,
                Size,
                SpellVamp,
                Tenacity,
                PhysicalReduction,
                MagicalReduction,
                MissChance,
                DodgeChance
            };
        }
    }
}
