using System.Collections;
using FinalProject.Anchoring;
using Oculus.Interaction;
using TMPro;
using UnityEngine;
using VelNet;

namespace FinalProject.Players
{
    /// <summary>
    /// The little figure of yourself that you drop on a street to shrink there (design §5.6, Task 7).
    ///
    /// Local only (not networked): every headset has its own figure, in its player's color, docked
    /// just outside the board edge nearest the player. It can be grabbed with a controller's grip only
    /// (a Meta Interaction SDK GrabInteractable, no hand grab), because tiny mode needs controllers. On
    /// release: look straight down from the figure; if the first thing below is a street or sidewalk,
    /// <see cref="LocalModeController.TryShrink"/> there; otherwise, or if shrinking is refused, the
    /// figure goes back to its dock and says why for a couple of seconds.
    ///
    /// Hidden until the board is aligned and while tiny (a tiny player would see a giant figure).
    /// Built at runtime under the shared anchor, so it moves with the board.
    /// </summary>
    public sealed class ShrinkFigure : MonoBehaviour
    {
        [SerializeField] SharedWorldAnchor m_Anchor;
        [SerializeField] LocalModeController m_ModeController;
        [Tooltip("Head used to pick the nearest board edge and to face the label. Defaults to the main camera.")]
        [SerializeField] Transform m_Head;
        [Tooltip("Lit material tinted per player (the avatar material; set by the scene builder).")]
        [SerializeField] Material m_Material;

        [Header("Layout (anchor space, meters on the table)")]
        [Tooltip("Half the board's width; the figure docks just outside this.")]
        [SerializeField] float m_BoardHalfSize = 0.3f;
        [SerializeField] float m_DockMargin = 0.04f;
        [SerializeField] float m_FigureHeight = 0.045f;

        [Header("Feedback")]
        [SerializeField] float m_MessageSeconds = 2.5f;

        const string k_Hint = "Grab me with a controller,\ndrop me on a street to shrink";
        const string k_HandsHint = "Pick up your controllers to shrink";

        Transform m_Figure;
        Grabbable m_Grabbable;
        Renderer[] m_Renderers;
        Collider m_Collider;
        TextMeshPro m_Label;
        int m_ColorIndex = -1;
        string m_Message;
        float m_MessageUntil;
        bool m_Returning;

        void Awake()
        {
            if (m_Anchor == null)
                m_Anchor = FindAnyObjectByType<SharedWorldAnchor>();
            if (m_ModeController == null)
                m_ModeController = FindAnyObjectByType<LocalModeController>();
            BuildFigure();
        }

        void Start()
        {
            if (m_Head == null && Camera.main != null)
                m_Head = Camera.main.transform;
        }

        void OnEnable()
        {
            if (m_Grabbable != null)
                m_Grabbable.WhenPointerEventRaised += OnPointerEvent;
        }

        void OnDisable()
        {
            if (m_Grabbable != null)
                m_Grabbable.WhenPointerEventRaised -= OnPointerEvent;
        }

        void BuildFigure()
        {
            var root = new GameObject("Shrink Figure");
            m_Figure = root.transform;
            if (m_Anchor != null)
                m_Figure.SetParent(m_Anchor.transform, false);
            root.layer = 2; // Ignore Raycast: the drop check must see the board under the figure, not the figure

            // A capsule body and a head, about the size a tiny player looks to the giants.
            var h = m_FigureHeight;
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body";
            body.layer = 2;
            body.transform.SetParent(m_Figure, false);
            body.transform.localPosition = new Vector3(0f, h * 0.35f, 0f);
            body.transform.localScale = new Vector3(h * 0.4f, h * 0.35f, h * 0.4f);
            var head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            head.name = "Head";
            head.layer = 2;
            head.transform.SetParent(m_Figure, false);
            head.transform.localPosition = new Vector3(0f, h * 0.85f, 0f);
            head.transform.localScale = Vector3.one * h * 0.32f;
            Destroy(head.GetComponent<Collider>());
            m_Collider = body.GetComponent<Collider>();
            m_Renderers = m_Figure.GetComponentsInChildren<Renderer>();
            if (m_Material != null)
                foreach (var r in m_Renderers)
                    r.sharedMaterial = m_Material;

            var rigidbody = root.AddComponent<Rigidbody>();
            rigidbody.isKinematic = true;
            rigidbody.useGravity = false;

            // Grabbable moves the figure while held; a GrabInteractable makes it grabbable by controller grip only.
            m_Grabbable = root.AddComponent<Grabbable>();
            m_Grabbable.InjectOptionalThrowWhenUnselected(false);
            var interactableObject = new GameObject("ControllerGrab");
            interactableObject.layer = 2;
            interactableObject.transform.SetParent(m_Figure, false);
            var grab = interactableObject.AddComponent<GrabInteractable>();
            grab.InjectRigidbody(rigidbody);
            grab.InjectOptionalPointableElement(m_Grabbable);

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

        void OnPointerEvent(PointerEvent evt)
        {
            if (evt.Type != PointerEventType.Unselect && evt.Type != PointerEventType.Cancel)
                return;
            if (m_Grabbable.SelectingPointsCount > 0)
                return; // still held by the other controller
            OnDropped();
        }

        void OnDropped()
        {
            if (m_ModeController == null || m_Anchor == null)
                return;

            // What is straight below the figure's feet? Start a little above them, look down a few centimeters.
            var feet = m_Figure.position;
            Vector3 boardPoint;
            if (Physics.Raycast(feet + Vector3.up * 0.02f, Vector3.down, out var hit, 0.15f, ~(1 << 2), QueryTriggerInteraction.Ignore))
                boardPoint = m_Anchor.WorldToAnchor(hit.point);
            else
                boardPoint = m_Anchor.WorldToAnchor(feet); // nothing below: off the board, TryShrink refuses it

            if (m_ModeController.TryShrink(boardPoint, out var reason))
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
            var fromRotation = m_Figure.localRotation;
            for (var t = 0f; t < 1f; t += Time.deltaTime / 0.4f)
            {
                if (m_Grabbable.SelectingPointsCount > 0)
                    break; // grabbed again on the way back
                var k = Mathf.SmoothStep(0f, 1f, t);
                m_Figure.localPosition = Vector3.Lerp(from, DockPoint(), k);
                m_Figure.localRotation = Quaternion.Slerp(fromRotation, Quaternion.identity, k);
                yield return null;
            }
            if (m_Grabbable.SelectingPointsCount == 0)
                SnapToDock();
            m_Returning = false;
        }

        void LateUpdate()
        {
            var aligned = m_Anchor != null && m_Anchor.IsAligned;
            var giant = m_ModeController == null || m_ModeController.Mode == PlayerMode.Giant;
            var visible = aligned && giant;
            SetVisible(visible);
            if (!visible)
                return;

            var held = m_Grabbable.SelectingPointsCount > 0;
            if (!held && !m_Returning)
                SnapToDock(); // follow the nearest edge as the player walks around the table

            UpdateColor();
            UpdateLabel(held);
        }

        void SetVisible(bool visible)
        {
            if (m_Figure.gameObject.activeSelf != visible)
            {
                if (!visible && m_Grabbable.SelectingPointsCount == 0)
                    SnapToDock();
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

        void UpdateLabel(bool held)
        {
            string text;
            if (m_Message != null && Time.unscaledTime < m_MessageUntil)
                text = $"<color=#FFB000>{m_Message}</color>";
            else if (held)
                text = "Drop me on a street";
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
