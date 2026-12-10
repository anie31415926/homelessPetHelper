using System.Collections.Generic;

namespace HomelessPetHelper.Modules.Siege
{
    /// <summary>Handwritten unit model adapter; the DTO remains generated in SiegeCatalogData.</summary>
    public sealed class SiegeUnitDefinition
    {
        public string Id { get; }
        public string NameKey { get; }
        public string DetailKey { get; }
        public string Icon { get; }
        public int Cost { get; }
        public double Gain { get; }
        public string UpgradeId { get; }
        public bool Bag { get; }
        public int MergeCount { get; }
        public SiegeUnitBehaviorSet Model { get; }
        public SiegeUnitBehaviorSet.BodyDefinition Body => Model.Body;
        public SiegeUnitBehaviorSet.AttackDefinition Attack => Model.Attack;
        public IReadOnlyList<SiegeUnitBehaviorSet.BehaviorDefinition> Behaviors => Model.Behaviors;

        // Compatibility views for existing callers. Every value below forwards into Model; there is no
        // second copy of a damage, cooldown, range or ability parameter to keep in sync.
        public double Speed => Body.MoveSpeed;
        public string MoveStyle => Body.MoveStyle;
        public double Hp => Body.MaxHp;
        public double Damage => Attack.Damage;
        public int AttackMs => Attack.IntervalMs;
        public double Reach => Attack.Range;
        public int AttackWindupMs => Attack.WindupMs;
        public string Ability => Model.Additional?.Kind ?? "none";
        public double AbilityRadius => Model.Additional?.Targeting.Range ?? 0;
        public int AbilityPeriodMs => Model.Additional?.IntervalMs ?? 0;
        public int BurstHits => (Model.Additional?.Action as SiegeUnitBehaviorSet.BurstAction)?.Hits ?? 0;
        public int BurstIntervalMs =>
            (Model.Additional?.Action as SiegeUnitBehaviorSet.BurstAction)?.IntervalMs ?? 0;
        public int AuraTargets => Model.Additional?.Targeting.MaxTargets ?? 0;
        public int AuraRearmMs => (Model.Additional?.Action as SiegeUnitBehaviorSet.BraceAction)?.RearmMs ?? 0;
        public double AbilityPower => Model.Additional?.Action switch
        {
            SiegeUnitBehaviorSet.HealAction heal => heal.Amount,
            SiegeUnitBehaviorSet.ImpactAction impact => impact.Amount,
            _ => 0,
        };
        public int AbilityCharges => Model.Additional?.Charges ?? 0;
        public int AbilityCooldownMs =>
            (Model.Additional?.Action as SiegeUnitBehaviorSet.InterfereAction)?.CooldownMs ?? 0;
        public int SkillCooldownMs => Ability == SiegeUnitBehaviorSet.Thrust ? Model.Additional.IntervalMs : 0;
        public int SkillLeadMs => Ability == SiegeUnitBehaviorSet.Thrust ? Model.Additional.Cast.LeadMs : 0;
        public int SkillHits => Ability == SiegeUnitBehaviorSet.Thrust ? SkillAction.RepeatCount : 0;
        public int SkillIntervalMs => Ability == SiegeUnitBehaviorSet.Thrust ? SkillAction.RepeatIntervalMs : 0;
        public double SkillRange => Ability == SiegeUnitBehaviorSet.Thrust ? Model.Additional.Targeting.Range : 0;
        public double SkillDamage => Ability == SiegeUnitBehaviorSet.Thrust ? SkillAction.Amount : 0;
        public double SkillDistance => Ability == SiegeUnitBehaviorSet.Warp
            ? ((SiegeUnitBehaviorSet.WarpAction)Model.Additional.Action).Distance
            : 0;
        private SiegeUnitBehaviorSet.DamageAction SkillAction =>
            (SiegeUnitBehaviorSet.DamageAction)Model.Additional.Action;

        internal SiegeUnitDefinition(SiegeCatalogData.UnitDto data)
        {
            Id = data.id;
            NameKey = data.nameKey;
            DetailKey = data.detailKey;
            Icon = data.icon;
            Cost = data.cost;
            Gain = data.gain;
            UpgradeId = data.upgradeId;
            Bag = data.bag;
            MergeCount = data.mergeCount;
            Model = SiegeUnitBehaviorSet.FromLegacy(data);
        }
    }
}
