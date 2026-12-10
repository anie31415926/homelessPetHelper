using System;
using System.Collections.Generic;

namespace HomelessPetHelper.Modules.Siege.UI
{
    /// <summary>
    /// Presentation-only sound mapping for one unit visual. A null cue keeps that moment silent;
    /// gain, voice limits and cooldowns stay in the audio catalog policy.
    /// </summary>
    public readonly struct SiegeUnitSoundProfile
    {
        public string DeployCue { get; }
        public string MoveCue { get; }
        public double MoveStride { get; }
        public string WindupCue { get; }
        public int WindupLeadMs { get; }
        public int WindupRetriggerMs { get; }
        public string StrikeCue { get; }
        public string RamCue { get; }
        public string RetireCue { get; }
        public string SkillRiseCue { get; }
        public string SkillHitCue { get; }
        public string SkillFinisherCue { get; }

        public SiegeUnitSoundProfile(string deployCue, string moveCue, double moveStride, string windupCue,
            int windupLeadMs, int windupRetriggerMs, string strikeCue, string ramCue, string retireCue,
            string skillRiseCue = null, string skillHitCue = null, string skillFinisherCue = null)
        {
            if (moveCue != null && !(moveStride > 0))
                throw new ArgumentException("A move cue needs a positive stride.");
            if (windupCue != null && (windupLeadMs <= 0 || windupRetriggerMs <= 0))
                throw new ArgumentException("A windup cue needs a lead window and a retrigger gap.");
            DeployCue = deployCue;
            MoveCue = moveCue;
            MoveStride = moveStride;
            WindupCue = windupCue;
            WindupLeadMs = windupLeadMs;
            WindupRetriggerMs = windupRetriggerMs;
            StrikeCue = strikeCue;
            RamCue = ramCue;
            RetireCue = retireCue;
            SkillRiseCue = skillRiseCue;
            SkillHitCue = skillHitCue;
            SkillFinisherCue = skillFinisherCue;
        }
    }

    /// <summary>
    /// The single place where unit-side battle sounds are declared. Add one row per unit visual;
    /// the dispatcher in SiegePresentation reads it and nothing else needs a per-unit branch.
    /// </summary>
    public static class SiegeSoundProfiles
    {
        // DrawUnit advances its hop phase by distance / 3, so one visible landing spans 3π of lane distance.
        public const double HopStride = Math.PI * 3;

        private static readonly SiegeUnitSoundProfile Default = new SiegeUnitSoundProfile(
            deployCue: "siege.toy-drop", moveCue: null, moveStride: 0, windupCue: null, windupLeadMs: 0,
            windupRetriggerMs: 0, strikeCue: null, ramCue: "siege.fish-impact",
            retireCue: "siege.toy-retire");

        private static readonly SiegeUnitSoundProfile Fish = new SiegeUnitSoundProfile(
            deployCue: "siege.toy-drop", moveCue: "siege.fish-step", moveStride: HopStride,
            windupCue: "siege.fish-hop", windupLeadMs: 100, windupRetriggerMs: 180, strikeCue: null,
            ramCue: "siege.fish-impact", retireCue: "siege.toy-retire",
            skillRiseCue: "siege.fish-thrust-rise", skillHitCue: "siege.fish-thrust-hit",
            skillFinisherCue: "siege.fish-thrust-finisher");

        private static readonly SiegeUnitSoundProfile Duck = new SiegeUnitSoundProfile(
            deployCue: "siege.toy-drop", moveCue: "siege.fish-step", moveStride: HopStride,
            windupCue: null, windupLeadMs: 0, windupRetriggerMs: 0, strikeCue: null,
            ramCue: "siege.fish-impact", retireCue: "siege.toy-retire",
            skillHitCue: "siege.fish-thrust-hit");

        public static SiegeUnitSoundProfile For(string visual)
        {
            switch (visual)
            {
                case "fish": return Fish;
                case "duck": return Duck;
                default: return Default;
            }
        }

        /// <summary>Every cue id any row can ask for, so a contract test can check them against the catalog.</summary>
        public static IEnumerable<string> CueIds()
        {
            foreach (var profile in new[] { Default, Fish, Duck })
            {
                foreach (string cue in new[] { profile.DeployCue, profile.MoveCue, profile.WindupCue,
                    profile.StrikeCue, profile.RamCue, profile.RetireCue, profile.SkillRiseCue,
                    profile.SkillHitCue, profile.SkillFinisherCue })
                {
                    if (cue != null) yield return cue;
                }
            }
        }
    }
}
