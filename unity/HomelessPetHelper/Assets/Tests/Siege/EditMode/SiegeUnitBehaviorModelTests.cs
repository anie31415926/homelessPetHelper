using System;
using System.Linq;
using HomelessPetHelper.Editor.Siege;
using HomelessPetHelper.Modules.Siege;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace HomelessPetHelper.Tests.Siege.EditMode
{
    public sealed class SiegeUnitBehaviorModelTests
    {
        private static SiegeCatalogData Data() => JsonUtility.FromJson<SiegeCatalogData>(
            AssetDatabase.LoadAssetAtPath<TextAsset>(SiegeTrialAssets.DataPath).text);

        [Test]
        public void LegacyConfigurationMapsToOneLayeredModelWithoutChangingValues()
        {
            var data = Data();
            var catalog = new SiegeCatalog(data);
            foreach (var legacy in data.units.Concat(data.contentUnits ?? Array.Empty<SiegeCatalogData.UnitDto>()))
            {
                var definition = catalog.Unit(legacy.id);
                Assert.That(definition.Body.MaxHp, Is.EqualTo(legacy.hp), legacy.id);
                Assert.That(definition.Body.MoveSpeed, Is.EqualTo(legacy.speed), legacy.id);
                Assert.That(definition.Attack.Damage, Is.EqualTo(legacy.damage), legacy.id);
                Assert.That(definition.Attack.IntervalMs, Is.EqualTo(legacy.attackMs), legacy.id);
                Assert.That(definition.Attack.Range, Is.EqualTo(legacy.reach), legacy.id);
                Assert.That(definition.Attack.WindupMs, Is.EqualTo(legacy.attackWindupMs), legacy.id);
                Assert.That(definition.Attack.Behavior, Is.SameAs(definition.Behaviors[0]), legacy.id);
                Assert.That(definition.Model.Additional?.Kind ?? "none", Is.EqualTo(legacy.ability), legacy.id);
            }
        }

        [Test]
        public void FishAttackAndThrustAreSeparateComposableBehaviorsWithTypedActions()
        {
            var fish = new SiegeCatalog(Data()).Unit("fish");
            Assert.That(fish.Behaviors.Count, Is.EqualTo(2));
            Assert.That(fish.Behaviors[0].Id, Is.EqualTo(SiegeUnitBehaviorSet.BasicAttackId));
            Assert.That(fish.Behaviors[0].Action, Is.TypeOf<SiegeUnitBehaviorSet.DamageAction>());
            var thrust = fish.Behaviors[1];
            Assert.That(thrust.Kind, Is.EqualTo(SiegeUnitBehaviorSet.Thrust));
            Assert.That(thrust.IntervalMs, Is.EqualTo(6000));
            Assert.That(thrust.Cast.LeadMs, Is.EqualTo(240));
            Assert.That(thrust.Cast.LockMovement, Is.True);
            var damage = (SiegeUnitBehaviorSet.DamageAction)thrust.Action;
            Assert.That(damage.Amount, Is.EqualTo(1.2));
            Assert.That(damage.RepeatCount, Is.EqualTo(3));
            Assert.That(damage.RepeatIntervalMs, Is.EqualTo(140));
        }

        [Test]
        public void BeamUnitsKeepInstantDeliveryAndOnlyChangeTheShotForm()
        {
            var data = Data();
            var catalog = new SiegeCatalog(data);
            var disc = catalog.Unit("disc");
            Assert.That(disc.Attack.Form, Is.EqualTo("beam"));
            var damage = (SiegeUnitBehaviorSet.DamageAction)disc.Attack.Behavior.Action;
            Assert.That(damage.Delivery, Is.EqualTo(SiegeUnitBehaviorSet.DeliveryKind.Beam));
            Assert.That(disc.Attack.IntervalMs, Is.EqualTo(900));
            Assert.That(disc.Attack.Range, Is.EqualTo(48));
            Assert.That(disc.Attack.WindupMs, Is.EqualTo(0));
            Assert.That(disc.MoveStyle, Is.EqualTo(SiegeUnitBehaviorSet.BodyDefinition.Float));
            Assert.That(catalog.Unit("fish").MoveStyle, Is.EqualTo(SiegeUnitBehaviorSet.BodyDefinition.Walk));
            foreach (var legacy in data.units.Concat(data.contentUnits ?? Array.Empty<SiegeCatalogData.UnitDto>()))
            {
                if (legacy.id == "disc") continue;
                Assert.That(catalog.Unit(legacy.id).Attack.Form, Is.EqualTo("melee"), legacy.id);
            }
        }

        [Test]
        public void WarpIsItsOwnBehaviourAndMovesTheBodyForwardOnCooldown()
        {
            var data = Data();
            data.rules.openingEnergy = data.rules.energyCap;
            data.rules.resourcePeriodMs = data.rules.stepMs;
            data.rules.animalBuilds = 0;
            foreach (var profile in data.animalStates) profile.periodMs = 1000000;
            foreach (var encounter in data.encounters)
            {
                encounter.holdDurationMs = 0;
                encounter.carryDurationMs = 0;
            }
            var catalog = new SiegeCatalog(data);
            var disc = catalog.Unit("disc");
            Assert.That(disc.Ability, Is.EqualTo(SiegeUnitBehaviorSet.Warp));
            var behavior = disc.Behaviors[1];
            Assert.That(behavior.Kind, Is.EqualTo(SiegeUnitBehaviorSet.Warp));
            Assert.That(behavior.IntervalMs, Is.EqualTo(6000));
            Assert.That(behavior.Targeting.Range, Is.EqualTo(120));
            Assert.That(behavior.Cast.LeadMs, Is.EqualTo(0));
            Assert.That(behavior.Cast.LockMovement, Is.False, "a blink must not freeze the body");
            Assert.That(disc.SkillDistance, Is.EqualTo(90));

            foreach (var tower in data.towerTypes)
            {
                tower.range = .01;
                tower.damage = 0;
            }
            var battle = new SiegeSession(catalog, 19, "calm", "warp", "dog");
            battle.EnableRealtime();
            int discId = DeployFirst(battle, "disc");
            var jumpTimes = new System.Collections.Generic.List<int>();
            double previous = 0;
            for (int time = 0; time < 24000; time += 50)
            {
                battle.Advance(50);
                var unit = battle.Snapshot.Units.FirstOrDefault(x => x.Id == discId);
                if (unit == null) break;
                double moved = unit.Distance - previous;
                if (moved > 5)
                {
                    jumpTimes.Add(time);
                    Assert.That(moved, Is.LessThanOrEqualTo(91.5), "the blink overshot its configured distance");
                }
                previous = unit.Distance;
            }
            Assert.That(jumpTimes.Count, Is.GreaterThan(0), "disc never warped");
            for (int i = 1; i < jumpTimes.Count; i++)
                Assert.That(jumpTimes[i] - jumpTimes[i - 1], Is.GreaterThanOrEqualTo(5900),
                    "the blink fired before its cooldown");
        }

        [Test]
        public void BehaviorSnapshotsKeepAttackAndSkillStatesDetachedFromLiveCombat()
        {
            var data = Data();
            data.rules.openingEnergy = data.rules.energyCap;
            data.rules.resourcePeriodMs = data.rules.stepMs;
            data.rules.animalBuilds = 0;
            foreach (var profile in data.animalStates) profile.periodMs = 1000000;
            foreach (var tower in data.towerTypes)
            {
                tower.range = .01;
                tower.damage = 0;
            }
            var battle = new SiegeSession(new SiegeCatalog(data), 19, "calm", "thrust", "cat");
            battle.EnableRealtime();
            int fishId = DeployFirstFish(battle);
            SiegeState.Unit castSnapshot = null;
            for (int time = 0; time < 40000 && castSnapshot == null; time += 50)
            {
                battle.Advance(50);
                var unit = battle.Snapshot.Units.Single(x => x.Id == fishId);
                var thrust = unit.Behaviors.Single(x => x.BehaviorId == SiegeUnitBehaviorSet.Thrust);
                if (thrust.RemainingRepeats > 0) castSnapshot = unit;
            }
            Assert.That(castSnapshot, Is.Not.Null, "fish never started thrust");
            var before = castSnapshot.Behaviors.Single(x => x.BehaviorId == SiegeUnitBehaviorSet.Thrust);
            Assert.That(before.RemainingRepeats, Is.EqualTo(3));
            Assert.That(castSnapshot.Behaviors.Select(x => x.BehaviorId),
                Is.EquivalentTo(new[] { SiegeUnitBehaviorSet.BasicAttackId, SiegeUnitBehaviorSet.Thrust }));

            battle.Advance(300);
            var later = battle.Snapshot.Units.Single(x => x.Id == fishId)
                .Behaviors.Single(x => x.BehaviorId == SiegeUnitBehaviorSet.Thrust);
            Assert.That(later.RemainingRepeats, Is.LessThan(before.RemainingRepeats));
            Assert.That(before.RemainingRepeats, Is.EqualTo(3), "live combat mutated an old snapshot");
            Assert.That(before.TargetId, Is.EqualTo(later.TargetId), "the committed cast changed targets");
        }

        [Test]
        public void DuckOnDamagedSqueaksToInterfereTowerOnCooldown()
        {
            var data = Data();
            data.rules.openingEnergy = data.rules.energyCap;
            data.rules.resourcePeriodMs = data.rules.stepMs;
            data.rules.animalBuilds = 0;
            foreach (var profile in data.animalStates) profile.periodMs = 1000000;
            foreach (var encounter in data.encounters)
            {
                encounter.holdDurationMs = 0;
                encounter.carryDurationMs = 0;
            }
            var catalog = new SiegeCatalog(data);
            var duck = catalog.Unit("duck");
            Assert.That(duck.Ability, Is.EqualTo(SiegeUnitBehaviorSet.Squeak));
            Assert.That(duck.Behaviors.Count, Is.EqualTo(2));
            var squeak = duck.Behaviors[1];
            Assert.That(squeak.Trigger, Is.EqualTo(SiegeUnitBehaviorSet.TriggerKind.OnDamaged));
            Assert.That(squeak.IntervalMs, Is.EqualTo(3500));
            Assert.That(squeak.Targeting.Range, Is.EqualTo(48));
            Assert.That(squeak.Cast.LockMovement, Is.False);
            Assert.That(squeak.Action, Is.TypeOf<SiegeUnitBehaviorSet.InterfereAction>());
            var interfere = (SiegeUnitBehaviorSet.InterfereAction)squeak.Action;
            Assert.That(interfere.DelayMs, Is.EqualTo(1400));
            Assert.That(interfere.CooldownMs, Is.EqualTo(6500));

            data.encounters[0].unitIds = new[] { "duck", "fish", "yarn" };
            var battle = new SiegeSession(new SiegeCatalog(data), 19, "calm", "squeak", "cat");
            battle.EnableRealtime();
            int duckId = DeployFirst(battle, "duck");
            bool squeaked = false;
            int firstSqueakAt = -1;
            int squeakCount = 0;
            for (int time = 0; time < 40000 && !squeaked; time += 50)
            {
                battle.Advance(50);
                foreach (var effect in battle.Snapshot.Effects)
                {
                    if (effect.Kind != SiegeState.EffectKind.UnitSkillHit || effect.UnitId != duckId
                        || effect.Shot != "ring") continue;
                    squeaked = true;
                    firstSqueakAt = effect.StartMs;
                    squeakCount++;
                    break;
                }
            }
            Assert.That(squeaked, Is.True, "duck never triggered squeak on damage");
            Assert.That(battle.Snapshot.Log.Any(x => x == "event.squeak"), Is.True);
            var targetTower = battle.Snapshot.Towers.First(x =>
                battle.Snapshot.Effects.Any(e => e.Kind == SiegeState.EffectKind.UnitSkillHit
                    && e.UnitId == duckId && e.TowerId == x.Id));
            Assert.That(targetTower.InterferenceReadyAtMs, Is.GreaterThanOrEqualTo(firstSqueakAt + 6500));
            Assert.That(squeakCount, Is.EqualTo(1));
        }

        private static int DeployFirstFish(SiegeSession battle) => DeployFirst(battle, "fish");

        private static int DeployFirst(SiegeSession battle, string definitionId)
        {
            var origin = battle.Catalog.Lanes[0].PointAt(0);
            for (int i = 0; i < 40; i++)
            {
                var card = battle.Snapshot.Hand[0];
                bool wanted = card.DefinitionId == definitionId;
                var order = new SiegeOrder
                {
                    SessionId = battle.Snapshot.SessionId,
                    Turn = battle.Snapshot.Turn,
                    DeployCardId = card.Id,
                    DeployPoint = origin,
                };
                Assert.That(battle.TryOrder(order, true, out string reason, out _), Is.True, reason);
                if (wanted) return battle.Snapshot.Units.Last().Id;
                battle.Advance(50);
            }
            Assert.Fail("Supply never dealt a " + definitionId + " card");
            return 0;
        }
    }
}
