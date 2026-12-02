using System.Collections;
using FinalProject.Anchoring;
using TMPro;
using UnityEngine;
using VelNet;

namespace FinalProject.Players
{
    /// <summary>
    /// Point-and-shrink (design §5.6, Task 7).
    ///
    /// A giant holds <b>A</b> on the right controller: a laser comes out of the controller and a little
    /// figure of themselves (in their player color) stands where the laser hits. Letting go of A while
    /// pointing at a street or sidewalk (physics layer BoardWalkable) shrinks them there through
    /// <see cref="LocalModeController.TryShrink"/>. Anywhere else (a roof, off the board, nothing hit) the
    /// figure glides back to its dock and says why for a couple of seconds.
    ///
    /// When not aiming, the figure waits just outside the board edge nearest the player with a hint, so
    /// players can find out how to shrink. Local only (not networked). Hidden until the board is aligned
    /// and while tiny. Built at runtime under the shared anchor, so it moves with the board.
    ///
    /// History: the first version (2 Dec) had players grab the 4.5 cm figure with the grip and drop it;
    /// on the headset that was too hard to grab, so it was replaced by pointing (2 Dec).
    /// </summary>
    public sealed class ShrinkFigure : MonoBehaviour
    {
        [SerializeField] SharedWorldAnchor m_Anchor;
        [SerializeField] LocalModeController m_ModeController;
        [Tooltip("Head used to pick the nearest board edge and to face the label. Defaults to the main camera.")]
        [SerializeField] Transform m_Head;
        [Tooltip("Lit material tinted per player (the avatar material; set by the scene builder).")]
        [SerializeField] Material m_Material;
        [Tooltip("Unlit vertex-color material for the laser (the debug material; set by the scene builder).")]
        [SerializeField] Material m_LineMaterial;

        [Header("Pointer")]
        [Tooltip("Where the laser starts and which way it points. Empty = OVRCameraRig.rightHandAnchor.")]
        [SerializeField] Transform m_Pointer;
        [Tooltip("Tilts the laser down (+) or up (-) from the pointer's forward, in degrees. Tune on the headset.")]
        [SerializeField] float m_PointerPitch = 0f;
        [SerializeField] float m_MaxDistance = 4f;
        [SerializeField] float m_LineWidth = 0.003f;

        [Header("Layout (anchor space, meters on the table)")]
        [Tooltip("Half the board's width; the figure docks just outside this.")]
        [SerializeField] float m_BoardHalfSize = 0.3f;
        [SerializeField] float m_DockMargin = 0.04f;
        [SerializeField] float m_FigureHeight = 0.045f;

        [Header("Feedback")]
        [SerializeField] float m_MessageSeconds = 2.5f;

        const string k_Hint = "Hold <b>A</b> and point at a street,\nlet go to shrink";
        const string k_HandsHint = "Pick up your controllers to shrink";
        static readonly Color k_GoodColor = new Color(0.55f, 1f, 0.6f);
        static readonly Color k_BadColor = new Color(1f, 0.69f, 0f);
        static readonly Color k_MissColor = new Color(1f, 1f, 1f, 0.5f);

        Transform m_Figure;
        Renderer[] m_Renderers;
        TextMeshPro m_Label;
        LineRenderer m_Line;
        Transform m_RigRoot;
        int m_ColorIndex = -1;
        string m_Message;
        float m_MessageUntil;
        bool m_Returning;
        bool m_Aiming;

        // The current aim, valid while m_Aiming.
        bool m_AimHit;
        bool m_AimOnStreet;
        Vector3 m_AimPoint;

        void Awake()
        {
            if (m_Anchor == null)
                m_Anchor = FindAnyObjectByType<SharedWorldAnchor>();
            if (m_ModeController == null)
                m_ModeController = FindAnyObjectByType<LocalModeController>();
            BuildFigure();
            BuildLine();
        }

        void Start()
        {
            if (m_Head == null && Camera.main != null)
                m_Head = Camera.main.transform;
        }

