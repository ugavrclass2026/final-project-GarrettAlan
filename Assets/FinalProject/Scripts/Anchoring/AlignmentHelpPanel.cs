using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FinalProject.Anchoring
{
    /// <summary>
    /// In-headset instructions for the manual alignment fallback (design §5.2, Task 2 Step 2b).
    ///
    /// Shows a small panel in front of the player explaining how to align the board by hand:
    ///   - automatically, when the camera aligner has been looking for the tags for
    ///     <see cref="m_AutoShowAfterSeconds"/> without success (first alignment or a re-align),
    ///     or when no tag source can run at all;
    ///   - on demand, toggled with the left controller's Y button (H in the Editor).
    /// It hides while manual alignment is running (the label at the controller takes over) and once
    /// the board is aligned, unless the player opened it on purpose.
    ///
    /// Why automatic: on demo day the person wearing the headset may not know the fallback exists;
    /// a camera that silently never finds the tags is the exact case the fallback is for.
    /// </summary>
    [DefaultExecutionOrder(110)] // After SharedWorldAnchor and the debug view, so the panel is placed on the final head pose.
    public sealed class AlignmentHelpPanel : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] AprilTagAnchorAligner m_Aligner;
        [SerializeField] ManualTwoPointAligner m_ManualAligner;
        [SerializeField] SharedWorldAnchor m_Anchor;

        [Tooltip("Head used to place the panel. Defaults to the main camera.")]
        [SerializeField] Transform m_Head;

        [Tooltip("Material for the panel background: the debug 'FinalProject/Debug/Unlit Vertex Color' material (set by the scene builder).")]
        [SerializeField] Material m_BackgroundMaterial;

        [Header("Behaviour")]
        [Tooltip("Show the panel automatically after the camera has looked for the tags this long without aligning (seconds).")]
        [SerializeField] float m_AutoShowAfterSeconds = 15f;

        [Header("Placement")]
        [SerializeField] float m_Distance = 0.75f;
        [Tooltip("Height of the panel's center relative to the eyes (meters). Above the debug status text, which sits 0.2 m below.")]
        [SerializeField] float m_HeightOffset = 0.08f;
        [SerializeField] float m_Width = 0.62f;
        [SerializeField] float m_FontSize = 0.17f;

        /// <summary>True while the panel is showing.</summary>
        public bool IsVisible { get; private set; }

        float m_CollectingSince = -1f;
        bool m_ShownOnDemand;
        bool m_Dismissed; // closed with Y while it was showing; stays closed until the next alignment attempt
        Transform m_PanelRoot;
        TextMeshPro m_Text;
        Mesh m_BackgroundMesh;
        bool m_Placed;
        string m_LastText;

        void Awake()
        {
            if (m_Aligner == null)
                m_Aligner = FindAnyObjectByType<AprilTagAnchorAligner>();
            if (m_ManualAligner == null)
                m_ManualAligner = FindAnyObjectByType<ManualTwoPointAligner>();
            if (m_Anchor == null)
                m_Anchor = FindAnyObjectByType<SharedWorldAnchor>();
            CreatePanel();
        }

        void OnEnable()
        {
            if (m_Aligner != null)
            {
                m_Aligner.StateChanged += OnAlignerStateChanged;
                OnAlignerStateChanged(m_Aligner);
            }
            if (m_ManualAligner != null)
                m_ManualAligner.StepChanged += OnManualStepChanged;
        }

        void OnDisable()
        {
            if (m_Aligner != null)
                m_Aligner.StateChanged -= OnAlignerStateChanged;
            if (m_ManualAligner != null)
                m_ManualAligner.StepChanged -= OnManualStepChanged;
            SetVisible(false);
        }

        void Start()
        {
            if (m_Head == null && Camera.main != null)
                m_Head = Camera.main.transform;
        }

        void OnAlignerStateChanged(AprilTagAnchorAligner aligner)
        {
            m_CollectingSince = aligner.State == AprilTagAnchorAligner.AlignmentState.Collecting ? Time.unscaledTime : -1f;
            if (aligner.State == AprilTagAnchorAligner.AlignmentState.Collecting)
                m_Dismissed = false; // a new camera attempt may need the help again
            // A finished camera alignment closes an automatically shown panel.
            if (aligner.State == AprilTagAnchorAligner.AlignmentState.Aligned)
                m_ShownOnDemand = false;
        }

        void OnManualStepChanged(ManualTwoPointAligner manual)
        {
            // Manual alignment started or finished: the label at the controller takes over, so close the panel.
            m_ShownOnDemand = false;
        }

        void Update()
        {
            var keyboard = Keyboard.current;
            var togglePressed = (keyboard != null && keyboard.hKey.wasPressedThisFrame) ||
                                OVRInput.GetDown(OVRInput.RawButton.Y); // Y on the left controller (Button.Four on LTouch alone maps to nothing)
            if (!togglePressed)
                return;
            if (IsVisible)
            {
                m_ShownOnDemand = false;
                m_Dismissed = true;
            }
            else
            {
                m_ShownOnDemand = true;
                m_Dismissed = false;
            }
        }

        void LateUpdate()
        {
            var manualActive = m_ManualAligner != null && m_ManualAligner.CurrentStep != ManualTwoPointAligner.Step.Inactive;
            var visible = !manualActive && !m_Dismissed && (m_ShownOnDemand || ShouldAutoShow());
            SetVisible(visible);
            if (!visible)
                return;

            UpdateText();
            Place();
        }

        bool ShouldAutoShow()
        {
            if (m_Aligner == null)
                return false;
            if (m_Aligner.State == AprilTagAnchorAligner.AlignmentState.Collecting)
                return !m_Aligner.HasSupportedSource ||
                       (m_CollectingSince >= 0f && Time.unscaledTime - m_CollectingSince >= m_AutoShowAfterSeconds);
            // Idle and never aligned: nothing is looking for the tags, so the fallback is the only way.
            return m_Aligner.State == AprilTagAnchorAligner.AlignmentState.Idle && (m_Anchor == null || !m_Anchor.IsAligned);
        }

        void UpdateText()
        {
            var tagA = m_Aligner != null ? m_Aligner.TagIdA : 0;
            var tagB = m_Aligner != null ? m_Aligner.TagIdB : 1;
            var aligned = m_Anchor != null && m_Anchor.IsAligned;

            string status;
            if (m_Aligner != null && m_Aligner.State == AprilTagAnchorAligner.AlignmentState.Collecting)
                status = m_Aligner.HasSupportedSource
                    ? "<color=#FFB000>The camera hasn't found the tags yet.</color>"
                    : "<color=#FFB000>No camera here, so the tags can't be found automatically.</color>";
            else
                status = aligned ? "<color=#33FF59>The board is aligned.</color>" : "<color=#FFB000>The board isn't aligned yet.</color>";

            var text =
                "<b>Align the board by hand</b>\n" +
                status + "\n\n" +
                "1. Hold the <b>left menu button</b> (three lines) for 2 seconds.\n" +
                $"2. Touch the center of <b>tag A (ID {tagA})</b> with the <color=#00E5FF>blue dot</color> on your right controller and pull the <b>right trigger</b>.\n" +
                $"3. Touch the center of <b>tag B (ID {tagB})</b> and pull the trigger again.\n\n" +
                "<b>Board in the wrong place?</b> Hold the menu button 2 s again to redo it.\n" +
                "Tap the menu button to let the camera try again.\n" +
                "<size=80%><color=#AAAAAA>Press Y on the left controller to hide or show this.</color></size>";

            if (text == m_LastText)
                return;
            m_LastText = text;
            m_Text.text = text;
            m_Text.ForceMeshUpdate();
            ResizeBackground();
        }

        void Place()
        {
            if (m_Head == null)
                return;

            // Lazy follow: drift toward a spot in front of the eyes, so it stays readable without being glued to the head.
            var forward = Vector3.ProjectOnPlane(m_Head.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-4f)
                forward = Vector3.ProjectOnPlane(m_Head.up, Vector3.up);
            var target = m_Head.position + forward.normalized * m_Distance + Vector3.up * m_HeightOffset;
            m_PanelRoot.position = m_Placed
                ? Vector3.Lerp(m_PanelRoot.position, target, 1f - Mathf.Exp(-3f * Time.unscaledDeltaTime))
                : target;
            m_Placed = true;

            var away = m_PanelRoot.position - m_Head.position;
            away.y = 0f;
            if (away.sqrMagnitude > 1e-4f)
                m_PanelRoot.rotation = Quaternion.LookRotation(away, Vector3.up); // TMP reads correctly facing away from the viewer
        }

        void SetVisible(bool visible)
        {
            if (m_PanelRoot != null && m_PanelRoot.gameObject.activeSelf != visible)
                m_PanelRoot.gameObject.SetActive(visible);
            if (!visible)
                m_Placed = false; // reappear straight in front next time instead of sliding in
            IsVisible = visible;
        }

        void CreatePanel()
        {
            m_PanelRoot = new GameObject("Alignment Help Panel").transform;
            m_PanelRoot.SetParent(transform, false);

            var textObject = new GameObject("Text");
            textObject.transform.SetParent(m_PanelRoot, false);
            m_Text = textObject.AddComponent<TextMeshPro>();
            m_Text.fontSize = m_FontSize;
            m_Text.alignment = TextAlignmentOptions.TopLeft;
            m_Text.textWrappingMode = TextWrappingModes.Normal;
            m_Text.rectTransform.sizeDelta = new Vector2(m_Width, 0.5f);
            m_Text.color = Color.white;

            // Dark background slightly behind the text (+Z is away from the viewer), so it stays readable over passthrough.
            var background = new GameObject("Background");
            background.transform.SetParent(m_PanelRoot, false);
            background.transform.localPosition = new Vector3(0f, 0f, 0.01f);
            m_BackgroundMesh = new Mesh { name = "Alignment Help Background" };
            background.AddComponent<MeshFilter>().sharedMesh = m_BackgroundMesh;
            var meshRenderer = background.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = m_BackgroundMaterial;
            meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            if (m_BackgroundMaterial == null)
                background.SetActive(false); // no material: text only

            m_PanelRoot.gameObject.SetActive(false);
        }

        /// <summary>Fits the background and the text box to the text, centered on the panel root.</summary>
        void ResizeBackground()
        {
            const float padding = 0.03f;
            var height = m_Text.preferredHeight;
            m_Text.rectTransform.sizeDelta = new Vector2(m_Width, height);

            float hw = m_Width / 2f + padding, hh = height / 2f + padding;
            var color = new Color(0.08f, 0.08f, 0.1f);
            // Both windings, so the quad shows whichever way the shader culls.
            m_BackgroundMesh.Clear();
            m_BackgroundMesh.vertices = new[]
            {
                new Vector3(-hw, -hh, 0f), new Vector3(hw, -hh, 0f), new Vector3(hw, hh, 0f), new Vector3(-hw, hh, 0f),
            };
            m_BackgroundMesh.colors = new[] { color, color, color, color };
            m_BackgroundMesh.triangles = new[] { 0, 2, 1, 0, 3, 2, 0, 1, 2, 0, 2, 3 };
            m_BackgroundMesh.RecalculateBounds();
        }
    }
}
