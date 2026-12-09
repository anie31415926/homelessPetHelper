using System.Collections.Generic;
using System.Linq;
using HomelessPetHelper.Editor.Siege;
using HomelessPetHelper.Modules.Siege;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using static HomelessPetHelper.Modules.Siege.SiegeState;

namespace HomelessPetHelper.Tests.Siege.EditMode
{
    public sealed class SiegeUnitSkillTests
    {
        private readonly List<Mark> _rises = new List<Mark>();
        private readonly List<Mark> _hits = new List<Mark>();
        private readonly HashSet<int> _seen = new HashSet<int>();
        private int _finishers;

        private readonly struct Mark
        {
            internal Mark(int startMs, int unitId, string towerId)
            {
                StartMs = startMs;
                UnitId = unitId;
                TowerId = towerId;
            }

            internal int StartMs { get; }
            internal int UnitId { get; }
            internal string TowerId { get; }
        }

        private SiegeCatalogData Data() => JsonUtility.FromJson<SiegeCatalogData>(
            AssetDatabase.LoadAssetAtPath<TextAsset>(SiegeTrialAssets.DataPath).text);

        // Towers are silenced so the only thing that can spend tower hit points is the unit itself.
        private SiegeCatalogData Quiet()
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
            return data;
        }

        [Test]
        public void FishThrustNeedsNoOrderRepeatsOnItsCooldownAndSpacesThreeHits()
        {
            var battle = new SiegeSession(new SiegeCatalog(Quiet()), 19, "calm", "thrust", "cat");
            battle.EnableRealtime();
            int fishId = DeployFirstFish(battle);
            for (int time = 0; time < 40000 && _rises.Count < 2; time += 50)
            {
                battle.Advance(50);
                Collect(battle, fishId);
            }
            Assert.That(_rises.Count, Is.GreaterThanOrEqualTo(2), "fish never fired its skill twice");
            int first = _rises[0].StartMs;
            Assert.That(_rises[1].StartMs - first, Is.GreaterThanOrEqualTo(6000), "cooldown was not charged");
            var cast = _hits.Where(x => x.StartMs >= first && x.StartMs < _rises[1].StartMs).ToList();
            Assert.That(cast.Count, Is.EqualTo(3), "one cast must be exactly three hits");
            Assert.That(cast[0].StartMs - first, Is.GreaterThanOrEqualTo(240), "the first hit preceded the windup");
            Assert.That(cast[1].StartMs - cast[0].StartMs, Is.InRange(140, 200));
            Assert.That(cast[2].StartMs - cast[1].StartMs, Is.InRange(140, 200));
            Assert.That(cast.Select(x => x.TowerId).Distinct().Count(), Is.EqualTo(1), "a cast cannot switch towers");
            Assert.That(_finishers, Is.GreaterThanOrEqualTo(1), "every cast must end on one heavy stab");
            Assert.That(_rises[0].TowerId, Is.EqualTo(cast[0].TowerId), "the cast must land where it was aimed");
        }

        private int DeployFirstFish(SiegeSession battle)
        {
            var origin = battle.Catalog.Lanes[0].PointAt(0);
            for (int i = 0; i < 40; i++)
            {
                var card = battle.Snapshot.Hand[0];
                bool fish = card.DefinitionId == "fish";
                var order = new SiegeOrder
                {
                    SessionId = battle.Snapshot.SessionId,
                    Turn = battle.Snapshot.Turn,
                    DeployCardId = card.Id,
                    DeployPoint = origin
                };
                Assert.That(battle.TryOrder(order, true, out string reason, out _), Is.True, reason);
                Collect(battle, 0);
                if (fish) return battle.Snapshot.Units.Last().Id;
                battle.Advance(50);
                Collect(battle, 0);
            }
            Assert.Fail("Supply never dealt a fish card");
            return 0;
        }

        // Effects expire quickly, so every tick is harvested into a deduplicated record of the contract.
        private void Collect(SiegeSession battle, int fishId)
        {
            foreach (var effect in battle.Snapshot.Effects)
            {
                if (effect.Kind != EffectKind.UnitSkillRise && effect.Kind != EffectKind.UnitSkillHit
                    && effect.Kind != EffectKind.UnitSkillFinisher) continue;
                if (fishId != 0 && effect.UnitId != fishId) continue;
                if (!_seen.Add(effect.Sequence)) continue;
                var mark = new Mark(effect.StartMs, effect.UnitId, effect.TowerId);
                if (effect.Kind == EffectKind.UnitSkillRise) _rises.Add(mark);
                else
                {
                    _hits.Add(mark);
                    if (effect.Kind == EffectKind.UnitSkillFinisher) _finishers++;
                }
            }
        }
    }
}
