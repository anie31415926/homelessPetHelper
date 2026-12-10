using System;
using System.Linq;
using static HomelessPetHelper.Modules.Siege.SiegeState;
using Behavior = HomelessPetHelper.Modules.Siege.SiegeUnitBehaviorSet.BehaviorDefinition;
using Runtime = HomelessPetHelper.Modules.Siege.SiegeState.Unit.BehaviorState;

namespace HomelessPetHelper.Modules.Siege
{
    /// <summary>Single dispatcher for unit behaviors. Definitions decide what exists; this class executes it.</summary>
    internal static class SiegeUnitBehaviors
    {
        internal const int WarpBlinkMs = 260;
        internal static void Advance(SiegeState state, SiegeCatalog catalog)
        {
            // Keep the established stage order. Interleaving different ability kinds by unit would change
            // same-tick combat results even if every individual handler stayed identical.
            AdvanceKind(state, catalog, "aura");
            AdvanceKind(state, catalog, "braceAura");
            AdvanceKind(state, catalog, "mend");
            AdvanceKind(state, catalog, SiegeUnitBehaviorSet.Thrust);
            AdvanceKind(state, catalog, SiegeUnitBehaviorSet.Warp);
        }

        private static void AdvanceKind(SiegeState state, SiegeCatalog catalog, string kind)
        {
            if ((kind == SiegeUnitBehaviorSet.Thrust || kind == SiegeUnitBehaviorSet.Warp)
                && (!state.Realtime || state.Paused || state.Phase != BattlePhase.Running)) return;
            foreach (var unit in state.Troops)
            {
                var behavior = catalog.Unit(unit.DefinitionId).Model.Additional;
                if (behavior == null || behavior.Kind != kind) continue;
                var runtime = unit.State(behavior.Id);
                switch (behavior.Action.Kind)
                {
                    case "shield":
                        Cover(state, catalog, unit, behavior, runtime);
                        break;
                    case "brace":
                        BraceAllies(state, catalog, unit, behavior, runtime);
                        break;
                    case "heal":
                        Mend(state, catalog, unit, behavior, runtime);
                        break;
                    case "damage":
                        Thrust(state, catalog, unit, behavior, runtime);
                        break;
                    case "warp":
                        WarpJump(state, catalog, unit, behavior, runtime);
                        break;
                }
            }
        }

        internal static double OnTowerHit(
            SiegeState state,
            SiegeCatalog catalog,
            Unit unit,
            Tower tower
        )
        {
            var behavior = catalog.Unit(unit.DefinitionId).Model.Additional;
            if (behavior == null) return 0;
            var runtime = unit.State(behavior.Id);
            if (runtime.Charges <= 0) return 0;
            switch (behavior.Action)
            {
                case SiegeUnitBehaviorSet.ImpactAction impact:
                    runtime.Charges--;
                    Signal(state, catalog, unit, SiegeGeometry.Position(catalog, tower), behavior.Kind);
                    return impact.Amount;
                case SiegeUnitBehaviorSet.InterfereAction interfere:
                    if (tower.WindingUp || tower.InterferenceReadyMs > state.ElapsedMs
                        || tower.Status != TowerStatus.Active) return 0;
                    runtime.Charges--;
                    tower.NextShotMs = Math.Max(tower.NextShotMs, state.ElapsedMs) + interfere.DelayMs;
                    tower.InterferenceReadyMs = state.ElapsedMs + interfere.CooldownMs;
                    Signal(state, catalog, unit, SiegeGeometry.Position(catalog, tower), behavior.Kind);
                    return 0;
                default:
                    return 0;
            }
        }

