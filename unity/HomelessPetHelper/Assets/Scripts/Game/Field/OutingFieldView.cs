using System;
using HomelessPetHelper.Modules.Animals;
using HomelessPetHelper.Modules.Animals.UI;
using HomelessPetHelper.Modules.Approach;
using HomelessPetHelper.Modules.Outing.UI;
using HomelessPetHelper.Modules.WorldTime;
using HomelessPetHelper.Framework.UI.Motion;
using HomelessPetHelper.Framework.UI;
using UnityEngine;
using UnityEngine.UI;

namespace HomelessPetHelper.Game.Field
{
    /// <summary>Explicit static scene bindings shared by both phases. No rule ownership.</summary>
    public sealed class OutingFieldView : MonoBehaviour
    {
        [SerializeField] private RectTransform _frame, _grid;
        [SerializeField] private Image _background, _animal, _foreground;
        [SerializeField] private AnimalCoatView _coat;
        [SerializeField] private FieldPetMotion _petMotion;
        public void ShowAnimal(AnimalSnapshot snapshot)
        {
            if (_petMotion != null) _petMotion.ShowAnimal(snapshot);
            else _coat.Show(snapshot);
        }
        [SerializeField] private Sprite _cat, _dog;
        [SerializeField] private bool _fitPlayableArea;
        [SerializeField] private OutingFieldGraphic _terrain;
        [SerializeField] private GameObject _sceneRoot;
        [SerializeField] private MotionScope _motion;
        [SerializeField] private OutingWeatherGraphic _weatherGraphic;
        public OutingFieldLayout Layout { get; private set; }
        public OutingWeather Weather { get; private set; }
        public RectTransform Frame => _frame;
        public Image Animal => _animal;
        public FieldSceneSnapshot Snapshot { get; private set; }
        private bool _showAnimal, _roundedGround;
        public void SetPresentationPaused(bool paused)
        { if (_motion != null) _motion.SetScenePaused(paused); }

        public void SetWeather(OutingWeather weather)
        {
            Weather = Layout == null ? default : weather;
            if (_weatherGraphic != null)
                _weatherGraphic.Show(Layout?.IllustratedInterior == true ? default : Weather, _motion);
        }

        public void SetLighting(WorldTimeSnapshot time)
        {
            var tint = Color.white;
            if (Layout != null)
            {
                var worldTint = CityMapDayNight.ArtworkTintAtTime(time.MinuteOfDay, time.MinutesPerDay);
                tint = Color.Lerp(Color.white, worldTint, Layout.IllustratedInterior ? .25f : .65f);
            }
            _background.color = tint;
            if (_foreground != null) _foreground.color = tint;
        }

        public void Configure(OutingFieldLayout layout, Sprite background, bool dog, ApproachSession opening,
            FieldSceneSnapshot snapshot = null, SceneSpritePalette props = null, OutingArtwork artwork = null,
            bool showAnimal = true, Sprite animalOverride = null)
        {
            Layout = layout;
            _showAnimal = showAnimal;
            SetPresentationPaused(false);
            SetWeather(default);
            if (_petMotion != null)
            {
                _petMotion.SetVisible(false);
                bool legacy = layout != null && showAnimal && animalOverride == null;
                _petMotion.Configure(legacy && !dog, legacy && dog);
            }
            _sceneRoot.SetActive(layout != null);
            _background.gameObject.SetActive(layout != null);
            if (layout == null) { Snapshot = null; return; }
            if (background == null || (_petMotion == null && showAnimal && (dog ? _dog : _cat) == null))
                throw new InvalidOperationException("Missing field scene art.");
            _roundedGround = _background is OutingGroundImage ground && ground.ConfigureTerrain(layout);
            ConfigureBackground(background);
            ConfigureFrame(layout);
            AlignSceneArt();
            ConfigureForeground(layout.IllustratedInterior ? artwork : null);
            _animal.sprite = animalOverride != null ? animalOverride : _petMotion == null ? (dog ? _dog : _cat) : null;
            _animal.preserveAspect = true;
            var grid = layout.Grid;
            _grid.anchorMin = new Vector2(grid.x / layout.Width, 1 - grid.yMax / layout.Height);
            _grid.anchorMax = new Vector2(grid.xMax / layout.Width, 1 - grid.y / layout.Height);
            _grid.offsetMin = _grid.offsetMax = Vector2.zero;
            float animalWidth = layout.AnimalWidthFor(dog) * 1.6f;
            var point = layout.CellPoint(layout.Opening.Get(ApproachMode.Cleanup).Animal);
            _animal.rectTransform.anchorMin = new Vector2((point.x - animalWidth / 2) / layout.Width,
                1 - (point.y + animalWidth * .15f) / layout.Height);
            _animal.rectTransform.anchorMax = new Vector2((point.x + animalWidth / 2) / layout.Width,
                1 - (point.y - animalWidth) / layout.Height);
            _animal.rectTransform.pivot = new Vector2(.5f, .15f);
            _animal.rectTransform.localRotation = Quaternion.identity;
            _animal.rectTransform.localScale = Vector3.one;
            _animal.rectTransform.anchoredPosition = Vector2.zero;
            _animal.rectTransform.offsetMin = _animal.rectTransform.offsetMax = Vector2.zero;
            _terrain.Configure(layout, props, _roundedGround);
            if (snapshot != null) Show(snapshot);
            else if (opening != null) Refresh(opening);
        }

