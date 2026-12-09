using System.Linq;
using HomelessPetHelper.Framework.Audio;
using HomelessPetHelper.Framework.Audio.UI;
using HomelessPetHelper.Game;
using HomelessPetHelper.Modules.Siege.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace HomelessPetHelper.Tests.Audio.EditMode
{
    public sealed class AudioAssetTests
    {
        [Test]
        public void MainContentHasUniquePlayableShortEffectsWithExplicitImportSettings()
        {
            var content = AssetDatabase.LoadAssetAtPath<GameContent>("Assets/Settings/Game/GameContent.asset");
            Assert.That(content.AudioCatalog, Is.Not.Null);
            var cues = content.AudioCatalog.CreateCues();
            Assert.That(cues.Select(cue => cue.Id), Is.EquivalentTo(new[] { GameAudioCues.Tap, GameAudioCues.Open,
                GameAudioCues.Merge, GameAudioCues.RescueSuccess, GameAudioCues.Reward, GameAudioCues.Notice,
                "siege.toy-drop", "siege.paper-shot", "siege.paper-impact", "siege.toy-retire", "siege.kennel-ball",
                "siege.fish-hop", "siege.fish-impact", "siege.fish-step",
                "siege.fish-thrust-rise", "siege.fish-thrust-hit", "siege.fish-thrust-finisher" }));
            foreach (var cue in cues)
            {
                Assert.That(cue.Channel, Is.EqualTo(AudioChannel.Effects));
                Assert.That(cue.Clip, Is.Not.Null);
                Assert.That(cue.Clip.channels, Is.EqualTo(1));
                Assert.That(cue.Clip.frequency, Is.EqualTo(44100));
                Assert.That(cue.Clip.length, Is.InRange(0.02f, 2f));
                Assert.That(cue.Clip.loadState, Is.EqualTo(AudioDataLoadState.Loaded));
                Assert.That(cue.Policy.Loop, Is.False);
                var importer = (AudioImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(cue.Clip));
                Assert.That(importer.defaultSampleSettings.preloadAudioData, Is.True);
                Assert.That(importer.loadInBackground, Is.False);
                Assert.That(importer.forceToMono, Is.True);
                Assert.That(importer.defaultSampleSettings.loadType, Is.EqualTo(AudioClipLoadType.DecompressOnLoad));
                Assert.That(importer.defaultSampleSettings.compressionFormat, Is.EqualTo(AudioCompressionFormat.PCM));
            }
            var dependencies = AssetDatabase.GetDependencies("Assets/Scenes/Main.unity", true);
            Assert.That(cues.All(cue => dependencies.Contains(AssetDatabase.GetAssetPath(cue.Clip))), Is.True);
        }

        [TestCase("Assets/Prefabs/Panels/Panel_StationLoop.prefab", true)]
        [TestCase("Assets/Prefabs/Panels/Panel_CityMap.prefab", true)]
        [TestCase("Assets/Prefabs/Widgets/Widget_SiegeChoice.prefab", false)]
        public void StaticButtonsArePreparedAndReusableCellDoesNotShadowParentScope(string path, bool panel)
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var buttons = root.GetComponentsInChildren<Button>(true);
            Assert.That(buttons.Length, Is.GreaterThan(0));
            Assert.That(buttons.All(button => button.GetComponent<ButtonAudio>() != null), Is.True);
            Assert.That(root.GetComponent<AudioScope>() != null, Is.EqualTo(panel));
        }

        [Test]
        public void UnitSoundProfilesOnlyRequestRegisteredCues()
        {
            var content = AssetDatabase.LoadAssetAtPath<GameContent>("Assets/Settings/Game/GameContent.asset");
            var ids = content.AudioCatalog.CreateCues().Select(cue => cue.Id).ToList();
            foreach (string cue in SiegeSoundProfiles.CueIds())
                Assert.That(ids, Does.Contain(cue), cue + " must be registered in the audio catalog.");
            var fish = SiegeSoundProfiles.For("fish");
            Assert.That(fish.MoveCue, Is.EqualTo("siege.fish-step"));
            Assert.That(fish.MoveStride, Is.EqualTo(SiegeSoundProfiles.HopStride));
            Assert.That(fish.WindupCue, Is.EqualTo("siege.fish-hop"));
            Assert.That(fish.RamCue, Is.EqualTo("siege.fish-impact"));
            Assert.That(fish.SkillRiseCue, Is.EqualTo("siege.fish-thrust-rise"));
            Assert.That(fish.SkillHitCue, Is.EqualTo("siege.fish-thrust-hit"));
            Assert.That(fish.SkillFinisherCue, Is.EqualTo("siege.fish-thrust-finisher"));
            var other = SiegeSoundProfiles.For("yarn");
            Assert.That(other.MoveCue, Is.Null);
            Assert.That(other.WindupCue, Is.Null);
            Assert.That(other.StrikeCue, Is.Null);
            Assert.That(other.DeployCue, Is.EqualTo("siege.toy-drop"));
            Assert.That(other.RetireCue, Is.EqualTo("siege.toy-retire"));
        }
    }
}
