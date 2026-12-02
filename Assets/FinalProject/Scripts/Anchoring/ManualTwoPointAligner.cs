using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FinalProject.Anchoring
{
    /// <summary>
    /// Manual fallback for aligning the <see cref="SharedWorldAnchor"/> (design §5.2, Task 2), for
    /// demo day if camera tag detection fails: touch the center of tag A with the right controller
    /// and pull the trigger, then do the same on tag B. The anchor pose comes from
    /// <see cref="AnchorMath.TryPoseFromTwoPoints"/> with the camera aligner's yaw offset, so both
    /// ways of aligning put the board in the same place for the same two points.
    ///
    /// Why a controller and not a fingertip: the trigger gives a clean "now" click without moving
    /// the tip, while a pinch to confirm would pull the finger off the point being measured.
    ///
    /// The measured point is the OVR rig's right hand anchor (the controller pose while a controller
    /// is held) plus <see cref="m_TipLocalOffset"/>. While aligning, a small dot marks exactly that
    /// point, so the player can see where the measurement is taken and the offset can be tuned on the
    /// headset until the dot sits at the controller's front tip.
    ///
    /// Controls (read with Meta's OVRInput, which follows the OVR rig the scene uses):
    ///   - Start: hold the left controller's menu button for <see cref="m_StartHoldSeconds"/> (F6 in the Editor).
    ///   - Record a point: right index trigger (Space in the Editor).
    /// A short press of the left menu button still starts the camera re-align on
    /// <see cref="AprilTagAnchorAligner"/>; if that happens while this is active, the manual flow is
    /// cancelled, so the two never fight over the anchor.
    /// </summary>
    public sealed class ManualTwoPointAligner : MonoBehaviour
    {
        public enum Step
        {
            Inactive,
            WaitingForA,
            WaitingForB,
        }

        [Header("References")]
        [SerializeField] SharedWorldAnchor m_Anchor;
        [SerializeField] AprilTagAnchorAligner m_Aligner;

        [Tooltip("Point that touches the tag: the OVR rig's RightHandAnchor (the right controller's pose while a controller is held). Found at runtime if empty.")]
        [SerializeField] Transform m_Tip;

        [Tooltip("Offset from the tip transform, in its local space (meters). Tune on the headset until the dot sits at the very front of the controller.")]
        [SerializeField] Vector3 m_TipLocalOffset = Vector3.zero;

        [Tooltip("Head used to turn the instruction label toward the player. Defaults to the main camera.")]
        [SerializeField] Transform m_Head;

        [Header("Input")]
        [Tooltip("How long the left menu button must be held to start manual alignment (seconds).")]
        [SerializeField] float m_StartHoldSeconds = 2f;

        [Header("Checks")]
        [Tooltip("Reject two points closer together than this horizontally (meters). Same as the camera aligner.")]
        [SerializeField] float m_MinSeparation = 0.15f;

        [Header("Feedback")]
        [SerializeField] float m_LabelHeightAboveTip = 0.15f;
        [SerializeField] float m_MessageSeconds = 2.5f;
        [Tooltip("How long the 'Board aligned' message (with the redo hint) stays up (seconds).")]
        [SerializeField] float m_AlignedMessageSeconds = 5f;
        [Tooltip("Diameter of the dot that marks the measured point (meters).")]
        [SerializeField] float m_TipDotSize = 0.012f;

        public Step CurrentStep { get; private set; } = Step.Inactive;

        /// <summary>Raised whenever <see cref="CurrentStep"/> changes.</summary>
        public event Action<ManualTwoPointAligner> StepChanged;

        Vector3 m_PointA;
        float m_StartHeldTime;
        bool m_StartFiredThisHold;
        TextMeshPro m_Label;
        Transform m_TipDot;
        string m_Message;
        float m_MessageUntil;

        Vector3 TipPosition => m_Tip.TransformPoint(m_TipLocalOffset);

        void Awake()
        {
            if (m_Anchor == null)
                m_Anchor = FindAnyObjectByType<SharedWorldAnchor>();
            if (m_Aligner == null)
                m_Aligner = FindAnyObjectByType<AprilTagAnchorAligner>();
            if (m_Tip == null)
            {
                var rig = FindAnyObjectByType<OVRCameraRig>();
                if (rig != null)
                    m_Tip = rig.rightHandAnchor;
            }
            CreateFeedback();
        }

        void OnEnable()
        {
            if (m_Aligner != null)
                m_Aligner.StateChanged += OnAlignerStateChanged;
        }

        void OnDisable()
        {
            // Tiny mode (Task 7) disables this component, which also ends any manual alignment in progress.
            Cancel();
            m_StartHeldTime = 0f;
            m_StartFiredThisHold = false;
            if (m_Aligner != null)
                m_Aligner.StateChanged -= OnAlignerStateChanged;
        }

        void Start()
        {
            if (m_Head == null && Camera.main != null)
                m_Head = Camera.main.transform;
        }

        void Update()
        {
            PollStart();
            if (CurrentStep != Step.Inactive)
                PollConfirm();
        }

        void LateUpdate() => UpdateFeedback();

        /// <summary>Stops camera sampling and waits for the player to touch tag A.</summary>
        public void Begin()
        {
            if (m_Anchor == null || m_Tip == null)
            {
                Debug.LogError("[ManualTwoPointAligner] Missing the anchor or the tip transform; can't align manually.", this);
                return;
            }

            // Stop the camera aligner first. Its StateChanged fires synchronously, so do this before
            // entering WaitingForA, or our own "camera re-align started" handler would see stale state.
            if (m_Aligner != null)
                m_Aligner.CancelAlignment();

            m_Message = null;
            SetStep(Step.WaitingForA);
            Debug.Log("[ManualTwoPointAligner] Manual alignment started: touch tag A, then tag B, pulling the right trigger at each.", this);
        }

        /// <summary>Leaves manual alignment without changing the current alignment.</summary>
        public void Cancel()
        {
            if (CurrentStep == Step.Inactive)
                return;
            m_Message = null;
            SetStep(Step.Inactive);
        }

        void PollStart()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.f6Key.wasPressedThisFrame)
            {
                Begin();
                return;
            }

            // Hold to start: one Begin per hold, so keeping the button down doesn't restart it.
            if (OVRInput.Get(OVRInput.Button.Start, OVRInput.Controller.LTouch))
            {
                m_StartHeldTime += Time.unscaledDeltaTime;
                if (!m_StartFiredThisHold && m_StartHeldTime >= m_StartHoldSeconds)
                {
                    m_StartFiredThisHold = true;
                    Begin();
                }
            }
            else
            {
                m_StartHeldTime = 0f;
                m_StartFiredThisHold = false;
            }
        }

        void PollConfirm()
        {
            var keyboard = Keyboard.current;
            var keyPressed = keyboard != null && keyboard.spaceKey.wasPressedThisFrame;
            var triggerPressed = OVRInput.GetDown(OVRInput.Button.PrimaryIndexTrigger, OVRInput.Controller.RTouch);
            if (!keyPressed && !triggerPressed)
                return;

            // The rig's right hand anchor follows the tracked hand instead of the controller while bare
            // hands are tracked, so a point recorded then would be the wrist, not the controller tip.
            // The keyboard (Editor testing) skips this check.
            if (triggerPressed && !RightControllerDrivesTip())
            {
                Debug.Log($"[ManualTwoPointAligner] Trigger ignored: the rig's right hand anchor is following " +
                          $"{OVRInput.GetActiveControllerForHand(OVRInput.Handedness.RightHanded)}, not the right controller " +
                          $"(RTouch valid {OVRInput.GetControllerPositionValid(OVRInput.Controller.RTouch)}, " +
                          $"RHand valid {OVRInput.GetControllerPositionValid(OVRInput.Controller.RHand)}).", this);
                ShowMessage("<color=#FFB000>Pick up your right controller</color>");
                return;
            }

            RecordPoint(TipPosition);
        }

        /// <summary>
        /// True when OVRCameraRig is placing RightHandAnchor at the right controller. Same rule as the rig
        /// (OVRCameraRig.UpdateAnchors): it follows OVRInput's active controller for the right hand, and
        /// only when there is none does it fall back to the hand if tracked, else the controller. Asking
        /// "is the hand tracked?" alone is wrong: with hands and controllers tracked together (this
        /// project's setup, and over Link) the hand can be valid while the controller is held.
        /// </summary>
        static bool RightControllerDrivesTip()
        {
            var active = OVRInput.GetActiveControllerForHand(OVRInput.Handedness.RightHanded);
            if (active == OVRInput.Controller.RTouch)
                return true;
            if (active != OVRInput.Controller.None)
                return false;
            return !OVRInput.GetControllerPositionValid(OVRInput.Controller.RHand) &&
                   OVRInput.GetControllerPositionValid(OVRInput.Controller.RTouch);
        }

        void OnAlignerStateChanged(AprilTagAnchorAligner aligner)
        {
            // A short left-menu press started the camera re-align: the player chose the camera, so stop waiting for touches.
            if (CurrentStep != Step.Inactive && aligner.State == AprilTagAnchorAligner.AlignmentState.Collecting)
            {
                Debug.Log("[ManualTwoPointAligner] Camera re-align started; manual alignment cancelled.", this);
                Cancel();
            }
        }

        void RecordPoint(Vector3 point)
        {
            if (CurrentStep == Step.WaitingForA)
            {
                m_PointA = point;
                SetStep(Step.WaitingForB);
                return;
            }

            var yawOffset = m_Aligner != null ? m_Aligner.YawOffsetDegrees : 0f;
            if (!AnchorMath.TryPoseFromTwoPoints(m_PointA, point, yawOffset, m_MinSeparation, out var pose, out var separation))
            {
                Debug.LogWarning($"[ManualTwoPointAligner] The two points are only {separation:F3} m apart; expected at least {m_MinSeparation} m. Starting over at tag A.", this);
                ShowMessage($"<color=#FF6040>Points only {separation * 100f:F0} cm apart. Start again at tag A.</color>");
                SetStep(Step.WaitingForA);
                return;
            }

            var heightDifference = Mathf.Abs(point.y - m_PointA.y);
            if (heightDifference > 0.03f)
                Debug.LogWarning($"[ManualTwoPointAligner] The points differ in height by {heightDifference:F3} m. Was the tip touching the table both times?", this);

            m_Anchor.SetAlignedPose(pose);
            Debug.Log($"[ManualTwoPointAligner] Aligned manually. Origin {pose.position.ToString("F3")}, yaw {pose.rotation.eulerAngles.y:F1} deg, separation {separation:F3} m.", this);
            SetStep(Step.Inactive);
            ShowMessage("<color=#33FF59>Board aligned (manual)</color>\n<size=70%>Wrong place? Hold the menu button 2 s to redo it.</size>", m_AlignedMessageSeconds);
        }

        void SetStep(Step step)
        {
            if (CurrentStep == step)
                return;
            CurrentStep = step;
            StepChanged?.Invoke(this);
        }

        void ShowMessage(string message) => ShowMessage(message, m_MessageSeconds);

        void ShowMessage(string message, float seconds)
        {
            m_Message = message;
            m_MessageUntil = Time.unscaledTime + seconds;
        }

        void CreateFeedback()
        {
            var labelObject = new GameObject("Manual Align Label");
            labelObject.transform.SetParent(transform, false);
            m_Label = labelObject.AddComponent<TextMeshPro>();
            m_Label.fontSize = 0.18f;
            m_Label.alignment = TextAlignmentOptions.Center;
            m_Label.textWrappingMode = TextWrappingModes.NoWrap;
            m_Label.rectTransform.sizeDelta = new Vector2(0.6f, 0.2f);
            m_Label.color = Color.white;
            labelObject.SetActive(false);

            // A small dot exactly at the measured point (no collider, so it never blocks grabs).
            var dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            dot.name = "Manual Align Tip Dot";
            Destroy(dot.GetComponent<Collider>());
            dot.transform.SetParent(transform, false);
            dot.transform.localScale = Vector3.one * m_TipDotSize;
            var dotRenderer = dot.GetComponent<Renderer>();
            dotRenderer.material.color = new Color(0f, 0.9f, 1f);
            dotRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            m_TipDot = dot.transform;
            dot.SetActive(false);
        }

        void UpdateFeedback()
        {
            if (m_Label == null || m_TipDot == null)
                return;

            var active = CurrentStep != Step.Inactive && m_Tip != null;
            if (m_TipDot.gameObject.activeSelf != active)
                m_TipDot.gameObject.SetActive(active);
            if (active)
                m_TipDot.position = TipPosition;

            var showMessage = m_Message != null && Time.unscaledTime < m_MessageUntil;
            string text = null;
            if (CurrentStep == Step.WaitingForA)
                text = $"Manual align: touch tag A ({TagName(true)})\nwith the dot, pull the trigger";
            else if (CurrentStep == Step.WaitingForB)
                text = $"Now touch tag B ({TagName(false)}),\npull the trigger\n<size=70%>Hold menu 2 s to start over</size>";
            if (showMessage)
                text = text == null ? m_Message : m_Message + "\n" + text;

            var visible = text != null && m_Tip != null;
            if (m_Label.gameObject.activeSelf != visible)
                m_Label.gameObject.SetActive(visible);
            if (!visible)
                return;

            m_Label.text = text;
            var labelTransform = m_Label.transform;
            labelTransform.position = TipPosition + Vector3.up * m_LabelHeightAboveTip;
            if (m_Head != null)
            {
                // TextMeshPro reads correctly when its forward points away from the viewer.
                var away = labelTransform.position - m_Head.position;
                if (away.sqrMagnitude > 1e-6f)
                    labelTransform.rotation = Quaternion.LookRotation(away, Vector3.up);
            }
        }

        string TagName(bool a)
        {
            if (m_Aligner == null)
                return a ? "first corner" : "opposite corner";
            return $"ID {(a ? m_Aligner.TagIdA : m_Aligner.TagIdB)}";
        }
    }
}