        void BuildFigure()
        {
            var root = new GameObject("Shrink Figure");
            m_Figure = root.transform;
            if (m_Anchor != null)
                m_Figure.SetParent(m_Anchor.transform, false);
            root.layer = 2; // Ignore Raycast: the laser and the street check must not hit the figure

            // A capsule body and a head, about the size a tiny player looks to the giants. No colliders.
            var h = m_FigureHeight;
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body";
            body.layer = 2;
            body.transform.SetParent(m_Figure, false);
            body.transform.localPosition = new Vector3(0f, h * 0.35f, 0f);
            body.transform.localScale = new Vector3(h * 0.4f, h * 0.35f, h * 0.4f);
            Destroy(body.GetComponent<Collider>());
            var head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            head.name = "Head";
            head.layer = 2;
            head.transform.SetParent(m_Figure, false);
            head.transform.localPosition = new Vector3(0f, h * 0.85f, 0f);
            head.transform.localScale = Vector3.one * h * 0.32f;
            Destroy(head.GetComponent<Collider>());
            m_Renderers = m_Figure.GetComponentsInChildren<Renderer>();
            if (m_Material != null)
                foreach (var r in m_Renderers)
                    r.sharedMaterial = m_Material;

            var labelObject = new GameObject("Label");
            labelObject.transform.SetParent(transform, false); // world-space, not scaled with the board
            m_Label = labelObject.AddComponent<TextMeshPro>();
            m_Label.fontSize = 0.1f;
            m_Label.alignment = TextAlignmentOptions.Center;
            m_Label.textWrappingMode = TextWrappingModes.NoWrap;
            m_Label.rectTransform.sizeDelta = new Vector2(0.4f, 0.1f);
            m_Label.color = Color.white;

            SnapToDock();
        }

        void BuildLine()
        {
            var lineObject = new GameObject("Shrink Laser");
            lineObject.transform.SetParent(transform, false);
            lineObject.layer = 2;
            m_Line = lineObject.AddComponent<LineRenderer>();
            m_Line.useWorldSpace = true;
            m_Line.positionCount = 2;
            m_Line.widthMultiplier = m_LineWidth;
            m_Line.numCapVertices = 2;
            m_Line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            m_Line.receiveShadows = false;
            m_Line.sharedMaterial = m_LineMaterial != null ? m_LineMaterial : new Material(Shader.Find("Sprites/Default"));
            m_Line.enabled = false;
        }

        /// <summary>Finds the right controller (and the rig, whose own colliders the laser skips) once the rig exists.</summary>
        void FindPointer()
        {
            if (m_Pointer != null && m_RigRoot != null)
                return;
            var rig = FindAnyObjectByType<OVRCameraRig>();
            if (rig == null)
                return;
            m_RigRoot = rig.transform;
            if (m_Pointer == null)
                m_Pointer = rig.rightHandAnchor;
        }

        void LateUpdate()
        {
            var aligned = m_Anchor != null && m_Anchor.IsAligned;
            var giant = m_ModeController == null || m_ModeController.Mode == PlayerMode.Giant;
            var visible = aligned && giant;
            SetVisible(visible);
            if (!visible)
            {
                m_Aiming = false;
                m_Line.enabled = false;
                return;
            }

            FindPointer();
            var aHeld = m_Pointer != null && OVRInput.Get(OVRInput.Button.One, OVRInput.Controller.RTouch);
            if (aHeld)
            {
                m_Aiming = true;
                m_Returning = false;
                StopAllCoroutines();
                UpdateAim();
            }
            else if (m_Aiming)
            {
                m_Aiming = false;
                m_Line.enabled = false;
                OnReleased();
            }

            if (!m_Aiming && !m_Returning)
                SnapToDock(); // follow the nearest edge as the player walks around the table

            UpdateColor();
            UpdateLabel();
        }

        /// <summary>Casts the laser, moves the figure to where it hits and colors the laser by whether that's a street.</summary>
        void UpdateAim()
        {
            var origin = m_Pointer.position;
            var direction = m_Pointer.rotation * Quaternion.Euler(m_PointerPitch, 0f, 0f) * Vector3.forward;

            m_AimHit = TryCast(origin, direction, out var hit);
            var walkable = LayerMask.NameToLayer("BoardWalkable");
            m_AimOnStreet = m_AimHit && walkable >= 0 && hit.collider.gameObject.layer == walkable;
            m_AimPoint = m_AimHit ? hit.point : origin + direction * m_MaxDistance;

            if (m_AimHit)
            {
                m_Figure.position = m_AimPoint;
                m_Figure.localRotation = Quaternion.identity;
            }
            else
            {
                SnapToDock();
            }

            var color = m_AimOnStreet ? k_GoodColor : m_AimHit ? k_BadColor : k_MissColor;
            m_Line.startColor = color;
            m_Line.endColor = color;
            m_Line.SetPosition(0, origin);
            m_Line.SetPosition(1, m_AimPoint);
            m_Line.enabled = true;
        }

