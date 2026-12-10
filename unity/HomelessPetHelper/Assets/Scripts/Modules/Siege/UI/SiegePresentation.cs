using System;
using System.Collections.Generic;
using HomelessPetHelper.Framework.UI;
using UnityEngine;
using UnityEngine.UI;
using static HomelessPetHelper.Modules.Siege.SiegeState;

namespace HomelessPetHelper.Modules.Siege.UI
{
    // Presentation only. All positions, outcomes and time come from the battle snapshot.
    internal sealed class SiegePresentation
    {
        private const int TossTravelMs = 90;
        private const int MoveGraceMs = 80;
        internal const int MaxTailMs = 430;
        private static readonly Color Paper = new Color32(251, 231, 184, 255);
        private static readonly Color Cardboard = new Color32(155, 99, 66, 255);
        private static readonly Color Dust = new Color32(252, 222, 164, 255);
        private static readonly Color Brush = new Color32(183, 92, 70, 255);
        private static readonly Color FishWave = new Color32(255, 250, 219, 255);
        // Outer crimson, hot mid ring, white-hot core: the falloff is steep so the beam stays a laser
        // instead of turning into a soft glow.
        private static readonly Color BeamHalo = new Color32(150, 20, 12, 255);
        private static readonly Color BeamOuter = new Color32(198, 32, 18, 255);
        private static readonly Color BeamMid = new Color32(244, 74, 40, 255);
        private static readonly Color BeamCore = new Color32(255, 250, 243, 255);
        private static readonly Color WarpRim = new Color32(255, 252, 246, 255);
        private readonly Dictionary<int, Track> _tracks = new Dictionary<int, Track>(96);
        private readonly Dictionary<string, Effect> _fishHits = new Dictionary<string, Effect>(24);
        private readonly List<int> _stale = new List<int>(96);
        private string _session;
        private int _sample;
        private int _startAudioThrough;
        private int _impactAudioThrough;
        private int _retireAudioThrough;

        private struct Track
        {
            public SiegePoint Point;
            public int Seen, MovedAt, WindupAt, Steps;
            public float Phase, Facing;
            public double Travel;
            public Effect Deploy, Strike, Hit, Warp;
            public SiegeUnitSoundProfile Sound;
            // Skill marks outlive one sample: the rise spans the whole cast, hits arrive one per sample.
            public Effect SkillRise;
            public int SkillHit1, SkillHit2, SkillFinisherAt;
        }

        public void Reset()
        {
            _session = null;
            _sample = _startAudioThrough = _impactAudioThrough = _retireAudioThrough = 0;
            _tracks.Clear();
            _fishHits.Clear();
        }

        public void Observe(SiegeCatalog catalog, SiegeState state, int audioNow, Action<string> play)
        {
            bool initial = _session != state.SessionId || _sample == 0;
            if (initial)
            {
                Reset();
                _session = state.SessionId;
                _startAudioThrough = _impactAudioThrough = _retireAudioThrough = state.LatestEffectSequence;
            }
            _sample++;
            _fishHits.Clear();
            for (int i = 0; i < state.Units.Count; i++)
                TrackUnit(catalog, state.Units[i], state.ElapsedMs, initial || state.Paused ? null : play);
            for (int i = 0; i < state.Effects.Count; i++)
            {
                var effect = state.Effects[i];
                TrackEffect(effect);
                if (!initial && !state.Paused && play != null) Play(effect, audioNow, play);
            }
            if (_tracks.Count == state.Units.Count) return;
            _stale.Clear();
            foreach (var entry in _tracks)
                if (entry.Value.Seen != _sample) _stale.Add(entry.Key);
            for (int i = 0; i < _stale.Count; i++) _tracks.Remove(_stale[i]);
        }

        private void TrackUnit(SiegeCatalog catalog, Unit unit, int now, Action<string> play)
        {
            var point = SiegeGeometry.Position(catalog, unit);
            var sound = SiegeSoundProfiles.For(catalog.Unit(unit.DefinitionId)?.Icon);
            if (!_tracks.TryGetValue(unit.Id, out var track))
                track.MovedAt = now - MoveGraceMs;
            else if (!unit.IsCarried)
            {
                float distance = (float)point.Distance(track.Point);
                if (distance > .01f)
                {
                    track.Phase = (track.Phase + distance / 3f) % (Mathf.PI * 2);
                    if (point.X != track.Point.X) track.Facing = point.X >= track.Point.X ? 1 : -1;
                    track.MovedAt = now;
                    TrackSteps(ref track, sound, distance, play);
                }
            }
            if (sound.WindupCue != null && unit.FishAttackAim.HasValue && !unit.IsCarried
                && unit.HeldUntilMs <= now && unit.FishAttackInMs <= sound.WindupLeadMs
                && now >= track.WindupAt)
            {
                track.WindupAt = now + sound.WindupRetriggerMs;
                play?.Invoke(sound.WindupCue);
            }
            track.Sound = sound;
            track.Point = point;
            track.Seen = _sample;
            // Effect instances belong to a reusable snapshot, so only use this sample's references.
            track.Deploy = track.Strike = track.Hit = track.Warp = null;
            _tracks[unit.Id] = track;
        }

        private static void TrackSteps(ref Track track, SiegeUnitSoundProfile sound, float distance,
            Action<string> play)
        {
            if (sound.MoveCue == null) return;
            track.Travel += distance;
            int steps = (int)(track.Travel / sound.MoveStride);
            if (steps <= track.Steps) return;
            // Advance even while muted so a pause or a rebind never releases a burst of steps.
            track.Steps = steps;
            play?.Invoke(sound.MoveCue);
        }