        internal static void OnUnitDamaged(SiegeState state, SiegeCatalog catalog, Unit unit)
        {
            if (unit.Hp <= 0 || unit.IsCarried) return;
            var definition = catalog.Unit(unit.DefinitionId);
            var behavior = definition.Model.Additional;
            if (behavior == null || behavior.Trigger != SiegeUnitBehaviorSet.TriggerKind.OnDamaged) return;
            var runtime = unit.State(behavior.Id);
            if (state.ElapsedMs < runtime.NextReadyMs) return;
            if (behavior.Charges > 0 && runtime.Charges <= 0) return;
            if (behavior.Action is not SiegeUnitBehaviorSet.InterfereAction interfere) return;
            var tower = Target(state, catalog, unit, behavior);
            if (tower == null || tower.WindingUp || tower.InterferenceReadyMs > state.ElapsedMs
                || tower.Status != TowerStatus.Active) return;
            if (behavior.Charges > 0) runtime.Charges--;
            runtime.NextReadyMs = state.ElapsedMs + behavior.IntervalMs;
            tower.NextShotMs = Math.Max(tower.NextShotMs, state.ElapsedMs) + interfere.DelayMs;
            tower.InterferenceReadyMs = state.ElapsedMs + interfere.CooldownMs;
            var effect = state.EmitEffect(kind: EffectKind.UnitSkillHit,
                from: SiegeEntities.Position(catalog, unit),
                to: SiegeGeometry.Position(catalog, tower),
                untilMs: state.ElapsedMs + 280,
                startMs: state.ElapsedMs,
                visual: definition.Icon,
                unitId: unit.Id);
            effect.Shot = "ring";
            effect.TowerId = tower.Id;
            SiegeEntities.Record(state, catalog, "event.squeak");
        }

        private static void Cover(SiegeState state, SiegeCatalog catalog, Unit unit, Behavior behavior, Runtime runtime)
        {
            if (unit.IsCarried || unit.TransitRemainingMs > 0 || state.ElapsedMs < runtime.NextReadyMs) return;
            foreach (var ally in state.Troops)
            {
                if (ally.Id == unit.Id || ally.IsCarried) continue;
                if (SiegeEntities.Position(catalog, unit).Distance(SiegeEntities.Position(catalog, ally))
                    <= behavior.Targeting.Range) ally.Shield = 1;
            }
            runtime.NextReadyMs = state.ElapsedMs + behavior.IntervalMs;
        }

        private static void BraceAllies(
            SiegeState state,
            SiegeCatalog catalog,
            Unit unit,
            Behavior behavior,
            Runtime runtime
        )
        {
            if (unit.Hp <= 0 || unit.IsCarried || runtime.Charges <= 0 || unit.TransitRemainingMs > 0) return;
            var origin = SiegeEntities.Position(catalog, unit);
            var targets = state.Troops.Where(x => x.Id != unit.Id && x.Hp > 0 && !x.IsCarried && x.Brace == 0
                && state.ElapsedMs >= x.BraceReadyMs && x.TransitRemainingMs == 0
                && origin.Distance(SiegeEntities.Position(catalog, x)) <= behavior.Targeting.Range)
                .OrderBy(x => origin.Distance(SiegeEntities.Position(catalog, x)))
                .ThenBy(x => x.Id).Take(behavior.Targeting.MaxTargets).ToArray();
            if (targets.Length == 0) return;
            runtime.Charges--;
            int rearm = ((SiegeUnitBehaviorSet.BraceAction)behavior.Action).RearmMs;
            foreach (var target in targets)
            {
                target.Brace = 1;
                target.BraceRearmMs = rearm;
                state.EmitEffect(kind: "brace", from: origin, to: SiegeEntities.Position(catalog, target),
                    startMs: state.ElapsedMs, untilMs: state.ElapsedMs + 500);
            }
            SiegeEntities.Record(state, catalog, "event.braced");
        }

