using System;
using System.Linq;
using static HomelessPetHelper.Modules.Siege.SiegeState;

namespace HomelessPetHelper.Modules.Siege
{
    internal static class SiegeCombat
    {
        internal static void Advance(SiegeState s, SiegeCatalog c, bool continuous = false)
        {
            s.ExpireEffects();
            s.Zones.RemoveAll(x => x.UntilMs <= s.ElapsedMs);
            SiegeAnimalCasting.Advance(s, c, continuous);
            SiegeRepair.AdvanceWork(s, c);
            SiegeUnitBehaviors.Advance(s, c);
            Move(s, c);
            SiegeDefenses.Advance(s, c);
            SiegeGuard.AdvanceEffect(s, c);
            if (
                s.AnimalState.RepairTowerId != null
                && s.Defenses.Any(x => x.Id == s.AnimalState.RepairTowerId && x.Status == TowerStatus.Destroyed)
            )
                SiegeRepair.AdvanceWork(s, c);
            RemoveLost(s, c);
            SiegeAnimalCasting.Advance(s, c, continuous);
            while (SiegeEntities.NaturalMerge(s, c)) { }
        }

        internal static void RemoveLost(SiegeState s, SiegeCatalog c)
        {
            foreach (var unit in s.Troops)
            {
                if (unit.Hp > 0) continue;
                if (s.Realtime)
                    s.EmitEffect(EffectKind.UnitLost, SiegeEntities.Position(c, unit), s.ElapsedMs + 420,
                        startMs: s.ElapsedMs, visual: c.Unit(unit.DefinitionId).Icon, unitId: unit.Id);
                SiegeEntities.Record(s, c, "event.lost");
            }
            s.Stats.Lost += s.Troops.RemoveAll(x => x.Hp <= 0);
        }

        private static void Move(SiegeState s, SiegeCatalog c)
        {
            foreach (var unit in s.Troops)
            {
                unit.FishAttackAim = null;
                if (unit.Hp <= 0 || unit.IsCarried || unit.CarriedUntilMs == s.ElapsedMs
                    || unit.HeldUntilMs > s.ElapsedMs || unit.MovementLocked)
                    continue;
                if (unit.TransitRemainingMs > 0)
                {
                    unit.TransitRemainingMs = Math.Max(0, unit.TransitRemainingMs - c.Rules.StepMs);
                    continue;
                }
                var d = c.Unit(unit.DefinitionId);
                var lane = c.Lane(unit.LaneId);
                var a = s.AnimalState;
                Tower target = null;
                double nearest = double.PositiveInfinity;
                var position = SiegeEntities.Position(c, unit);
                int windup = WindupMs(s, d);
                bool telegraph = windup > 0;
                double lookAhead = telegraph ? d.Speed * windup / 1000 : 0;
                Tower approaching = null;
                double nearestApproach = double.PositiveInfinity;
                foreach (var candidate in s.Defenses)
                {
                    if (candidate.Hp <= 0 || candidate.Status != TowerStatus.Active) continue;
                    double separation;
                    if (s.Realtime)
                    {
                        separation = position.Distance(SiegeGeometry.Position(c, candidate));
                        if (separation > d.Reach)
                        {
                            if (telegraph && separation <= d.Reach + lookAhead && separation < nearestApproach)
                            {
                                approaching = candidate;
                                nearestApproach = separation;
                            }
                            continue;
                        }
                    }
                    else
                    {
                        if (candidate.LaneId != unit.LaneId || candidate.Distance < unit.Distance - d.Reach) continue;
                        separation = candidate.Distance;
                    }
                    if (separation >= nearest) continue;
                    nearest = separation; target = candidate;
                }
                if (s.Realtime)
                {
                    MoveRealtime(s, c, unit, target, position);
                    if (telegraph && target != null)
                        PreviewAttack(s, c, unit, target, unit.NextAttackMs - s.ElapsedMs);
                    else if (approaching != null)
                    {
                        var aim = SiegeGeometry.Position(c, approaching);
                        double gap = SiegeEntities.Position(c, unit).Distance(aim);
                        double closing = nearestApproach - gap;
                        if (closing > .001)
                        {
                            double eta = (Math.Ceiling(Math.Max(0, gap - d.Reach) / closing) + 1) * c.Rules.StepMs;
                            if (eta <= windup)
                                PreviewAttack(s, c, unit, approaching,
                                    Math.Max((int)eta, unit.NextAttackMs - s.ElapsedMs));
                        }
                    }
                    continue;
                }
                bool blocked = a.GuardLane == unit.LaneId && a.GuardUntilMs > s.ElapsedMs;
                double limit = Math.Min(
                    target == null ? lane.Length : Math.Max(0, target.Distance - d.Reach * 0.65),
                    blocked ? lane.Length * c.Rules.GuardStart : lane.Length
                );
                unit.Distance = Math.Min(
                    Math.Max(unit.Distance, limit),
                    unit.Distance + d.Speed * MovementFactor(s, c, unit) * c.Rules.StepMs / 1000
                );
                if (unit.BurstHitsLeft > 0 && (target == null || target.Id != unit.BurstTowerId
                    || target.Distance - unit.Distance > d.Reach))
                {
                    unit.BurstHitsLeft = 0;
                    unit.NextAttackMs = Math.Max(unit.NextAttackMs, unit.BurstCooldownMs);
                }
                if (target != null && target.Distance - unit.Distance <= d.Reach && s.ElapsedMs >= unit.NextAttackMs)
                    AttackTower(s, c, unit, target);
                if (unit.Distance < lane.Length)
                    continue;
                s.Progress = Math.Min(c.Rules.Target, s.Progress + d.Gain);
                s.Stats.Delivered++;
                unit.Arrived = true;
                SiegeEntities.Record(s, c, "event.deliver");
            }
            s.Troops.RemoveAll(x => x.Arrived);
        }