        private void TrackEffect(Effect effect)
        {
            if (effect.Kind == EffectKind.UnitShot && effect.TowerId != null)
                _fishHits[effect.TowerId] = effect;
            if (effect.UnitId == 0 || !_tracks.TryGetValue(effect.UnitId, out var track)) return;
            switch (effect.Kind)
            {
                case EffectKind.Deploy: track.Deploy = effect; break;
                case EffectKind.UnitShot: track.Strike = effect; break;
                case EffectKind.TowerShot: track.Hit = effect; break;
                case EffectKind.UnitSkillRise:
                    if (track.SkillRise == null || track.SkillRise.StartMs != effect.StartMs)
                        track.SkillHit1 = track.SkillHit2 = track.SkillFinisherAt = 0;
                    track.SkillRise = effect;
                    break;
                case EffectKind.UnitSkillHit:
                    if (effect.Shot == "ring") track.SkillHit1 = effect.StartMs;
                    else if (track.SkillHit1 == 0) track.SkillHit1 = effect.StartMs;
                    else track.SkillHit2 = effect.StartMs;
                    break;
                case EffectKind.UnitSkillFinisher: track.SkillFinisherAt = effect.StartMs; break;
                case EffectKind.UnitWarp: track.Warp = effect; break;
                default: return;
            }
            _tracks[effect.UnitId] = track;
        }

        private void Play(Effect effect, int now, Action<string> play)
        {
            var sound = SoundFor(effect);
            bool paper = effect.Kind == EffectKind.TowerShot && effect.Visual == "paper";
            if (effect.Sequence > _startAudioThrough)
            {
                _startAudioThrough = effect.Sequence;
                switch (effect.Kind)
                {
                    case EffectKind.Deploy: Cue(play, sound.DeployCue); break;
                    case EffectKind.TowerShot when paper: Cue(play, "siege.paper-shot"); break;
                    case EffectKind.TowerShot when effect.Visual == "kennel": Cue(play, "siege.kennel-ball"); break;
                    case EffectKind.UnitShot when effect.TowerId != null: Cue(play, sound.RamCue); break;
                    case EffectKind.UnitShot: Cue(play, sound.StrikeCue); break;
                    case EffectKind.UnitSkillRise: Cue(play, sound.SkillRiseCue); break;
                    case EffectKind.UnitSkillHit: Cue(play, sound.SkillHitCue); break;
                    case EffectKind.UnitSkillFinisher: Cue(play, sound.SkillFinisherCue); break;
                    case EffectKind.TowerLost: Cue(play, "siege.toy-retire"); break;
                    case "merge": Cue(play, "game.merge"); break;
                }
            }
            if (now - effect.StartMs < TossTravelMs) return;
            if (paper && effect.Sequence > _impactAudioThrough)
            {
                _impactAudioThrough = effect.Sequence;
                Cue(play, "siege.paper-impact");
            }
            if (effect.Kind == EffectKind.UnitLost && effect.Sequence > _retireAudioThrough)
            {
                _retireAudioThrough = effect.Sequence;
                Cue(play, sound.RetireCue);
            }
        }

        private SiegeUnitSoundProfile SoundFor(Effect effect)
        {
            if (effect.UnitId != 0 && _tracks.TryGetValue(effect.UnitId, out var track)) return track.Sound;
            return SiegeSoundProfiles.For(effect.Visual);
        }

        private static void Cue(Action<string> play, string cue)
        {
            if (cue != null) play(cue);
        }

        public void DrawUnit(VertexHelper mesh, SceneSpritePalette palette, Unit unit, string visual,
            string moveStyle, Vector2 center, float size, int now, Vector2 projection, float towerSize)
        {
            if (!_tracks.TryGetValue(unit.Id, out var track)) return;
            size *= 1.12f;
            if (track.SkillRise != null && unit.HeldUntilMs <= now && now <= track.SkillRise.UntilMs)
            {
                DrawUnitSkill(mesh, palette, visual, center, size, now, projection, track);
                return;
            }
            if (visual == "fish" && unit.HeldUntilMs <= now &&
                (track.Strike?.TowerId != null || unit.FishAttackAim.HasValue))
            {
                DrawFishAttack(mesh, palette, unit, center, size, now, projection, towerSize, track);
                return;
            }
            if (track.Warp != null && now - track.Warp.StartMs < WarpSpan(track.Warp))
            {
                DrawWarpArrival(mesh, palette, visual, center, size, now, track);
                return;
            }
            if (moveStyle == SiegeUnitBehaviorSet.BodyDefinition.Float)
            {
                DrawFloatingUnit(mesh, palette, visual, unit, center, size, now, track);
                return;
            }
            bool moving = now - track.MovedAt < MoveGraceMs && unit.HeldUntilMs <= now;
            float phase = track.Phase + unit.Id * .7f;
            float wave = moving ? Mathf.Sin(phase) : 0;
            float hop = 0, angle = 0, stretch = 1;
            switch (visual)
            {
                case "yarn": case "yarnLion": case "pinwheel": case "boneWheel": case "triDisc":
                    angle = phase * (track.Facing < 0 ? 1 : -1); hop = Mathf.Abs(wave) * .08f; break;
                case "feather":
                    angle = wave * .45f; hop = .18f + (wave + 1) * .13f; break;
                case "bone": case "fish": case "bouquet":
                    angle = wave * .33f; hop = Mathf.Abs(wave) * .28f; break;
                case "duck":
                    angle = wave * .28f; hop = Mathf.Abs(wave) * .18f; break;
                default:
                    angle = wave * .23f; hop = Mathf.Abs(wave) * .14f; break;
            }
            if (track.Deploy != null)
            {
                float p = Progress(track.Deploy, now);
                hop += (1 - p) * (1 - p) * .85f;
                stretch += Mathf.Sin(p * Mathf.PI * 2) * (1 - p) * .28f - (1 - p) * .3f;
            }
            DrawShadow(mesh, center + Vector2.down * size * .54f, size, hop);
            Vector2 shift = Vector2.zero;
            if (track.Strike != null)
            {
                var strike = track.Strike;
                var direction = new Vector2((float)(strike.To.X - strike.From.X),
                    (float)(strike.From.Y - strike.To.Y)).normalized;
                shift = direction * Mathf.Sin(Progress(strike, now) * Mathf.PI) * size * .22f;
            }
            Color tint = Color.white;
            if (track.Hit != null)
            {
                float hit = Mathf.Clamp01((now - track.Hit.StartMs - TossTravelMs) / 125f);
                float jolt = Mathf.Sin(hit * Mathf.PI);
                angle += jolt * .48f;
                stretch -= jolt * .2f;
                tint = Color.Lerp(Color.white, Paper, jolt * .6f);
            }
            if (track.SkillHit1 > 0 && now >= track.SkillHit1 && now - track.SkillHit1 < 280)
            {
                float q = (now - track.SkillHit1) / 280f;
                float squash = q < .32f
                    ? -Mathf.Sin(q / .32f * Mathf.PI) * .28f
                    : Mathf.Sin((q - .32f) / .68f * Mathf.PI) * .22f;
                stretch += squash;
                hop += Mathf.Max(0, squash) * .9f;
                angle += (q < .32f ? -.22f : .14f) * (1 - q);
            }
            DrawSprite(mesh, palette, visual, center + Vector2.up * (hop * size) + shift, size * stretch, angle,
                tint);
        }