        private static void Mend(SiegeState state, SiegeCatalog catalog, Unit unit, Behavior behavior, Runtime runtime)
        {
            if (runtime.Charges <= 0 || !CanParticipate(unit) || runtime.NextReadyMs > state.ElapsedMs) return;
            var origin = SiegeEntities.Position(catalog, unit);
            Unit target = null;
            double nearest = behavior.Targeting.Range;
            foreach (var ally in state.Troops)
            {
                if (ally == unit || !CanParticipate(ally) || catalog.Unit(ally.DefinitionId).Hp - ally.Hp < 1) continue;
                double distance = origin.Distance(SiegeEntities.Position(catalog, ally));
                if (distance > nearest || (distance == nearest && target != null && ally.Id >= target.Id)) continue;
                nearest = distance;
                target = ally;
            }
            if (target == null)
            {
                runtime.NextReadyMs = state.ElapsedMs + 250;
                return;
            }
            double amount = ((SiegeUnitBehaviorSet.HealAction)behavior.Action).Amount;
            target.Hp = Math.Min(catalog.Unit(target.DefinitionId).Hp, target.Hp + amount);
            runtime.Charges--;
            runtime.NextReadyMs = state.ElapsedMs + behavior.IntervalMs;
            Signal(state, catalog, unit, SiegeEntities.Position(catalog, target), behavior.Kind);
        }

        private static void Thrust(
            SiegeState state,
            SiegeCatalog catalog,
            Unit unit,
            Behavior behavior,
            Runtime runtime
        )
        {
            if (unit.Hp <= 0) return;
            if (runtime.RemainingRepeats > 0)
            {
                AdvanceThrust(state, catalog, unit, behavior, runtime);
                return;
            }
            if (state.ElapsedMs < runtime.NextReadyMs) return;
            var tower = Target(state, catalog, unit, behavior);
            if (tower != null) StartThrust(state, catalog, unit, behavior, runtime, tower);
        }

        private static Tower Target(SiegeState state, SiegeCatalog catalog, Unit unit, Behavior behavior)
        {
            var position = SiegeEntities.Position(catalog, unit);
            Tower best = null;
            double nearest = behavior.Targeting.Range;
            foreach (var tower in state.Defenses)
            {
                if (tower.Hp <= 0 || tower.Status != TowerStatus.Active) continue;
                double separation = position.Distance(SiegeGeometry.Position(catalog, tower));
                if (separation > nearest) continue;
                if (separation == nearest && best != null && string.CompareOrdinal(tower.Id, best.Id) >= 0) continue;
                nearest = separation;
                best = tower;
            }
            return best;
        }

        private static void StartThrust(
            SiegeState state,
            SiegeCatalog catalog,
            Unit unit,
            Behavior behavior,
            Runtime runtime,
            Tower tower
        )
        {
            var damage = (SiegeUnitBehaviorSet.DamageAction)behavior.Action;
            runtime.TargetId = tower.Id;
            runtime.RemainingRepeats = damage.RepeatCount;
            runtime.NextActionAtMs = state.ElapsedMs + behavior.Cast.LeadMs;
            runtime.NextReadyMs = state.ElapsedMs + behavior.IntervalMs;
            int cast = behavior.Cast.LeadMs + (damage.RepeatCount + 1) * damage.RepeatIntervalMs;
            var definition = catalog.Unit(unit.DefinitionId);
            state.EmitEffect(kind: EffectKind.UnitSkillRise, from: SiegeEntities.Position(catalog, unit),
                to: SiegeGeometry.Position(catalog, tower), untilMs: state.ElapsedMs + cast,
                startMs: state.ElapsedMs, visual: definition.Icon, unitId: unit.Id).TowerId = tower.Id;
            SiegeEntities.Record(state, catalog, "event.skill");
        }

