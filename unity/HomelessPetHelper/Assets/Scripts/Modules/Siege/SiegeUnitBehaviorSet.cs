using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace HomelessPetHelper.Modules.Siege
{
    /// <summary>
    /// The only runtime unit definition model. Legacy UnitDto values are adapted here once; combat code
    /// consumes body, attack and composable behaviors instead of reading a flat ability parameter list.
    /// </summary>
    public sealed class SiegeUnitBehaviorSet
    {
        public const string BasicAttackId = "basicAttack";
        public const string Thrust = "thrust";
        public const string Warp = "warp";
        public const string Squeak = "squeak";

        public BodyDefinition Body { get; }
        public AttackDefinition Attack { get; }
        public IReadOnlyList<BehaviorDefinition> Behaviors { get; }
        public BehaviorDefinition Additional { get; }

        private SiegeUnitBehaviorSet(SiegeCatalogData.UnitDto data)
        {
            Body = new BodyDefinition(data.hp, data.speed, data.moveStyle);
            var basic = new BehaviorDefinition(
                BasicAttackId,
                "attack",
                TriggerKind.Interval,
                data.attackMs,
                true,
                new TargetingDefinition(TargetMode.NearestEnemy, data.reach, 1),
                new CastDefinition(data.attackWindupMs, false),
                new DamageAction(data.damage, 1, 0, BasicAttackDelivery(data)),
                0
            );
            Attack = new AttackDefinition(basic);
            var behaviors = new List<BehaviorDefinition> { basic };
            Additional = CreateAdditional(data);
            if (Additional != null) behaviors.Add(Additional);
            Behaviors = new ReadOnlyCollection<BehaviorDefinition>(behaviors);
        }

        internal static SiegeUnitBehaviorSet FromLegacy(SiegeCatalogData.UnitDto data) => new(data);

        // Delivery is rule data, not presentation: a beam still lands on the same tick, so only the form changes.
        private static DeliveryKind BasicAttackDelivery(SiegeCatalogData.UnitDto data) =>
            data.attackForm == "beam" ? DeliveryKind.Beam : DeliveryKind.Direct;

        private static BehaviorDefinition CreateAdditional(SiegeCatalogData.UnitDto data)
        {
            switch (data.ability)
            {
                case "none":
                    return null;
                case "aura":
                    return Periodic(data, TargetMode.NearbyAllies, new ShieldAction());
                case "brace":
                    return new BehaviorDefinition(
                        data.ability, data.ability, TriggerKind.OnSpawn, 0, false,
                        new TargetingDefinition(TargetMode.Self, 0, 1),
                        CastDefinition.None,
                        new BraceAction(0, true),
                        0
                    );
                case "braceAura":
                    return new BehaviorDefinition(
                        data.ability, data.ability, TriggerKind.Interval, 0, false,
                        new TargetingDefinition(TargetMode.NearbyAllies, data.abilityRadius, data.auraTargets),
                        CastDefinition.None,
                        new BraceAction(data.auraRearmMs, true),
                        1
                    );
                case "reroute":
                    return new BehaviorDefinition(
                        data.ability, data.ability, TriggerKind.Manual, 0, false,
                        new TargetingDefinition(TargetMode.Self, 0, 1),
                        CastDefinition.None,
                        new RerouteAction(),
                        1
                    );
                case "burst":
                    return new BehaviorDefinition(
                        data.ability, data.ability, TriggerKind.OnHit, 0, false,
                        new TargetingDefinition(TargetMode.CurrentTarget, 0, 1),
                        CastDefinition.None,
                        new BurstAction(data.burstHits, data.burstIntervalMs),
                        0
                    );
                case "mend":
                    return Periodic(data, TargetMode.WoundedAlly, new HealAction(data.abilityPower));
                case "interfere":
                    return OnHit(data, new InterfereAction(data.abilityPeriodMs, data.abilityCooldownMs));
                case "impact":
                    return OnHit(data, new ImpactAction(data.abilityPower));
                case Thrust:
                    return new BehaviorDefinition(
                        data.ability, data.ability, TriggerKind.Interval, data.skillCooldownMs, true,
                        new TargetingDefinition(TargetMode.NearestEnemy, data.skillRange, 1),
                        new CastDefinition(data.skillLeadMs, true),
                        new DamageAction(data.skillDamage, data.skillHits, data.skillIntervalMs, DeliveryKind.Direct),
                        0
                    );
                case Warp:
                    // Instant, so the cast lock would only steal a movement tick; the jump itself is the payoff.
                    return new BehaviorDefinition(
                        data.ability, data.ability, TriggerKind.Interval, data.skillCooldownMs, true,
                        new TargetingDefinition(TargetMode.NearestEnemy, data.skillRange, 1),
                        CastDefinition.None,
                        new WarpAction(data.skillDistance),
                        0
                    );
                case Squeak:
                    return new BehaviorDefinition(
                        data.ability, data.ability, TriggerKind.OnDamaged, data.skillCooldownMs, true,
                        new TargetingDefinition(TargetMode.NearestEnemy, data.skillRange, 1),
                        CastDefinition.None,
                        new InterfereAction(data.abilityPeriodMs, data.abilityCooldownMs),
                        data.abilityCharges
                    );
                default:
                    throw new ArgumentException("Unknown unit behavior: " + data.ability);
            }
        }

        private static BehaviorDefinition Periodic(
            SiegeCatalogData.UnitDto data,
            TargetMode target,
            ActionDefinition action
        ) => new(
            data.ability,
            data.ability,
            TriggerKind.Interval,
            data.abilityPeriodMs,
            false,
            new TargetingDefinition(target, data.abilityRadius, 0),
            CastDefinition.None,
            action,
            data.abilityCharges
        );

        private static BehaviorDefinition OnHit(SiegeCatalogData.UnitDto data, ActionDefinition action) => new(
            data.ability,
            data.ability,
            TriggerKind.OnHit,
            0,
            false,
            new TargetingDefinition(TargetMode.CurrentTarget, 0, 1),
            CastDefinition.None,
            action,
            data.abilityCharges
        );

        public sealed class BodyDefinition
        {
            public const string Walk = "walk";
            public const string Float = "float";

            public double MaxHp { get; }
            public double MoveSpeed { get; }
            /// <summary>How the body occupies the lane; presentation reads it, combat does not.</summary>
            public string MoveStyle { get; }

            internal BodyDefinition(double maxHp, double moveSpeed, string moveStyle)
            {
                MaxHp = maxHp;
                MoveSpeed = moveSpeed;
                MoveStyle = moveStyle == Float ? Float : Walk;
            }
        }

        /// <summary>A view over the basic-attack behavior, not a second copy of its values.</summary>
        public sealed class AttackDefinition
        {
            private readonly BehaviorDefinition _behavior;

            internal AttackDefinition(BehaviorDefinition behavior) => _behavior = behavior;

            public string Form => ((DamageAction)_behavior.Action).Delivery switch
            {
                DeliveryKind.Direct => "melee",
                DeliveryKind.Beam => "beam",
                _ => "thrown",
            };
            public double Damage => ((DamageAction)_behavior.Action).Amount;
            public int IntervalMs => _behavior.IntervalMs;
            public double Range => _behavior.Targeting.Range;
            public int WindupMs => _behavior.Cast.LeadMs;
            public BehaviorDefinition Behavior => _behavior;
        }

        public sealed class BehaviorDefinition
        {
            public string Id { get; }
            public string Kind { get; }
            public TriggerKind Trigger { get; }
            public int IntervalMs { get; }
            public bool RequiresTarget { get; }
            public TargetingDefinition Targeting { get; }
            public CastDefinition Cast { get; }
            public ActionDefinition Action { get; }
            public int Charges { get; }

            internal BehaviorDefinition(
                string id,
                string kind,
                TriggerKind trigger,
                int intervalMs,
                bool requiresTarget,
                TargetingDefinition targeting,
                CastDefinition cast,
                ActionDefinition action,
                int charges
            )
            {
                Id = id;
                Kind = kind;
                Trigger = trigger;
                IntervalMs = intervalMs;
                RequiresTarget = requiresTarget;
                Targeting = targeting;
                Cast = cast;
                Action = action;
                Charges = charges;
            }
        }

        public sealed class TargetingDefinition
        {
            public TargetMode Mode { get; }
            public double Range { get; }
            public int MaxTargets { get; }

            internal TargetingDefinition(TargetMode mode, double range, int maxTargets)
            {
                Mode = mode;
                Range = range;
                MaxTargets = maxTargets;
            }
        }

        public sealed class CastDefinition
        {
            public static readonly CastDefinition None = new(0, false);
            public int LeadMs { get; }
            public bool LockMovement { get; }

            internal CastDefinition(int leadMs, bool lockMovement)
            {
                LeadMs = leadMs;
                LockMovement = lockMovement;
            }
        }

        public abstract class ActionDefinition
        {
            public string Kind { get; }

            private protected ActionDefinition(string kind) => Kind = kind;
        }

        public sealed class DamageAction : ActionDefinition
        {
            public double Amount { get; }
            public int RepeatCount { get; }
            public int RepeatIntervalMs { get; }
            public DeliveryKind Delivery { get; }

            internal DamageAction(double amount, int repeatCount, int repeatIntervalMs, DeliveryKind delivery)
                : base("damage")
            {
                Amount = amount;
                RepeatCount = repeatCount;
                RepeatIntervalMs = repeatIntervalMs;
                Delivery = delivery;
            }
        }

        public sealed class ShieldAction : ActionDefinition
        {
            internal ShieldAction() : base("shield") { }
        }

        public sealed class BraceAction : ActionDefinition
        {
            public int RearmMs { get; }
            public bool GrantsSelf { get; }

            internal BraceAction(int rearmMs, bool grantsSelf) : base("brace")
            {
                RearmMs = rearmMs;
                GrantsSelf = grantsSelf;
            }
        }

        public sealed class RerouteAction : ActionDefinition
        {
            internal RerouteAction() : base("reroute") { }
        }

        public sealed class BurstAction : ActionDefinition
        {
            public int Hits { get; }
            public int IntervalMs { get; }

            internal BurstAction(int hits, int intervalMs) : base("burst")
            {
                Hits = hits;
                IntervalMs = intervalMs;
            }
        }

        public sealed class HealAction : ActionDefinition
        {
            public double Amount { get; }

            internal HealAction(double amount) : base("heal") => Amount = amount;
        }

        public sealed class InterfereAction : ActionDefinition
        {
            public int DelayMs { get; }
            public int CooldownMs { get; }

            internal InterfereAction(int delayMs, int cooldownMs) : base("interfere")
            {
                DelayMs = delayMs;
                CooldownMs = cooldownMs;
            }
        }

        public sealed class ImpactAction : ActionDefinition
        {
            public double Amount { get; }

            internal ImpactAction(double amount) : base("impact") => Amount = amount;
        }

        /// <summary>Forward displacement along the lane. Pure geometry: no damage, no target lock.</summary>
        public sealed class WarpAction : ActionDefinition
        {
            public double Distance { get; }

            internal WarpAction(double distance) : base("warp") => Distance = distance;
        }

        public enum TriggerKind
        {
            Interval,
            OnSpawn,
            OnHit,
            OnDamaged,
            Manual,
        }

        public enum TargetMode
        {
            Self,
            NearestEnemy,
            CurrentTarget,
            NearbyAllies,
            WoundedAlly,
        }

        public enum DeliveryKind
        {
            Direct,
            Projectile,
            Beam,
        }
    }
}