        // The rule layer owns the blink length; presentation only reads it off the effect it already has.
        private static int WarpSpan(Effect effect) => Mathf.Max(1, effect.UntilMs - effect.StartMs);

        // The body is already at the landing point in rule space; it is only hidden while the throat is
        // open, then pops out of the ring with a short overshoot.
        private static void DrawWarpArrival(VertexHelper mesh, SceneSpritePalette palette, string visual,
            Vector2 center, float size, int now, Track track)
        {
            float age = now - track.Warp.StartMs;
            float half = WarpSpan(track.Warp) * .5f;
            if (age < half) return;
            float p = Mathf.Clamp01((age - half) / half);
            float settle = (1 - p) * (1 - p);
            float lift = .34f + settle * .22f;
            DrawShadow(mesh, center + Vector2.down * size * .54f, size * .9f, lift + .25f);
            DrawSprite(mesh, palette, visual, center + Vector2.up * (lift * size), size * (1 + settle * .3f),
                settle * .45f * (track.Facing < 0 ? 1 : -1), Color.white);
        }

        // Hovering bodies never touch the lane: a slow vertical breath, a lazy roll and a shallow drift,
        // so a disc reads as floating instead of stepping.
        private static void DrawFloatingUnit(VertexHelper mesh, SceneSpritePalette palette, string visual,
            Unit unit, Vector2 center, float size, int now, Track track)
        {
            float clock = now * .001f + unit.Id * 1.7f;
            float lift = .34f + Mathf.Sin(clock * 1.9f) * .06f;
            float roll = Mathf.Sin(clock * 1.3f) * .12f;
            float sway = Mathf.Cos(clock * 1.1f) * .05f;
            float breath = 1 + Mathf.Sin(clock * 1.6f) * .035f;
            if (track.Deploy != null)
            {
                float p = Progress(track.Deploy, now);
                lift += (1 - p) * (1 - p) * .7f;
                breath += Mathf.Sin(p * Mathf.PI * 2) * (1 - p) * .2f;
            }
            Vector2 drift = new Vector2(sway * size, 0);
            if (track.Strike != null)
            {
                var strike = track.Strike;
                var direction = new Vector2((float)(strike.To.X - strike.From.X),
                    (float)(strike.From.Y - strike.To.Y)).normalized;
                float kick = Mathf.Sin(Progress(strike, now) * Mathf.PI);
                drift -= direction * (size * .16f * kick);
                roll += direction.x * .18f * kick;
                breath -= kick * .07f;
            }
            Color tint = Color.white;
            if (track.Hit != null)
            {
                float hit = Mathf.Clamp01((now - track.Hit.StartMs - TossTravelMs) / 125f);
                float jolt = Mathf.Sin(hit * Mathf.PI);
                roll += jolt * .3f;
                lift -= jolt * .06f;
                tint = Color.Lerp(Color.white, Paper, jolt * .5f);
            }
            DrawShadow(mesh, center + Vector2.down * size * .54f, size * .9f, lift + .25f);
            DrawSprite(mesh, palette, visual, center + Vector2.up * (lift * size) + drift,
                size * breath, roll, tint);
        }