        private static void AdvanceThrust(
            SiegeState state,
            SiegeCatalog catalog,
            Unit unit,
            Behavior behavior,
            Runtime runtime
        )
        {
            var damage = (SiegeUnitBehaviorSet.DamageAction)behavior.Action;
            while (runtime.RemainingRepeats > 0 && state.ElapsedMs >= runtime.NextActionAtMs)
            {
                var tower = state.Defenses.Find(x => x.Id == runtime.TargetId);
                if (tower == null || tower.Hp <= 0 || tower.Status != TowerStatus.Active)
                {
                    Cancel(runtime);
                    return;
                }
                runtime.RemainingRepeats--;
                runtime.NextActionAtMs += damage.RepeatIntervalMs;
                bool finisher = runtime.RemainingRepeats == 0;
                var definition = catalog.Unit(unit.DefinitionId);
                state.EmitEffect(kind: finisher ? EffectKind.UnitSkillFinisher : EffectKind.UnitSkillHit,
                    from: SiegeEntities.Position(catalog, unit), to: SiegeGeometry.Position(catalog, tower),
                    untilMs: state.ElapsedMs + 240, startMs: state.ElapsedMs,
                    visual: definition.Icon, unitId: unit.Id).TowerId = tower.Id;
                tower.Hp -= damage.Amount;
                if (tower.Hp > 0) continue;
                SiegeCombat.DestroyTower(state, catalog, tower);
                Cancel(runtime);
                return;
            }
        }

        /// <summary>
        /// Jump the body forward along its own lane. This is rule state, not a presentation blink: the
        /// landing distance is committed now and every later tick reads it.
        /// </summary>
        private static void WarpJump(SiegeState state, SiegeCatalog catalog, Unit unit, Behavior behavior,
            Runtime runtime)
        {
            if (runtime.NextReadyMs > state.ElapsedMs || !CanParticipate(unit)) return;
            if (unit.HeldUntilMs > state.ElapsedMs || unit.FreePosition.HasValue) return;
            var tower = Target(state, catalog, unit, behavior);
            if (tower == null) return;
            var warp = (SiegeUnitBehaviorSet.WarpAction)behavior.Action;
            var definition = catalog.Unit(unit.DefinitionId);
            var lane = catalog.Lane(unit.LaneId);
            double limit = lane.Length;
            var animal = state.AnimalState;
            if (animal.GuardLane == unit.LaneId && animal.GuardUntilMs > state.ElapsedMs)
                limit = Math.Min(limit, lane.Length * catalog.Rules.GuardStart);
            double landing = Math.Min(unit.Distance + warp.Distance, limit);
            // Never park the body inside a tower: prefer crossing it, but never travel further than the blink.
            double band = definition.Reach * .65;
            for (int pass = 0; pass < 2; pass++)
            {
                bool snapped = false;
                foreach (var other in state.Defenses)
                {
                    if (other.Hp <= 0 || other.Status != TowerStatus.Active || other.LaneId != unit.LaneId) continue;
                    if (landing <= other.Distance - band || landing >= other.Distance + band) continue;
                    double past = other.Distance + band;
                    landing = past <= unit.Distance + warp.Distance && past <= limit
                        ? past
                        : Math.Max(unit.Distance, other.Distance - band);
                    snapped = true;
                    break;
                }
                if (!snapped) break;
            }
            if (landing <= unit.Distance + .5)
            {
                // Still walled off: retry shortly instead of spending the whole cooldown on a no-op.
                runtime.NextReadyMs = state.ElapsedMs + 250;
                return;
            }
            var from = SiegeEntities.Position(catalog, unit);
            unit.Distance = landing;
            runtime.NextReadyMs = state.ElapsedMs + behavior.IntervalMs;
            state.EmitEffect(EffectKind.UnitWarp, from, state.ElapsedMs + WarpBlinkMs,
                to: SiegeGeometry.Position(catalog, unit), startMs: state.ElapsedMs,
                visual: definition.Icon, unitId: unit.Id);
            SiegeEntities.Record(state, catalog, "event.warp");
        }

        private static void Cancel(Runtime runtime)
        {
            runtime.RemainingRepeats = 0;
            runtime.TargetId = null;
        }

        private static bool CanParticipate(Unit unit) =>
            unit.Hp > 0 && !unit.IsCarried && unit.TransitRemainingMs == 0;

        private static void Signal(
            SiegeState state,
            SiegeCatalog catalog,
            Unit unit,
            SiegePoint target,
            string kind
        ) => state.EmitEffect(kind: kind, from: SiegeEntities.Position(catalog, unit), to: target,
            startMs: state.ElapsedMs, untilMs: state.ElapsedMs + 500);
    }
}
