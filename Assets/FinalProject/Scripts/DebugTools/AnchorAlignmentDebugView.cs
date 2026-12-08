using System.Text;
using FinalProject.Anchoring;
using TMPro;
using UnityEngine;

namespace FinalProject.DebugTools
{
    /// <summary>
    /// TEMPORARY debug visuals for tag alignment:
    ///   - a wireframe cube sitting on each anchor tag (yellow = live detection while collecting,
    ///     green = averaged pose used for the current alignment),
    ///   - an arrow from tag A to tag B through the anchor origin, drawn in the anchor's frame
    ///     (so it shows exactly what the anchor believes, including spatial-anchor corrections),
    ///   - the anchor's X/Y/Z axes at its origin (red/green/blue),
    ///   - a small status text.
    /// If the green cubes sit exactly on the printed tags, the anchor is right. Since demo day (8 Dec)
    /// everything here hides once the board is aligned and shows only while (re-)aligning.
    /// </summary>
    [DefaultExecutionOrder(100)] // After SharedWorldAnchor.LateUpdate has applied tracking corrections.
    public sealed class AnchorAlignmentDebugView : MonoBehaviour
    {
        [SerializeField] AprilTagAnchorAligner m_Aligner;

        [Tooltip("Material using the 'FinalProject/Debug/Unlit Vertex Color' shader.")]
        [SerializeField] Material m_Material;

        [Tooltip("Head transform for placing the status text. Defaults to the main camera.")]
        [SerializeField] Transform m_Head;

        [SerializeField] bool m_ShowStatusText = true;

        [Header("Look")]
        [SerializeField] float m_LineThickness = 0.002f;
        [SerializeField] float m_AxisLength = 0.08f;
        [SerializeField] Color m_LiveColor = new Color(1f, 0.85f, 0.1f);
        [SerializeField] Color m_AlignedColor = new Color(0.2f, 1f, 0.35f);
        [SerializeField] Color m_RayColor = new Color(0.1f, 0.9f, 1f);

        [Tooltip("Hide a live (yellow) cube if its tag hasn't been seen for this long.")]
        [SerializeField] float m_LiveTimeout = 0.5f;

        readonly DebugMeshBuilder m_Builder = new DebugMeshBuilder();
        readonly StringBuilder m_Text = new StringBuilder();
        Mesh m_Mesh;
        GameObject m_GeometryObject;
        TextMeshPro m_StatusLabel;
        SharedWorldAnchor m_Anchor;

        // Tag poses in anchor space, captured when the alignment was made, so they move with the anchor.
        Pose m_LocalTagA, m_LocalTagB;
        float m_TagSizeA, m_TagSizeB;
        bool m_HasAlignedTags;
        bool m_LabelPlaced;

        void Awake()
        {
            if (m_Aligner == null)
                m_Aligner = FindAnyObjectByType<AprilTagAnchorAligner>();

            m_Mesh = new Mesh { name = "Anchor Debug Geometry" };
            m_Mesh.MarkDynamic();
            m_GeometryObject = new GameObject("Anchor Debug Geometry");
            m_GeometryObject.transform.SetParent(transform, false);
            m_GeometryObject.AddComponent<MeshFilter>().sharedMesh = m_Mesh;
            var meshRenderer = m_GeometryObject.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = m_Material;
            meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;

            if (m_ShowStatusText)
                CreateStatusLabel();
        }

        void OnEnable()
        {
            if (m_GeometryObject != null) m_GeometryObject.SetActive(true);
            if (m_StatusLabel != null) m_StatusLabel.gameObject.SetActive(true);
        }

        void OnDisable()
        {
            if (m_GeometryObject != null) m_GeometryObject.SetActive(false);
            if (m_StatusLabel != null) m_StatusLabel.gameObject.SetActive(false);
            if (m_Anchor != null) m_Anchor.Aligned -= OnAnchorAligned;
            m_Anchor = null;
        }

        void OnDestroy()
        {
            if (m_Mesh != null)
                Destroy(m_Mesh);
        }