        public void DrawTower(VertexHelper mesh, SceneSpritePalette palette, Tower tower, string visual,
            Vector2 point, float size, int now, int period, Vector2 projection)
        {
            float until = tower.NextAttackAtMs - now;
            float since = period - until;
            float recoil = tower.NextAttackAtMs == 0 || tower.Status != TowerStatus.Active
                ? 0 : 1 - Mathf.Clamp01(since / 145f);
            // A loaded pose is not a new warning or additional gameplay windup.
            float loaded = tower.Status != TowerStatus.Active ? 0 :
                tower.WindingUp ? 1 : until > 0 ? 1 - Mathf.Clamp01(until / 200f) : 0;
            float cock = loaded * (1 - recoil);
            Vector2 pose = point + Vector2.up * size * (recoil * .29f - cock * .10f);
            float fishBump = 0;
            float fishTilt = 0;
            if (_fishHits.TryGetValue(tower.Id, out var hit))
            {
                var direction = AttackDirection(Vector2.zero, ProjectDelta(hit.From, hit.To, projection));
                float age = (now - hit.StartMs) / 155f;
                float falloff = 1 - Mathf.Clamp01(age);
                fishBump = Mathf.Cos(age * 7) * falloff;
                pose += direction * size * (.24f * fishBump);
                fishTilt = -.11f * fishBump * Mathf.Sign(direction.x);
            }
            DrawShadow(mesh, point + Vector2.down * size * .55f, size, recoil);
            if (palette == null || !palette.TryDraw(mesh, visual, pose,
                Vector2.one * (2.2f * size * (1 - cock * .12f + recoil * .12f)),
                .22f * recoil - .12f * cock + fishTilt))
                SiegeTokenArt.Tower(mesh, visual, pose, size, tower.WindingUp);
            if (visual == "paper" && recoil > 0)
                DrawPaperFlap(mesh, pose, size, recoil);
        }

        private static void DrawFishAttack(VertexHelper mesh, SceneSpritePalette palette, Unit unit,
            Vector2 center, float size, int now, Vector2 projection, float towerSize, Track track)
        {
            Vector2 direction, pose, stretch;
            float height;
            float tilt;
            if (track.Strike?.TowerId != null)
            {
                var attack = track.Strike;
                Vector2 from = center + ProjectDelta(track.Point, attack.From, projection);
                Vector2 to = center + ProjectDelta(track.Point, attack.To, projection);
                var contact = FishContact(from, to, towerSize, out direction);
                float p = Progress(attack, now);
                float rebound = Mathf.SmoothStep(0, 1, Mathf.Clamp01(p * 1.7f));
                float tail = Mathf.Sin(p * Mathf.PI);
                stretch = new Vector2(1 + .17f * (1 - rebound), 1 - .16f * (1 - rebound));
                pose = Vector2.Lerp(contact - direction * (size * .86f * stretch.x), center, rebound)
                    - direction * size * (.25f * tail);
                height = .35f * (1 - rebound) + .12f * tail;
                pose += Vector2.up * size * (.26f * tail);
                tilt = -.26f * tail;
            }
            else
            {
                float prep = 1 - Mathf.Clamp01(unit.FishAttackInMs / (float)Mathf.Max(1, unit.WindupMs));
                float leap = Mathf.Clamp01((115 - unit.FishAttackInMs) / 115f);
                float load = Mathf.Sin(prep * Mathf.PI);
                var aim = center + ProjectDelta(track.Point, unit.FishAttackAim.Value, projection);
                var contact = FishContact(center, aim, towerSize, out direction);
                var loaded = center - direction * size * (.4f * load);
                pose = Vector2.Lerp(loaded, contact - direction * (size * .99f), leap);
                height = Mathf.Sin(leap * Mathf.PI * .76f) * .76f;
                pose += Vector2.up * size * height;
                stretch = new Vector2(1 - .22f * load + .17f * leap, 1 - .24f * load);
                tilt = .22f * load - .22f * leap;
            }
            DrawShadow(mesh, center + Vector2.down * size * .54f, size, height);
            float angle = Mathf.Atan2(direction.y, direction.x) + tilt * Mathf.Sign(direction.x);
            if (direction.x < 0) stretch.y = -stretch.y;
            if (palette == null || !palette.TryDraw(mesh, "fish", pose, Vector2.one * size * 2, angle,
                stretch: stretch))
                SiegeTokenArt.Draw(mesh, "fish", pose, size, angle);
        }

        private static Vector2 ProjectDelta(SiegePoint from, SiegePoint to, Vector2 projection) =>
            Vector2.Scale(new Vector2((float)(to.X - from.X), (float)(from.Y - to.Y)), projection);

        // One continuous leap for the whole cast: crouch, rise, three stabs, then the landing finisher.
        // Nothing here reads the ability name; any unit that emits the skill events gets this pose.
        private static void DrawUnitSkill(VertexHelper mesh, SceneSpritePalette palette, string visual,
            Vector2 center, float size, int now, Vector2 projection, Track track)
        {
            var rise = track.SkillRise;
            var from = center + ProjectDelta(track.Point, rise.From, projection);
            var to = center + ProjectDelta(track.Point, rise.To, projection);
            var direction = AttackDirection(from, to);
            float span = Mathf.Max(1, rise.UntilMs - rise.StartMs);
            float p = Mathf.Clamp01((now - rise.StartMs) / span);
            float air = Mathf.SmoothStep(0, 1, Mathf.Clamp01(p / .22f))
                * (1 - Mathf.SmoothStep(0, 1, Mathf.Clamp01((p - .68f) / .32f)));
            float crouch = Mathf.Sin(Mathf.Clamp01(p / .16f) * Mathf.PI) * (p < .16f ? 1 : 0);
            float jab = Mathf.Max(Pulse(now, track.SkillHit1, 120), Pulse(now, track.SkillHit2, 120));
            float heavy = Pulse(now, track.SkillFinisherAt, 180);
            float lunge = .34f * jab + .58f * heavy;
            Vector2 pose = center + direction * (size * lunge) + Vector2.up * (size * air * .95f)
                - direction * (size * .16f * crouch);
            pose += Vector2.down * (size * .18f * crouch);
            // A short tremble right after the finisher so the landing reads as hitting the ground.
            int landing = now - track.SkillFinisherAt;
            if (track.SkillFinisherAt != 0 && landing >= 0 && landing < 260)
                pose += new Vector2(Mathf.Sin(landing * .11f) * size * .06f * (1 - landing / 260f), 0);
            Vector2 stretch = new Vector2(1 - .2f * crouch + .16f * jab + .26f * heavy,
                1 - .22f * crouch - .14f * jab - .2f * heavy);
            float tilt = -.28f * jab - .42f * heavy + .18f * air - .24f * crouch;
            DrawShadow(mesh, center + Vector2.down * size * .54f, size, air * .9f);
            float angle = Mathf.Atan2(direction.y, direction.x) + tilt * Mathf.Sign(direction.x);
            if (direction.x < 0) stretch.y = -stretch.y;
            if (palette == null || !palette.TryDraw(mesh, visual, pose, Vector2.one * size * 2, angle,
                stretch: stretch))
                SiegeTokenArt.Draw(mesh, visual, pose, size, angle);
        }