        /// <summary>Nearest hit along the laser, skipping Ignore Raycast, triggers and the player's own rig (hands, controllers).</summary>
        bool TryCast(Vector3 origin, Vector3 direction, out RaycastHit nearest)
        {
            nearest = default;
            var hits = Physics.RaycastAll(origin, direction, m_MaxDistance, ~(1 << 2), QueryTriggerInteraction.Ignore);
            var found = false;
            foreach (var hit in hits)
            {
                if (m_RigRoot != null && hit.collider.transform.IsChildOf(m_RigRoot))
                    continue;
                if (!found || hit.distance < nearest.distance)
                {
                    nearest = hit;
                    found = true;
                }
            }
            return found;
        }

        void OnReleased()
        {
            if (m_ModeController == null || m_Anchor == null)
                return;
            if (!m_AimHit)
            {
                ShowMessage("Point at a street");
                StartCoroutine(ReturnToDock());
                return;
            }

            // TryShrink checks the street again from just above the point, so a roof never counts.
            if (m_ModeController.TryShrink(m_Anchor.WorldToAnchor(m_AimPoint), out var reason))
            {
                SnapToDock(); // back in the dock for when the player grows out
                return;
            }
            ShowMessage(ShrinkGate.Message(reason));
            StartCoroutine(ReturnToDock());
        }

        void ShowMessage(string message)
        {
            m_Message = message;
            m_MessageUntil = Time.unscaledTime + m_MessageSeconds;
        }

        /// <summary>Anchor-space dock: just outside the board edge nearest the player's head, on the table.</summary>
        Vector3 DockPoint()
        {
            if (m_Head == null || m_Anchor == null)
                return new Vector3(0f, 0f, -(m_BoardHalfSize + m_DockMargin));
            var head = m_Anchor.WorldToAnchor(m_Head.position);
            var edge = m_BoardHalfSize + m_DockMargin;
            // Nearest edge: the axis where the head is farthest out, on the head's side.
            if (Mathf.Abs(head.x) > Mathf.Abs(head.z))
                return new Vector3(Mathf.Sign(head.x) * edge, 0f, Mathf.Clamp(head.z, -m_BoardHalfSize, m_BoardHalfSize));
            return new Vector3(Mathf.Clamp(head.x, -m_BoardHalfSize, m_BoardHalfSize), 0f, Mathf.Sign(head.z) * edge);
        }

        void SnapToDock()
        {
            m_Figure.localPosition = DockPoint();
            m_Figure.localRotation = Quaternion.identity;
        }

        IEnumerator ReturnToDock()
        {
            m_Returning = true;
            var from = m_Figure.localPosition;
            for (var t = 0f; t < 1f; t += Time.deltaTime / 0.4f)
            {
                m_Figure.localPosition = Vector3.Lerp(from, DockPoint(), Mathf.SmoothStep(0f, 1f, t));
                yield return null;
            }
            SnapToDock();
            m_Returning = false;
        }

        void SetVisible(bool visible)
        {
            if (m_Figure.gameObject.activeSelf != visible)
            {
                if (!visible)
                {
                    StopAllCoroutines();
                    m_Returning = false;
                    SnapToDock();
                }
                m_Figure.gameObject.SetActive(visible);
            }
            if (m_Label.gameObject.activeSelf != visible)
                m_Label.gameObject.SetActive(visible);
        }

        void UpdateColor()
        {
            var local = VelNetManager.LocalPlayer;
            var index = local != null ? Mathf.Max(0, local.userid) % TableTopAvatarView.PaletteSize : -1;
            if (index == m_ColorIndex)
                return;
            m_ColorIndex = index;
            var color = index >= 0 ? TableTopAvatarView.PaletteColor(index) : new Color(0.85f, 0.85f, 0.85f);
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", color);
            block.SetColor("_Color", color);
            foreach (var r in m_Renderers)
                r.SetPropertyBlock(block);
        }

        void UpdateLabel()
        {
            string text;
            if (m_Aiming)
                text = m_AimOnStreet ? "<color=#8CFF99>Let go of <b>A</b> to shrink here</color>"
                    : m_AimHit ? "<color=#FFB000>Not a street</color>"
                    : "Point at a street";
            else if (m_Message != null && Time.unscaledTime < m_MessageUntil)
                text = $"<color=#FFB000>{m_Message}</color>";
            else
                text = LocalModeController.HoldingControllers() ? k_Hint : k_HandsHint;
            m_Label.text = text;

            m_Label.transform.position = m_Figure.position + Vector3.up * (m_FigureHeight + 0.03f);
            if (m_Head != null)
            {
                var away = m_Label.transform.position - m_Head.position;
                if (away.sqrMagnitude > 1e-6f)
                    m_Label.transform.rotation = Quaternion.LookRotation(away, Vector3.up); // TMP reads facing away from the viewer
            }
        }
    }
}