        // Only a unit whose definition asks for a wind-up telegraphs its next hit, so the view can stage the
        // leap and the aim marker. No unit id is named here; the behaviour is pure definition data.
        private static int WindupMs(SiegeState s, SiegeUnitDefinition d) =>
            s.Realtime ? Math.Max(0, d.AttackWindupMs) : 0;

        private static void PreviewAttack(SiegeState s, SiegeCatalog c, Unit unit, Tower tower, int remaining)
        {
            if (remaining <= 0 || remaining > unit.WindupMs) return;
            unit.FishAttackAim = SiegeGeometry.Position(c, tower);
            unit.FishAttackInMs = remaining;
        }

        private static void MoveRealtime(SiegeState s, SiegeCatalog c, Unit unit, Tower target,
            SiegePoint position)
        {
            var definition = c.Unit(unit.DefinitionId);
            if (target != null)
            {
                if (s.ElapsedMs >= unit.NextAttackMs) AttackTower(s, c, unit, target);
                return;
            }
            var lane = c.Lane(unit.LaneId);
            double travel = definition.Speed * MovementFactor(s, c, unit) * c.Rules.StepMs / 1000;
            var pathPoint = lane.PointAt(unit.Distance);
            double joining = position.Distance(pathPoint);
            if (unit.FreePosition.HasValue && joining > travel)
            {
                unit.FreePosition = position.Lerp(pathPoint, travel / joining);
                return;
            }
            unit.FreePosition = null;
            bool blocked = s.AnimalState.GuardLane == unit.LaneId && s.AnimalState.GuardUntilMs > s.ElapsedMs;
            double limit = blocked ? lane.Length * c.Rules.GuardStart : lane.Length;
            unit.Distance = Math.Min(Math.Max(unit.Distance, limit), unit.Distance + Math.Max(0, travel - joining));
            if (unit.Distance < lane.Length) return;
            s.Progress = Math.Min(c.Rules.Target, s.Progress + definition.Gain);
            s.Stats.Delivered++; unit.Arrived = true;
            SiegeEntities.Record(s, c, "event.deliver");
        }

        private static double MovementFactor(SiegeState s, SiegeCatalog c, Unit unit)
        {
            double factor = 1;
            var position = SiegeEntities.Position(c, unit);
            foreach (var zone in s.Zones)
                if (position.Distance(zone.Center) <= zone.Radius)
                    factor = Math.Min(factor, zone.Factor);
            return factor;
        }

        private static void AttackTower(SiegeState s, SiegeCatalog c, Unit unit, Tower tower)
        {
            var d = c.Unit(unit.DefinitionId);
            var burst = d.Model.Additional?.Action as SiegeUnitBehaviorSet.BurstAction;
            var burstState = burst == null ? null : unit.AdditionalState;
            if (burst != null && !burstState.Used)
            {
                burstState.Used = true;
                burstState.TargetId = tower.Id;
                burstState.RemainingRepeats = burst.Hits;
                burstState.CooldownUntilMs = s.ElapsedMs + d.Attack.IntervalMs;
            }
            tower.Hp -= d.Attack.Damage + SiegeUnitBehaviors.OnTowerHit(s, c, unit, tower);
            if (burstState != null && burstState.RemainingRepeats > 0)
                burstState.RemainingRepeats--;
            unit.NextAttackMs = s.ElapsedMs + (burstState != null && burstState.RemainingRepeats > 0
                ? burst.IntervalMs
                : d.Attack.IntervalMs);
            bool wave = s.Realtime && d.Attack.WindupMs > 0;
            var hit = s.EmitEffect(kind: EffectKind.UnitShot,
                from: SiegeEntities.Position(c, unit),
                to: SiegeGeometry.Position(c, tower),
                untilMs: s.ElapsedMs + (wave ? 300 : 160),
                startMs: s.ElapsedMs, visual: d.Icon, unitId: unit.Id);
            hit.Shot = d.Attack.Form;
            if (wave) hit.TowerId = tower.Id;
            if (tower.Hp > 0)
                return;
            DestroyTower(s, c, tower);
        }

        internal static void DestroyTower(SiegeState s, SiegeCatalog c, Tower tower)
        {
            tower.Status = TowerStatus.Destroyed;
            if (s.Realtime)
                s.EmitEffect(EffectKind.TowerLost, SiegeGeometry.Position(c, tower), s.ElapsedMs + 380,
                    startMs: s.ElapsedMs, visual: c.Defense(tower).Visual);
            s.Stats.Towers++;
            SiegeEntities.Record(s, c, "event.destroyed");
        }

    }
}