        // Sharp one-shot pulse: 0 before the mark, peaks on it, gone after the window.
        private static float Pulse(int now, int at, int window)
        {
            if (at == 0 || now < at) return 0;
            return Mathf.Sin(Mathf.Clamp01(1 - (now - at) / (float)window) * Mathf.PI / 2);
        }

        // A thrust reads as pierced air, not a blade arc: one ring of displaced air snaps out from the
        // point of contact, a thinner ring trails it, and a couple of straight streaks stay on the
        // thrust axis so the direction never gets ambiguous.
        private static void DrawThrustPierce(VertexHelper mesh, Vector2 from, Vector2 to, float size, int age,
            bool heavy)
        {
            int life = heavy ? 300 : 160;
            if (age < 0 || age >= life) return;
            var contact = FishContact(from, to, size, out var direction);
            var side = new Vector2(-direction.y, direction.x);
            float p = age / (float)life;
            float grow = 1 - (1 - p) * (1 - p);
            float alpha = (1 - p) * (1 - p);
            float radius = size * ((heavy ? .86f : .5f) + grow * (heavy ? .98f : .64f));
            Vector2 ringCenter = contact + direction * (size * (.03f + .12f * p));
            Polygon(mesh, ringCenter, new Vector2(1.1f, .84f) * radius * .72f, 0,
                Fade(Cardboard, alpha * .2f), 12);
            ThrustRing(mesh, ringCenter, direction, side, radius, size * (heavy ? .15f : .09f),
                Fade(FishWave, alpha), 14);
            if (p > .16f)
            {
                float tail = Mathf.Clamp01((p - .16f) / .84f);
                ThrustRing(mesh, contact, direction, side, radius * .82f, size * .05f,
                    Fade(heavy ? Cardboard : FishWave, (1 - tail) * (1 - tail) * .6f), 12);
            }
            for (int i = -1; i <= 1; i++)
            {
                Vector2 head = contact + (direction * (.1f + .34f * p) + side * (i * .15f)) * size;
                Vector2 ray = direction * size * (.5f - .28f * p) * (heavy ? 1.3f : 1);
                Vector2 width = side * size * .04f;
                Quad(mesh, head - width, head + width, head + ray + width * .3f, head + ray,
                    Fade(i == 0 ? FishWave : Dust, alpha * .85f));
            }
            if (heavy)
                Chips(mesh, contact + Vector2.down * size * .2f, direction * .3f, size, p, Cardboard, 41, 4);
        }

        private static void ThrustRing(VertexHelper mesh, Vector2 center, Vector2 along, Vector2 across,
            float radius, float width, Color color, int segments)
        {
            float inner = Mathf.Clamp01(1 - width / Mathf.Max(.001f, radius));
            for (int i = 0; i < segments; i++)
            {
                float a0 = i * Mathf.PI * 2 / segments, a1 = (i + 1) * Mathf.PI * 2 / segments;
                Vector2 outer0 = ThrustRingPoint(center, along, across, radius, a0);
                Vector2 outer1 = ThrustRingPoint(center, along, across, radius, a1);
                Vector2 inner0 = ThrustRingPoint(center, along, across, radius * inner, a0);
                Vector2 inner1 = ThrustRingPoint(center, along, across, radius * inner, a1);
                Quad(mesh, inner0, inner1, outer1, outer0, color);
            }
        }

        // Slightly longer along the thrust axis than across it, and flattened vertically to sit on the
        // same ground plane the shadow uses.
        private static Vector2 ThrustRingPoint(Vector2 center, Vector2 along, Vector2 across, float radius,
            float angle)
        {
            Vector2 local = along * (Mathf.Cos(angle) * 1.1f) + across * (Mathf.Sin(angle) * .86f);
            local.y *= .84f;
            return center + local * radius;
        }

        private static Vector2 AttackDirection(Vector2 from, Vector2 to) =>
            (to - from).sqrMagnitude > .001f ? (to - from).normalized : Vector2.right;

        private static Vector2 FishContact(Vector2 from, Vector2 to, float size, out Vector2 direction)
        {
            direction = AttackDirection(from, to);
            return to - direction * Mathf.Min(size * .72f, Vector2.Distance(from, to) * .5f);
        }

