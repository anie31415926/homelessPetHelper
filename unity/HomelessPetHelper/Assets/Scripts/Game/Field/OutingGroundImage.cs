using UnityEngine;
using UnityEngine.UI;

namespace HomelessPetHelper.Game.Field
{
    public sealed class OutingGroundImage : Image
    {
        public const float GrassMargin = 84f;
        private OutingFieldLayout _layout;
        private YardTerrainMesh _terrain;

        internal bool ConfigureTerrain(OutingFieldLayout layout)
        {
            bool rounded = layout.PointId == "yard" &&
                (layout.LayoutId == "yard.main" || layout.LayoutId == "yard.staging");
            if (_layout != layout)
            {
                _layout = layout;
                _terrain = rounded ? new YardTerrainMesh(layout) : null;
                SetVerticesDirty();
            }
            return rounded;
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            if (_terrain == null) base.OnPopulateMesh(mesh);
            else _terrain.Draw(mesh, rectTransform.rect, color);
        }
    }
}