        void LateUpdate()
        {
            if (m_Aligner == null)
                return;
            if (m_Head == null && Camera.main != null)
                m_Head = Camera.main.transform;
            HookAnchor();

            // Geometry is built directly in world space.
            m_GeometryObject.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            m_GeometryObject.transform.localScale = Vector3.one;

            // Demo day (8 Dec): once aligned, the cubes, ray, axes and "Anchor aligned" text all go;
            // they come back only while (re-)aligning, where the label is the "look at the tags" prompt.
            // (Also after a manual alignment, which leaves the tag aligner Idle.)
            var anchorAligned = m_Anchor != null && m_Anchor.IsAligned;
            var showDebug = m_Aligner.State == AprilTagAnchorAligner.AlignmentState.Collecting ||
                            (m_Aligner.State == AprilTagAnchorAligner.AlignmentState.Idle && !anchorAligned);
            if (m_GeometryObject.activeSelf != showDebug)
                m_GeometryObject.SetActive(showDebug);
            if (m_StatusLabel != null && m_StatusLabel.gameObject.activeSelf != showDebug)
                m_StatusLabel.gameObject.SetActive(showDebug);
            if (!showDebug)
                return;

            m_Builder.Clear();
            DrawLiveDetections();
            DrawAlignment();
            m_Builder.ApplyTo(m_Mesh);

            if (m_StatusLabel != null)
                UpdateStatusLabel();
        }

        void HookAnchor()
        {
            var anchor = m_Aligner.Anchor;
            if (anchor == m_Anchor)
                return;
            if (m_Anchor != null) m_Anchor.Aligned -= OnAnchorAligned;
            m_Anchor = anchor;
            if (m_Anchor != null)
            {
                m_Anchor.Aligned += OnAnchorAligned;
                if (m_Anchor.IsAligned) OnAnchorAligned(m_Anchor);
            }
        }

        void OnAnchorAligned(SharedWorldAnchor anchor)
        {
            m_LocalTagA = anchor.WorldToAnchor(m_Aligner.AlignedTagPoseA);
            m_LocalTagB = anchor.WorldToAnchor(m_Aligner.AlignedTagPoseB);
            m_TagSizeA = LatestSize(m_Aligner.TagIdA);
            m_TagSizeB = LatestSize(m_Aligner.TagIdB);
            m_HasAlignedTags = true;
        }

        float LatestSize(int id) => m_Aligner.TryGetLatestObservation(id, out var observation) ? observation.SizeMeters : 0.1f;

        void DrawLiveDetections()
        {
            if (m_Aligner.State != AprilTagAnchorAligner.AlignmentState.Collecting)
                return;
            DrawLive(m_Aligner.TagIdA);
            DrawLive(m_Aligner.TagIdB);
        }

        void DrawLive(int id)
        {
            if (!m_Aligner.TryGetLatestObservation(id, out var observation))
                return;
            if (Time.unscaledTime - observation.CaptureTime > m_LiveTimeout)
                return;
            DrawTagCube(observation.WorldPose, observation.SizeMeters, m_LiveColor);
        }

        void DrawAlignment()
        {
            if (m_Anchor == null || !m_Anchor.IsAligned)
                return;

            var anchorPose = m_Anchor.WorldPose;
            m_Builder.AddAxes(anchorPose, m_AxisLength, m_LineThickness * 1.5f);

            if (!m_HasAlignedTags)
                return;

            var tagA = m_Anchor.AnchorToWorld(m_LocalTagA);
            var tagB = m_Anchor.AnchorToWorld(m_LocalTagB);
            DrawTagCube(tagA, m_TagSizeA, m_AlignedColor);
            DrawTagCube(tagB, m_TagSizeB, m_AlignedColor);

            // The ray lies in the anchor's horizontal plane, from tag A to tag B, through the origin.
            // It's the anchor's own +Z axis (before any yaw offset) made visible.
            var rayStart = m_Anchor.AnchorToWorld(Flatten(m_LocalTagA.position));
            var rayEnd = m_Anchor.AnchorToWorld(Flatten(m_LocalTagB.position));
            m_Builder.AddArrow(rayStart, rayEnd, m_LineThickness, m_RayColor);
        }

        static Vector3 Flatten(Vector3 local) => new Vector3(local.x, 0f, local.z);