        private static void DrawPaperFlap(VertexHelper mesh, Vector2 pose, float size, float recoil)
        {
            Vector2 hinge = pose + new Vector2(-.24f, .53f) * size;
            Vector2 width = Vector2.right * size * .46f;
            Vector2 lifted = new Vector2(-.34f, .46f) * (size * recoil);
            Quad(mesh, hinge, hinge + lifted, hinge + width + lifted * .7f, hinge + width,
                Fade(Cardboard, recoil * .8f));
        }

        public bool DrawEffect(VertexHelper mesh, SceneSpritePalette palette, Effect effect,
            Vector2 from, Vector2 to, Vector2 axes, float size, int now)
        {
            float p = Progress(effect, now);
            switch (effect.Kind)
            {
                case EffectKind.Deploy:
                    Chips(mesh, from, Vector2.up * .35f, size * .7f, p, Dust, effect.Sequence, 4); return true;
                case EffectKind.UnitLost:
                    int vanish = effect.StartMs + TossTravelMs;
                    float fade = Mathf.Clamp01((now - vanish) / (float)(effect.UntilMs - vanish));
                    DrawRetirement(mesh, palette, effect, from, size * .83f, fade, now >= vanish); return true;
                case EffectKind.TowerLost:
                    DrawRetirement(mesh, palette, effect, from, size, p, true); return true;
                case EffectKind.UnitShot:
                    if (effect.Shot == "beam")
                    {
                        DrawBeam(mesh, from, to, size, now - effect.StartMs);
                        return true;
                    }
                    if (effect.TowerId != null)
                    {
                        DrawFishWave(mesh, from, to, size, now - effect.StartMs);
                        return true;
                    }
                    Chips(mesh, to, (to - from).normalized * .3f, size * .65f, p,
                        Cardboard, effect.Sequence, 3); return true;
                case EffectKind.TowerShot when effect.Visual != null && effect.Visual != "legacy":
                    DrawToss(mesh, effect, from, to, size, now - effect.StartMs); return true;
                case EffectKind.UnitSkillRise:
                    Chips(mesh, from, Vector2.up * .5f, size * .55f, p, Dust, effect.Sequence, 3);
                    return true;
                case EffectKind.UnitSkillHit:
                    if (effect.Shot == "ring") DrawSqueakRing(mesh, from, to, size, now - effect.StartMs);
                    else DrawThrustPierce(mesh, from, to, size, now - effect.StartMs, false);
                    return true;
                case EffectKind.UnitSkillFinisher:
                    DrawThrustPierce(mesh, from, to, size, now - effect.StartMs, true); return true;
                case EffectKind.UnitWarp:
                    DrawWarp(mesh, from, to, size, now - effect.StartMs, Mathf.Max(1, effect.UntilMs - effect.StartMs));
                    return true;
                case "sweep":
                case "push":
                    DrawBrush(mesh, from, axes, p, effect.Kind == "push"); return true;
                default: return false;
            }
        }

        private static void DrawBeam(VertexHelper mesh, Vector2 from, Vector2 to, float size, int age)
        {
            if (age < 0 || age >= 150) return;
            float p = age / 150f;
            Vector2 origin = from + Vector2.up * size * .32f;
            Vector2 delta = to - origin;
            float length = delta.magnitude;
            if (length < .001f) return;
            Vector2 direction = delta / length;
            Vector2 side = new Vector2(-direction.y, direction.x);
            float reach = Mathf.Clamp01(p / .22f);
            float fade = p < .55f ? 1 : 1 - (p - .55f) / .45f;
            Vector2 tip = origin + direction * (length * reach);
            // The falloff sits in the width: a wide dull crimson shell, a hot ring, then a thin white core.
            float core = size * Mathf.Lerp(.10f, .04f, p);
            Quad(mesh, origin + side * (core * 2.6f), tip + side * (core * 2.3f),
                tip - side * (core * 2.3f), origin - side * (core * 2.6f), Fade(BeamHalo, .22f * fade));
            Quad(mesh, origin + side * (core * 1.85f), tip + side * (core * 1.55f),
                tip - side * (core * 1.55f), origin - side * (core * 1.85f), Fade(BeamOuter, .78f * fade));
            Quad(mesh, origin + side * core, tip + side * (core * .72f),
                tip - side * (core * .72f), origin - side * core, Fade(BeamMid, .92f * fade));
            Quad(mesh, origin + side * (core * .52f), tip + side * (core * .3f),
                tip - side * (core * .3f), origin - side * (core * .52f), Fade(BeamCore, .96f * fade));
            if (p < .45f)
            {
                float flare = .26f * (1 - p / .45f);
                Polygon(mesh, origin, Vector2.one * size * flare * 1.5f, 0,
                    Fade(BeamOuter, .5f * (1 - p / .45f)), 10);
                Polygon(mesh, origin, Vector2.one * size * flare, 0,
                    Fade(BeamCore, .8f * (1 - p / .45f)), 10);
            }
            if (reach < 1) return;
            float q = Mathf.Clamp01((p - .22f) / .78f);
            DrawRing(mesh, to, size * (.22f + .85f * q), size * .06f, Fade(BeamMid, (1 - q) * .9f), 16);
            DrawRing(mesh, to, size * (.16f + .6f * q), size * .025f, Fade(BeamCore, (1 - q) * .7f), 12);
            for (int i = -1; i <= 1; i++)
            {
                Vector2 ray = (direction * .8f + side * (i * .95f)) * size * (.35f + .5f * q);
                Vector2 width = side * size * .05f;
                Quad(mesh, to + width, to - width, to + ray - width, to + ray + width,
                    Fade(BeamCore, (1 - q) * .78f));
            }
        }

