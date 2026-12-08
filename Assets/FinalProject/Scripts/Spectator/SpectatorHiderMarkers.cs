using System.Collections.Generic;
using FinalProject.Anchoring;
using FinalProject.Players;
using UnityEngine;

namespace FinalProject.Spectator
{
    /// <summary>
    /// A circle in each tiny player's color where they are, drawn on top of everything (Task 35, design
    /// §5.11), so the crowd sees hiders through towers and bridges. One camera-facing quad per tiny,
    /// aligned player in <see cref="PlayerRegistry"/>, at the middle of their body, using
    /// SpectatorMarker.shader. Always shown, countdown and invisibility included: the crowd is meant to
    /// know where everyone is. On the spectator camera, so it only exists on the spectator.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class SpectatorHiderMarkers : MonoBehaviour
    {
        static readonly int k_BaseColorId = Shader.PropertyToID("_BaseColor");

        // Same smoothing as TableTopAvatarView, so the circle stays on the avatar.
        const float k_SmoothingRate = 20f;

        [Tooltip("SpectatorMarker material (FinalProject/SpectatorMarker shader).")]
        [SerializeField] Material m_Material;

        [Tooltip("Circle radius in board meters (the tiny figure is about 3.8 cm tall; 4.5 cm reads from across the room on a projector).")]
        [SerializeField] float m_Radius = 0.045f;

        sealed class Marker
        {
            public Transform Transform;
            public Renderer Renderer;
            public Vector3 Shown;
            public byte Color = 255;
        }

        readonly Dictionary<int, Marker> m_Markers = new Dictionary<int, Marker>();
        readonly HashSet<int> m_Seen = new HashSet<int>();
        readonly List<int> m_Gone = new List<int>();
        MaterialPropertyBlock m_Block;

        void Awake() => m_Block = new MaterialPropertyBlock();

        void OnDestroy()
        {
            foreach (var marker in m_Markers.Values)
                if (marker.Transform != null)
                    Destroy(marker.Transform.gameObject);
            m_Markers.Clear();
        }

        void LateUpdate()
        {
            var anchor = SharedWorldAnchor.Instance;
            m_Seen.Clear();
            if (anchor != null && anchor.IsAligned)
            {
                var scale = TableTopSettings.Instance.Scale;
                var t = 1f - Mathf.Exp(-k_SmoothingRate * Time.deltaTime);
                foreach (var avatar in PlayerRegistry.All)
                {
                    if (avatar == null || !avatar.HasState)
                        continue;
                    var state = avatar.State;
                    if (!state.IsAligned || state.Mode != PlayerMode.Tiny)
                        continue;
                    m_Seen.Add(avatar.UserId);

                    var size = AvatarState.AvatarScale(state.Mode, scale);
                    var target = state.Head.position + Vector3.down * (TableTopAvatarView.BodyCenterBelowHead * size);
                    var isNew = !m_Markers.TryGetValue(avatar.UserId, out var marker);
                    if (isNew)
                        m_Markers[avatar.UserId] = marker = CreateMarker(avatar.UserId);
                    marker.Shown = isNew ? target : Vector3.Lerp(marker.Shown, target, t);
                    marker.Transform.SetPositionAndRotation(anchor.AnchorToWorld(marker.Shown), transform.rotation);
                    marker.Transform.localScale = Vector3.one * (2f * m_Radius * anchor.transform.lossyScale.x);
                    if (marker.Color != state.ColorIndex)
                    {
                        marker.Color = state.ColorIndex;
                        m_Block.SetColor(k_BaseColorId, TableTopAvatarView.PaletteColor(state.ColorIndex));
                        marker.Renderer.SetPropertyBlock(m_Block);
                    }
                }
            }

            m_Gone.Clear();
            foreach (var id in m_Markers.Keys)
                if (!m_Seen.Contains(id))
                    m_Gone.Add(id);
            foreach (var id in m_Gone)
            {
                if (m_Markers[id].Transform != null)
                    Destroy(m_Markers[id].Transform.gameObject);
                m_Markers.Remove(id);
            }
        }

        Marker CreateMarker(int userId)
        {
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = $"Hider Marker {userId}";
            Destroy(quad.GetComponent<Collider>());
            var renderer = quad.GetComponent<Renderer>();
            renderer.sharedMaterial = m_Material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return new Marker { Transform = quad.transform, Renderer = renderer };
        }
    }
}