        /// <summary>A cube the size of the tag, sitting on the tag (its bottom face outlines the inner white square, where the black ring starts).</summary>
        void DrawTagCube(Pose tagPose, float size, Color color)
        {
            var center = tagPose.position + tagPose.rotation * Vector3.up * (size * 0.5f);
            m_Builder.AddWireBox(center, tagPose.rotation, Vector3.one * size, m_LineThickness, color);
            // Short tick toward the tag's top edge, so its printed orientation is visible.
            m_Builder.AddBar(tagPose.position, tagPose.position + tagPose.rotation * Vector3.forward * (size * 0.5f), m_LineThickness, color);
        }

        void CreateStatusLabel()
        {
            var labelObject = new GameObject("Anchor Debug Status");
            labelObject.transform.SetParent(transform, false);
            m_StatusLabel = labelObject.AddComponent<TextMeshPro>();
            m_StatusLabel.fontSize = 0.18f;
            m_StatusLabel.alignment = TextAlignmentOptions.Center;
            m_StatusLabel.textWrappingMode = TextWrappingModes.NoWrap;
            m_StatusLabel.rectTransform.sizeDelta = new Vector2(0.6f, 0.2f);
            m_StatusLabel.color = Color.white;
        }

        void UpdateStatusLabel()
        {
            m_Text.Clear();
            var aligned = m_Anchor != null && m_Anchor.IsAligned;
            switch (m_Aligner.State)
            {
                case AprilTagAnchorAligner.AlignmentState.Collecting:
                    m_Text.Append(aligned ? "Re-aligning: look at the tags" : "Look at the tags on the table");
                    m_Text.Append('\n');
                    AppendCount(m_Aligner.TagIdA);
                    m_Text.Append("   ");
                    AppendCount(m_Aligner.TagIdB);
                    if (m_Aligner.IsHeadMovingTooFast)
                        m_Text.Append("\n<color=#FFB000>Hold your head still</color>");
                    foreach (var source in m_Aligner.Sources)
                        if (source != null && source.IsSupported)
                            m_Text.Append('\n').Append(source.StatusText);
                    if (!m_Aligner.HasSupportedSource)
                        m_Text.Append("\n<color=#FF6040>No camera access here (Quest Link has none).\nBuild to the headset to detect tags.</color>");
                    break;
                case AprilTagAnchorAligner.AlignmentState.Aligned:
                    m_Text.Append(m_Aligner.AlignedToSimulatedTags
                        ? "<color=#FFB000>Aligned to SIMULATED tags (not the printed ones)</color>"
                        : "<color=#33FF59>Anchor aligned</color>");
                    if (m_Anchor != null && m_Anchor.IsPinnedToSpatialAnchor)
                        m_Text.Append(" (pinned)");
                    break;
                default:
                    m_Text.Append("Anchor not aligned");
                    break;
            }
            m_StatusLabel.SetText(m_Text);
            PlaceStatusLabel(aligned && m_Aligner.State == AprilTagAnchorAligner.AlignmentState.Aligned);
        }

        void AppendCount(int id)
        {
            var count = m_Aligner.GetSampleCount(id);
            var done = count >= m_Aligner.SamplesPerTag;
            m_Text.Append(done ? "<color=#33FF59>" : "<color=#FFFFFF>")
                .Append("Tag ").Append(id).Append(": ").Append(count).Append('/').Append(m_Aligner.SamplesPerTag)
                .Append("</color>");
        }

        void PlaceStatusLabel(bool aboveAnchor)
        {
            if (m_Head == null)
                return;
            var labelTransform = m_StatusLabel.transform;
            Vector3 target;
            if (aboveAnchor)
            {
                target = m_Anchor.transform.position + Vector3.up * 0.15f;
                labelTransform.position = target;
            }
            else
            {
                // Lazy follow: drift toward a spot in front of and slightly below the eyes.
                var forward = Vector3.ProjectOnPlane(m_Head.forward, Vector3.up);
                if (forward.sqrMagnitude < 1e-4f) forward = m_Head.up;
                target = m_Head.position + forward.normalized * 0.7f + Vector3.down * 0.2f;
                labelTransform.position = m_LabelPlaced
                    ? Vector3.Lerp(labelTransform.position, target, 1f - Mathf.Exp(-4f * Time.unscaledDeltaTime))
                    : target;
            }
            m_LabelPlaced = true;

            var toLabel = labelTransform.position - m_Head.position;
            toLabel.y = 0f;
            if (toLabel.sqrMagnitude > 1e-4f)
                labelTransform.rotation = Quaternion.LookRotation(toLabel, Vector3.up);
        }
    }
}