        private static void DrawWarp(VertexHelper mesh, Vector2 from, Vector2 to, float size, int age, int span)
        {
            if (age < 0 || age >= span) return;
            float half = span * .5f;
            float lift = size * .34f;
            if (age < half)
            {
                // Collapse: the ring closes on the body until nothing is left.
                float k = age / half;
                DrawRing(mesh, from + Vector2.up * lift, size * (.98f - .42f * k), size * .07f,
                    Fade(WarpRim, 1 - k * .25f), 18);
                DrawRing(mesh, from + Vector2.up * lift, size * (.72f - .4f * k), size * .04f,
                    Fade(BeamOuter, 1 - k), 12);
                return;
            }
            // Release: two offset rings open at the landing point and a short vertical smear hangs there.
            float q = (age - half) / half;
            Vector2 mouth = to + Vector2.up * lift;
            float fade = 1 - q;
            DrawRing(mesh, mouth, size * (.32f + .92f * q), size * (.09f - .05f * q),
                Fade(WarpRim, fade * .95f), 18);
            DrawRing(mesh, mouth, size * (.5f + 1.15f * q), size * .035f, Fade(BeamOuter, fade * .8f), 14);
            float smear = size * .55f * fade;
            Quad(mesh, mouth + new Vector2(-size * .05f, smear), mouth + new Vector2(size * .05f, smear),
                mouth + new Vector2(size * .05f, -smear * .4f), mouth + new Vector2(-size * .05f, -smear * .4f),
                Fade(BeamMid, fade * .35f));
        }