        private void ConfigureBackground(Sprite background)
        {
            _background.sprite = _roundedGround ? null : background;
            var fitter = _background.GetComponent<AspectRatioFitter>();
            fitter.enabled = !_roundedGround;
            if (_roundedGround)
            {
                _background.rectTransform.anchorMin = Vector2.zero;
                _background.rectTransform.anchorMax = Vector2.one;
            }
            else fitter.aspectRatio = background.rect.width / background.rect.height;
        }

        private void ConfigureForeground(OutingArtwork artwork)
        {
            if (_foreground == null) return;
            _foreground.sprite = artwork?.Foreground;
            _foreground.enabled = _foreground.sprite != null;
            if (!_foreground.enabled) return;
            var rect = _foreground.rectTransform;
            rect.anchorMin = artwork.ForegroundBounds.min;
            rect.anchorMax = artwork.ForegroundBounds.max;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private readonly Vector3[] _sceneCorners = new Vector3[4];

        private void OnEnable() => AlignSceneArt();

        private void LateUpdate() => AlignSceneArt();

        private void AlignSceneArt()
        {
            if (Layout == null) return;
            // The yard mesh follows the unchanged outdoor play area; the room keeps its authored crop.
            if (_roundedGround)
                AlignRect(_background.rectTransform, _frame, OutingGroundImage.GrassMargin / Layout.Height);
            else if (Layout.IllustratedInterior) AlignRect(_frame, _background.rectTransform);
        }

        private void AlignRect(RectTransform target, RectTransform reference, float overscan = 0)
        {
            var parent = (RectTransform)target.parent;
            reference.GetWorldCorners(_sceneCorners);
            var min = (Vector2)parent.InverseTransformPoint(_sceneCorners[0]) - parent.rect.min;
            var max = (Vector2)parent.InverseTransformPoint(_sceneCorners[2]) - parent.rect.max;
            float padding = (max.y - min.y + parent.rect.height) * overscan;
            min.y -= padding;
            max.y += padding;
            if ((target.offsetMin - min).sqrMagnitude > .01f) target.offsetMin = min;
            if ((target.offsetMax - max).sqrMagnitude > .01f) target.offsetMax = max;
        }

        private void ConfigureFrame(OutingFieldLayout layout)
        {
            var fitter = _frame.GetComponent<AspectRatioFitter>();
            if (layout.IllustratedInterior)
            {
                fitter.enabled = false;
                _frame.anchorMin = Vector2.zero;
                _frame.anchorMax = Vector2.one;
                return;
            }
            fitter.enabled = !_fitPlayableArea;
            if (!_fitPlayableArea) { fitter.aspectRatio = layout.Width / layout.Height; return; }
            // Presentation uses the playable bounds, while model coordinates and travel times stay intact.
            float cellHeight = layout.Grid.height / layout.Opening.Get(ApproachMode.Cleanup).Rows;
            float top = Mathf.Max(0, layout.Grid.y - cellHeight * 1.5f);
            float bottom = Mathf.Min(layout.Height, layout.Grid.yMax + cellHeight);
            float height = bottom - top;
            _frame.anchorMin = new Vector2(0, 1 - (layout.Height - top) / height);
            _frame.anchorMax = new Vector2(1, 1 + top / height);
            _frame.offsetMin = _frame.offsetMax = Vector2.zero;
        }

        public void Refresh(ApproachSession opening)
        {
            if (Layout == null) return;
            Show(new FieldSceneSnapshot(opening));
        }

        private void Show(FieldSceneSnapshot snapshot)
        {
            Snapshot = snapshot;
            if (_petMotion != null) _petMotion.SetVisible(_showAnimal && snapshot.AnimalRevealed);
            else _animal.enabled = _showAnimal && snapshot.AnimalRevealed;
            _terrain.Show(snapshot);
        }
    }
}