        private static void DrawRing(VertexHelper mesh, Vector2 center, float radius, float thickness,
            Color color, int count)
        {
            for (int i = 0; i < count; i++)
            {
                float a0 = i * Mathf.PI * 2 / count, a1 = (i + 1) * Mathf.PI * 2 / count;
                Vector2 d0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0));
                Vector2 d1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1));
                Quad(mesh, center + d0 * (radius - thickness), center + d1 * (radius - thickness),
                    center + d1 * (radius + thickness), center + d0 * (radius + thickness), color);
            }
        }

        private static void DrawSqueakRing(VertexHelper mesh, Vector2 from, Vector2 to, float size, int age)
        {
            if (age < 0 || age >= 280) return;
            float p = age / 280f;
            float fade = 1 - p;
            var origin = from + Vector2.up * size * .26f;
            DrawRing(mesh, origin, size * (.42f + 1.25f * p), size * .07f, Fade(FishWave, fade * .88f), 16);
            DrawRing(mesh, origin, size * (.25f + .85f * p), size * .04f, Fade(BeamCore, fade * .75f), 14);
            DrawRing(mesh, to, size * (.20f + .55f * p), size * .045f, Fade(FishWave, fade * .72f), 12);
        }

        private static void DrawFishWave(VertexHelper mesh, Vector2 from, Vector2 to, float size, int age)
        {
            if (age < 0 || age >= 230) return;
            var contact = FishContact(from, to, size, out var direction);
            var side = new Vector2(-direction.y, direction.x);
            float p = age / 230f;
            float spread = 1 - (1 - p) * (1 - p);
            float alpha = (1 - p) * (1 - p);
            Vector2 crest = contact + direction * (size * (.08f + .73f * spread));
            float radius = size * (.65f + 1.43f * spread);
            for (int i = 0; i < 10; i++)
            {
                float a = (i - 5) * .24f, b = a + .24f;
                Vector2 edgeA = FishWaveEdge(crest, direction, side, radius, a);
                Vector2 edgeB = FishWaveEdge(crest, direction, side, radius, b);
                Vector2 rimA = direction * size * (.06f + .31f * Mathf.Cos(a)) * (1 - .45f * p);
                Vector2 rimB = direction * size * (.06f + .31f * Mathf.Cos(b)) * (1 - .45f * p);
                Quad(mesh, edgeA + rimA * .16f, edgeB + rimB * .16f, edgeB - rimB * 1.3f,
                    edgeA - rimA * 1.3f, Fade(Cardboard, alpha * .72f));
                Quad(mesh, edgeA, edgeB, edgeB - rimB, edgeA - rimA, Fade(FishWave, alpha));
            }
            for (int i = -1; i <= 1; i++)
            {
                Vector2 line = contact + (direction * (.22f + spread) + side * (i * (.44f + spread))) * size;
                Vector2 ray = (direction + side * (i * .9f)) * size * (.68f - .30f * p);
                Vector2 width = side * size * (.12f - .06f * p);
                Quad(mesh, line - width, line + width, line + ray + width * .1f, line + ray,
                    Fade(i == 0 ? FishWave : Dust, alpha));
            }
        }

        private static Vector2 FishWaveEdge(Vector2 crest, Vector2 direction, Vector2 side, float radius, float angle)
            => crest + (side * Mathf.Sin(angle) + direction * ((Mathf.Cos(angle) - 1) * .58f)) * radius;

        private static void DrawRetirement(VertexHelper mesh, SceneSpritePalette palette, Effect effect, Vector2 from,
            float size, float p, bool dust)
        {
            if (p >= 1) return;
            DrawSprite(mesh, palette, effect.Visual, from + Vector2.up * size * .5f * p,
                size * (1 - .7f * p), p * .7f, Fade(Color.white, 1 - p));
            if (dust) Chips(mesh, from, Vector2.up * .55f, size, p, Paper, effect.Sequence, 6);
        }

        private static void DrawToss(VertexHelper mesh, Effect effect, Vector2 from, Vector2 to, float size, int age)
        {
            bool crumpled = effect.Visual == "paper";
            Color material = effect.Visual switch
            {
                "kennel" => new Color32(215, 144, 95, 255),
                "thread" => new Color32(218, 141, 148, 255),
                "bubbles" => new Color32(164, 219, 226, 220),
                _ => Paper
            };
            float travel = Mathf.Clamp01(age / (float)TossTravelMs);
            from += Vector2.up * size * .37f;
            Chips(mesh, from, (to - from).normalized * .6f, size * .6f,
                Mathf.Clamp01(age / 145f), material, effect.Sequence, 3);
            if (travel < 1)
            {
                Vector2 point = Vector2.Lerp(from, to, travel) + Vector2.up * Mathf.Sin(travel * Mathf.PI) * size;
                Polygon(mesh, point, new Vector2(.42f, .36f) * size, travel * 4, Cardboard, crumpled ? 7 : 10);
                Polygon(mesh, point + Vector2.up * size * .04f, Vector2.one * size * .30f, travel * 4,
                    material, crumpled ? 6 : 9);
                if (crumpled)
                    Polygon(mesh, point + new Vector2(.02f, .09f) * size, new Vector2(.16f, .10f) * size,
                        travel * 4, Color.Lerp(material, Cardboard, .5f), 3);
                return;
            }
            Chips(mesh, to, (to - from).normalized * .55f, size,
                Mathf.Clamp01((age - TossTravelMs) / 170f), material, effect.Sequence + 23, crumpled ? 6 : 4);
        }

        private static void DrawBrush(VertexHelper mesh, Vector2 center, Vector2 axes, float p, bool push)
        {
            for (int i = 0; i < 3; i++)
            {
                float slice = Mathf.Clamp01(p * 1.45f - i * .14f);
                if (slice <= 0 || slice >= 1) continue;
                Vector2 peak = center + Vector2.Scale(new Vector2((slice * 2 - 1) * (push ? .68f : .39f),
                    (i - 1) * .15f), axes);
                Vector2 wing = Vector2.Scale(new Vector2((push ? .22f : .53f), .20f - i * .035f), axes);
                Quad(mesh, peak - wing, peak + new Vector2(-wing.x * .8f, wing.y),
                    peak + new Vector2(wing.x, wing.y * .34f), peak + new Vector2(wing.x * .45f, -wing.y * .6f),
                    Fade(Brush, Mathf.Sin(slice * Mathf.PI) * (.72f - i * .13f)));
            }
        }

        private static void Chips(VertexHelper mesh, Vector2 center, Vector2 bias, float size, float p,
            Color color, int seed, int count)
        {
            if (p >= 1) return;
            float spread = 1 - (1 - p) * (1 - p);
            for (int i = 0; i < count; i++)
            {
                float angle = i * 2.39996f + seed % 17 * .51f;
                Vector2 ray = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                Vector2 point = center + (ray + bias) * size * (.18f + spread * (1.15f + i % 3 * .27f));
                point.y -= size * p * p * .55f;
                Vector2 chip = new Vector2(.35f, .18f) * (size * (1 - p * .45f));
                Polygon(mesh, point, chip, angle + p * 2.4f,
                    Fade(i % 3 == 1 ? Cardboard : Color.Lerp(color, Cardboard, .24f), (1 - p) * .92f), 4);
            }
        }

        private static void DrawShadow(VertexHelper mesh, Vector2 center, float size, float height) =>
            Polygon(mesh, center, new Vector2(.74f, .22f) * size * (1 - Mathf.Min(.3f, height * .35f)),
                0, Fade(new Color32(73, 58, 41, 96), 1 - Mathf.Min(.55f, height * .35f)), 8);

        private static void DrawSprite(VertexHelper mesh, SceneSpritePalette palette, string visual,
            Vector2 center, float size, float angle, Color tint)
        {
            if (palette != null && palette.TryDraw(mesh, visual, center, Vector2.one * size * 2, angle, tint))
                return;
            if (tint.a >= 1) SiegeTokenArt.Draw(mesh, visual, center, size, angle);
        }

        private static float Progress(Effect effect, int now) =>
            Mathf.Clamp01((now - effect.StartMs) / (float)Math.Max(1, effect.UntilMs - effect.StartMs));

        private static Color Fade(Color color, float alpha)
        {
            color.a *= alpha;
            return color;
        }

        private static void Polygon(VertexHelper mesh, Vector2 center, Vector2 radii, float angle,
            Color color, int count)
        {
            int start = mesh.currentVertCount;
            mesh.AddVert(center, color, Vector2.zero);
            for (int i = 0; i < count; i++)
            {
                float a = angle + i * Mathf.PI * 2 / count;
                mesh.AddVert(center + Vector2.Scale(new Vector2(Mathf.Cos(a), Mathf.Sin(a)), radii),
                    color, Vector2.zero);
                mesh.AddTriangle(start, start + i + 1, start + (i + 1) % count + 1);
            }
        }

        private static void Quad(VertexHelper mesh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color color)
        {
            int start = mesh.currentVertCount;
            mesh.AddVert(a, color, Vector2.zero); mesh.AddVert(b, color, Vector2.zero);
            mesh.AddVert(c, color, Vector2.zero); mesh.AddVert(d, color, Vector2.zero);
            mesh.AddTriangle(start, start + 1, start + 2);
            mesh.AddTriangle(start, start + 2, start + 3);
        }
    }
}
