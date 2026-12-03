using UnityEngine;

namespace FinalProject.Players
{
    /// <summary>
    /// Poses the giant mannequin (Task 21, design §5.4) from a player's synced head and hand poses.
    /// Sits on the root of the Mannequin.fbx instance inside the player prefab (built by
    /// PlayerPrefabBuilder); TableTopAvatarView calls <see cref="Apply"/> each frame while the
    /// mannequin is shown. Bones are found by the MPFB GameEngine rig's names (see
    /// ArtSource/Mannequin/build_mannequin.py), so no Animator or Humanoid avatar is involved.
    ///
    /// Each frame, from the bind pose:
    /// 1. The body faces the head's yaw, lagging up to <see cref="k_MaxYawLag"/> behind it.
    /// 2. The hips stay at a stance point that only moves when the head leans more than
    ///    <see cref="k_MaxLean"/> away, and never onto the table (outside the board plus a margin),
    ///    so a giant leaning over the board doesn't push the mannequin's legs up through the city.
    ///    The spine bends forward/sideways to bring the head over toward the real head.
    /// 3. Neck and head turn to the real head's rotation; then the whole body shifts so the
    ///    mannequin's eyes sit exactly at the real head position.
    /// 4. Each arm reaches the tracked hand with two-bone IK (<see cref="SolveStretchyArm"/>),
    ///    elbows pointing down, back and out. A hand beyond the arm's reach stretches the arm (both
    ///    segments evenly) so the mannequin's hand is always exactly where the real hand is; the arm
    ///    is back to its own length as soon as the hand is within reach again; the hand takes the tracked hand's rotation and each
    ///    finger and the thumb curl by their own synced amount (<see cref="HandCurls"/>). An untracked
    ///    arm hangs at the side with a relaxed hand.
    ///
    /// Poses passed in are in the parent's space (the avatar's Visual root under the
    /// SharedWorldAnchor, so anchor space). Distances are taken from the bones in world space, so the
    /// rig works at any anchor scale (a tiny viewer sees it S times bigger).
    /// </summary>
    public sealed class MannequinRig : MonoBehaviour
    {
        // Mannequin eye point (between the eyes) in the model's own space, measured on Mannequin.fbx:
        // top of head 1.781 m, face front z 0.178 at eye height.
        static readonly Vector3 k_EyeInModel = new Vector3(0f, 1.67f, 0.15f);

        const float k_MaxYawLag = 40f;       // degrees the body may trail the head's yaw
        const float k_YawFollowRate = 3f;    // 1/s, how fast the body turns toward the head's yaw
        const float k_MaxLean = 0.3f;        // m (anchor space) the head may lean away from the hips
        const float k_BoardHalfSize = 0.3f;  // the 0.6 m board (BoardBuilder.BoardSize / 2)
        const float k_TableMargin = 0.15f;   // hips stay this far outside the board's edge
        const float k_MaxSpineTilt = 55f;    // degrees, total over the three spine bones
        const float k_StandingSinkRate = 0.02f; // m/s the remembered standing eye height sinks (sitting down, tired giants)
        const float k_NeckShare = 0.4f;      // how much of the head's turn the neck takes

        // Elbow hint in body space per side (x is multiplied by -1 for the left arm): down, back, out.
        static readonly Vector3 k_ElbowHint = new Vector3(0.5f, -0.8f, -0.6f);

        // Bend at full curl (1), per joint (knuckle, middle, tip), in degrees. Fingers: about a
        // real fist. Thumb: folds across the palm, mostly at its outer two joints.
        static readonly float[] k_FingerCurlDegrees = { 70f, 90f, 60f };
        static readonly float[] k_ThumbCurlDegrees = { 13f, 32.5f, 45.5f }; // 1.3x the first guess (10/25/35), tuned by eye
        static readonly string[] k_Fingers = { "thumb", "index", "middle", "ring", "pinky" }; // HandCurls order
        const float k_RelaxedCurl = 0.2f;     // an untracked, hanging hand

        sealed class Arm
        {
            public bool Left;
            public Transform Upper, Lower, Hand;
            public Quaternion UpperLocal;
            public float UpperLength, LowerLength;   // bind bone lengths, model units
            public Quaternion HandFromLower;         // bind hand rotation relative to the lower arm
            public Quaternion UpperAim, LowerAim;    // bind rotation relative to an aim frame (dir, bend)
            public Quaternion HandFromMitten;        // bind hand rotation relative to the mitten frame
            public Vector3 HandInMitten;             // bind hand position in the mitten frame (model units)
            public Transform[] Fingers;              // 5 fingers (thumb first, HandCurls order) x 3 joints, knuckle first
            public Quaternion[] FingerLocal;
            public Vector3[] FingerAxis;             // curl axis in each finger bone's own space
        }

        Transform m_Root;                 // this transform: the model root
        Transform[] m_Spine;              // spine_01..03
        Transform m_Neck, m_Head, m_Pelvis;
        Quaternion[] m_SpineLocal;
        Quaternion m_NeckLocal, m_HeadLocal;
        Quaternion m_NeckRel, m_HeadRel;  // bind rotation relative to the model root
        Vector3 m_EyeInHead;              // eye point in the head bone's space
        Vector3 m_PelvisInModel;
        Arm m_LeftArm, m_RightArm;
        bool m_Ready;

        float m_BodyYaw;
        Vector2 m_Stance;
        float m_StandingEyeY;
        bool m_HasPose;

        void Awake() => Initialize();

        /// <summary>Reads the bind pose. Called from Awake; safe to call again (does nothing once ready).</summary>
        public bool Initialize()
        {
            if (m_Ready)
                return true;
            m_Root = transform;
            m_Pelvis = Find("pelvis");
            m_Spine = new[] { Find("spine_01"), Find("spine_02"), Find("spine_03") };
            m_Neck = Find("neck_01");
            m_Head = Find("head");
            m_LeftArm = BuildArm(true);
            m_RightArm = BuildArm(false);
            if (m_Pelvis == null || m_Neck == null || m_Head == null || m_LeftArm == null || m_RightArm == null ||
                System.Array.IndexOf(m_Spine, null) >= 0)
            {
                Debug.LogError("[MannequinRig] Mannequin bones not found (expected the MPFB GameEngine rig names); the giant mannequin won't pose.", this);
                return false;
            }

            m_SpineLocal = new Quaternion[m_Spine.Length];
            for (var i = 0; i < m_Spine.Length; i++)
                m_SpineLocal[i] = m_Spine[i].localRotation;
            m_NeckLocal = m_Neck.localRotation;
            m_HeadLocal = m_Head.localRotation;
            var inverseRoot = Quaternion.Inverse(m_Root.rotation);
            m_NeckRel = inverseRoot * m_Neck.rotation;
            m_HeadRel = inverseRoot * m_Head.rotation;
            m_EyeInHead = m_Head.InverseTransformPoint(m_Root.TransformPoint(k_EyeInModel));
            m_PelvisInModel = m_Root.InverseTransformPoint(m_Pelvis.position);
            m_Ready = true;
            return true;
        }

        /// <summary>Forget the previous frame (stance and body yaw), e.g. when the avatar reappears.</summary>
        public void ResetPose() => m_HasPose = false;

        /// <summary>
        /// Pose the mannequin. <paramref name="head"/> is the real head (eye) pose and the hand poses
        /// are the avatar mitten poses (middle knuckle, +Z toward the fingers, +Y out of the back of
        /// the hand), all in the parent's space.
        /// </summary>
        public void Apply(Pose head, bool leftTracked, Pose left, HandCurls leftCurls, bool rightTracked, Pose right,
            HandCurls rightCurls)
        {
            if (!Initialize())
                return;
            var parent = m_Root.parent;

            // 1. Body yaw (parent space), trailing the head's yaw.
            var headYaw = YawOf(head.rotation);
            if (!m_HasPose)
                m_BodyYaw = headYaw;
            else
            {
                var t = 1f - Mathf.Exp(-k_YawFollowRate * Time.deltaTime);
                m_BodyYaw = Mathf.LerpAngle(m_BodyYaw, headYaw, t);
                var lag = Mathf.DeltaAngle(headYaw, m_BodyYaw);
                if (Mathf.Abs(lag) > k_MaxYawLag)
                    m_BodyYaw = headYaw + Mathf.Sign(lag) * k_MaxYawLag;
            }
            var bodyRotation = Quaternion.Euler(0f, m_BodyYaw, 0f);
            var bodyForward = bodyRotation * Vector3.forward;

            // 2. Stance: where the hips stand (parent space, horizontal).
            var pelvisBehindEye = k_EyeInModel.z - m_PelvisInModel.z;
            var neutral = head.position - bodyForward * pelvisBehindEye;
            var neutral2 = new Vector2(neutral.x, neutral.z);
            m_Stance = m_HasPose ? MannequinMath.FollowWithin(m_Stance, neutral2, k_MaxLean) : neutral2;
            m_Stance = MannequinMath.KeepOutsideSquare(m_Stance, k_BoardHalfSize + k_TableMargin);

            // Standing eye height: the highest recent eye height, sinking slowly, so leaning over
            // (head drops) bends the back instead of sinking the whole body.
            m_StandingEyeY = m_HasPose
                ? Mathf.Max(head.position.y, m_StandingEyeY - k_StandingSinkRate * Time.deltaTime)
                : head.position.y;
            m_HasPose = true;

            var pelvisRise = k_EyeInModel.y - m_PelvisInModel.y;
            var pelvis = new Vector3(m_Stance.x, m_StandingEyeY - pelvisRise, m_Stance.y);
            m_Root.localRotation = bodyRotation;
            m_Root.localPosition = pelvis - bodyRotation * m_PelvisInModel;

            // Back to the bind pose for everything we drive.
            for (var i = 0; i < m_Spine.Length; i++)
                m_Spine[i].localRotation = m_SpineLocal[i];
            m_Neck.localRotation = m_NeckLocal;
            m_Head.localRotation = m_HeadLocal;

            // Spine: tilt the torso from where it stands to where the head is (parent space), spread
            // over the three spine bones, so the back takes the lean instead of the hips moving.
            var standing = bodyRotation * (k_EyeInModel - m_PelvisInModel);
            var leaning = head.position - pelvis;
            if (leaning.sqrMagnitude > 1e-8f)
            {
                var tilt = Quaternion.FromToRotation(standing, leaning);
                tilt.ToAngleAxis(out var angle, out var axis);
                if (angle > 180f)
                    angle -= 360f;
                angle = Mathf.Clamp(angle, -k_MaxSpineTilt, k_MaxSpineTilt);
                var axisWorld = parent != null ? parent.TransformDirection(axis) : axis;
                var step = Quaternion.AngleAxis(angle / m_Spine.Length, axisWorld);
                foreach (var bone in m_Spine)
                    bone.rotation = step * bone.rotation;
            }

            // 3. Neck and head follow the real head; then line the eyes up with it.
            var headWorld = (parent != null ? parent.rotation : Quaternion.identity) * head.rotation;
            m_Neck.rotation = Quaternion.Slerp(m_Neck.rotation, headWorld * m_NeckRel, k_NeckShare);
            m_Head.rotation = headWorld * m_HeadRel;
            var eyeTarget = parent != null ? parent.TransformPoint(head.position) : head.position;
            m_Root.position += eyeTarget - m_Head.TransformPoint(m_EyeInHead);

            // 4. Arms.
            PoseArm(m_LeftArm, leftTracked, left, leftCurls, parent);
            PoseArm(m_RightArm, rightTracked, right, rightCurls, parent);
        }

        void PoseArm(Arm arm, bool tracked, Pose mitten, HandCurls curls, Transform parent)
        {
            arm.Upper.localRotation = arm.UpperLocal;

            var scale = m_Root.lossyScale.x;
            var shoulder = arm.Upper.position;
            var upperLength = arm.UpperLength * scale;
            var lowerLength = arm.LowerLength * scale;
            var side = arm.Left ? -1f : 1f;
            var body = m_Root.rotation;

            Vector3 target;
            var handRotation = Quaternion.identity;
            if (tracked)
            {
                var mittenRotation = (parent != null ? parent.rotation : Quaternion.identity) * mitten.rotation;
                var mittenPosition = parent != null ? parent.TransformPoint(mitten.position) : mitten.position;
                target = mittenPosition + mittenRotation * (arm.HandInMitten * scale);
                handRotation = mittenRotation * arm.HandFromMitten;
            }
            else
            {
                // Hanging at the side, slightly forward.
                target = shoulder + body * new Vector3(side * 0.08f * scale, -(upperLength + lowerLength) * 0.97f, 0.06f * scale);
            }

            var hint = body * new Vector3(k_ElbowHint.x * side, k_ElbowHint.y, k_ElbowHint.z);
            var elbow = SolveStretchyArm(shoulder, target, upperLength, lowerLength, hint, out var wrist, out var stretch);
            var bend = BendDirection(shoulder, elbow, wrist, hint);

            // Bones run along their local +Y, so scaling Y stretches each segment along its length.
            // The lower arm and hand are not children of the upper arm any more (see BuildArm), so
            // one segment's stretch never skews the next one or the hand.
            var stretchScale = new Vector3(1f, stretch, 1f);
            arm.Upper.rotation = Quaternion.LookRotation(elbow - shoulder, bend) * arm.UpperAim;
            arm.Upper.localScale = stretchScale;
            arm.Lower.SetPositionAndRotation(elbow, Quaternion.LookRotation(wrist - elbow, bend) * arm.LowerAim);
            arm.Lower.localScale = stretchScale;
            arm.Hand.SetPositionAndRotation(wrist, tracked ? handRotation : arm.Lower.rotation * arm.HandFromLower);

            for (var i = 0; i < arm.Fingers.Length; i++)
            {
                var finger = i / 3;
                var curl = tracked ? Mathf.Clamp01(curls[finger]) : k_RelaxedCurl;
                var degrees = finger == 0 ? k_ThumbCurlDegrees[i % 3] : k_FingerCurlDegrees[i % 3];
                arm.Fingers[i].localRotation = arm.FingerLocal[i] * Quaternion.AngleAxis(curl * degrees, arm.FingerAxis[i]);
            }
        }

        Arm BuildArm(bool left)
        {
            var s = left ? "_l" : "_r";
            var arm = new Arm
            {
                Left = left,
                Upper = Find("upperarm" + s),
                Lower = Find("lowerarm" + s),
                Hand = Find("hand" + s),
            };
            var middle = Find("middle_01" + s);
            var index = Find("index_01" + s);
            var pinky = Find("pinky_01" + s);
            if (arm.Upper == null || arm.Lower == null || arm.Hand == null || middle == null || index == null || pinky == null)
                return null;

            arm.UpperLocal = arm.Upper.localRotation;
            arm.UpperLength = Vector3.Distance(arm.Upper.position, arm.Lower.position) / m_Root.lossyScale.x;
            arm.LowerLength = Vector3.Distance(arm.Lower.position, arm.Hand.position) / m_Root.lossyScale.x;
            arm.HandFromLower = Quaternion.Inverse(arm.Lower.rotation) * arm.Hand.rotation;

            // Aim frames: bone direction plus the direction the elbow points, as in PoseArm.
            var shoulder = arm.Upper.position;
            var elbow = arm.Lower.position;
            var wrist = arm.Hand.position;
            var bend = BendDirection(shoulder, elbow, wrist, -m_Root.forward);
            arm.UpperAim = Quaternion.Inverse(Quaternion.LookRotation(elbow - shoulder, bend)) * arm.Upper.rotation;
            arm.LowerAim = Quaternion.Inverse(Quaternion.LookRotation(wrist - elbow, bend)) * arm.Lower.rotation;

            // The model's own mitten frame, built exactly as TableTopAvatarSync builds the tracked one.
            var forward = middle.position - wrist;
            var across = index.position - pinky.position;
            var back = Vector3.Cross(forward, across) * (left ? 1f : -1f);
            var mitten = Quaternion.LookRotation(forward.normalized, back.normalized);
            arm.HandFromMitten = Quaternion.Inverse(mitten) * arm.Hand.rotation;
            arm.HandInMitten = Quaternion.Inverse(mitten) * (wrist - middle.position) / m_Root.lossyScale.x;

            // Fingers curl toward the palm: about back x forward. The thumb folds toward a point on the
            // palm side of the index/middle knuckles (where it rests in a fist), so each thumb bone
            // turns about (its direction x the way to that point).
            var curlAxis = Vector3.Cross(back, forward).normalized;
            var palmPoint = Vector3.Lerp(index.position, middle.position, 0.5f) - back.normalized * (0.03f * m_Root.lossyScale.x);
            var fingers = new System.Collections.Generic.List<Transform>();
            foreach (var finger in k_Fingers)
                for (var joint = 1; joint <= 3; joint++)
                {
                    var bone = Find($"{finger}_0{joint}{s}");
                    if (bone == null)
                        return null;
                    fingers.Add(bone);
                }
            arm.Fingers = fingers.ToArray();
            arm.FingerLocal = new Quaternion[arm.Fingers.Length];
            arm.FingerAxis = new Vector3[arm.Fingers.Length];
            for (var i = 0; i < arm.Fingers.Length; i++)
            {
                arm.FingerLocal[i] = arm.Fingers[i].localRotation;
                // Each finger curls in its own plane (its knuckle-to-middle direction and the back of
                // the hand), so splayed fingers like the pinky fold into the palm, not past its edge.
                var along = arm.Fingers[i - i % 3 + 1].position - arm.Fingers[i - i % 3].position;
                var own = Vector3.Cross(back, along);
                var axis = own.sqrMagnitude > 1e-12f ? own.normalized : curlAxis;
                if (i < 3) // thumb
                {
                    var bone = arm.Fingers[i].position;
                    var next = arm.Fingers[Mathf.Min(i + 1, 2)].position;
                    var direction = i < 2 ? next - bone : bone - arm.Fingers[1].position; // the last bone continues the one before
                    var folded = Vector3.Cross(direction, palmPoint - bone);
                    if (folded.sqrMagnitude > 1e-12f)
                        axis = folded.normalized;
                }
                arm.FingerAxis[i] = Quaternion.Inverse(arm.Fingers[i].rotation) * axis;
            }

            // Lift the lower arm and hand out from under the upper arm (keeping their world pose) so
            // each can be stretched or placed on its own. Skinning only reads the bones' world
            // matrices, so the hierarchy doesn't matter to the mesh; PoseArm places both every frame.
            arm.Lower.SetParent(m_Root, true);
            arm.Hand.SetParent(m_Root, true);
            return arm;
        }

        /// <summary>
        /// Two-bone arm that always reaches <paramref name="target"/>: ordinary IK
        /// (<see cref="MannequinMath.SolveElbow"/>) while the target is within
        /// <paramref name="upper"/> + <paramref name="lower"/>; beyond that the arm points straight at
        /// the target and both segments lengthen by the same factor, returned in
        /// <paramref name="stretch"/> (1 = own length). Returns the elbow.
        /// </summary>
        public static Vector3 SolveStretchyArm(Vector3 shoulder, Vector3 target, float upper, float lower, Vector3 pole,
            out Vector3 wrist, out float stretch)
        {
            var toTarget = target - shoulder;
            var reach = toTarget.magnitude;
            var full = upper + lower;
            if (reach <= full || full <= 1e-6f)
            {
                stretch = 1f;
                return MannequinMath.SolveElbow(shoulder, target, upper, lower, pole, out wrist);
            }
            stretch = reach / full;
            wrist = target;
            return shoulder + toTarget * (upper / full);
        }

        static Vector3 BendDirection(Vector3 shoulder, Vector3 elbow, Vector3 wrist, Vector3 fallback)
        {
            var line = wrist - shoulder;
            var bend = line.sqrMagnitude > 1e-10f ? Vector3.ProjectOnPlane(elbow - shoulder, line) : Vector3.zero;
            if (bend.sqrMagnitude < 1e-10f)
                bend = line.sqrMagnitude > 1e-10f ? Vector3.ProjectOnPlane(fallback, line) : fallback;
            return bend.sqrMagnitude > 1e-10f ? bend.normalized : Vector3.up;
        }

        static float YawOf(Quaternion rotation)
        {
            var forward = Vector3.ProjectOnPlane(rotation * Vector3.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-4f) // looking straight up or down: the head's up points forward or back
                forward = Vector3.ProjectOnPlane(rotation * (Vector3.Dot(rotation * Vector3.forward, Vector3.up) < 0f ? Vector3.up : Vector3.down), Vector3.up);
            return Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
        }

        Transform Find(string boneName)
        {
            foreach (var t in GetComponentsInChildren<Transform>(true))
                if (t.name == boneName)
                    return t;
            return null;
        }
    }

    /// <summary>
    /// How far each finger of one hand is curled, 0 = straight, 1 = a full fist (Task 21 Step 3c).
    /// Sent in <see cref="AvatarState"/> (one byte per finger) so the giant mannequin's fingers
    /// follow the real ones: pointing, thumbs-up, counting, waving with an open hand.
    ///
    /// From hand tracking: <see cref="FingerCurl"/> / <see cref="ThumbCurl"/> measure the bend at
    /// each knuckle from the hand's joint positions. From controllers: <see cref="FromController"/>
    /// maps the trigger, grip and thumb-rest buttons to curls.
    /// </summary>
    public struct HandCurls
    {
        public const int FingerCount = 5;

        // Total bend of a finger's three knuckles (degrees) read as straight and as a full fist.
        // A relaxed open hand bends about 10-40°; a fist about 90 + 100 + 60.
        public const float FingerOpenDegrees = 10f;
        public const float FingerFistDegrees = 240f;
        // Thumb: bend at its two outer knuckles (MCP + IP).
        public const float ThumbOpenDegrees = 20f;
        public const float ThumbClosedDegrees = 110f;

        public float Thumb, Index, Middle, Ring, Pinky;

        /// <summary>Curl by finger index: 0 thumb, 1 index, 2 middle, 3 ring, 4 pinky.</summary>
        public float this[int finger]
        {
            get
            {
                switch (finger)
                {
                    case 0: return Thumb;
                    case 1: return Index;
                    case 2: return Middle;
                    case 3: return Ring;
                    case 4: return Pinky;
                    default: throw new System.ArgumentOutOfRangeException(nameof(finger));
                }
            }
            set
            {
                switch (finger)
                {
                    case 0: Thumb = value; break;
                    case 1: Index = value; break;
                    case 2: Middle = value; break;
                    case 3: Ring = value; break;
                    case 4: Pinky = value; break;
                    default: throw new System.ArgumentOutOfRangeException(nameof(finger));
                }
            }
        }

        /// <summary>Every finger curled the same amount.</summary>
        public static HandCurls Uniform(float curl) =>
            new HandCurls { Thumb = curl, Index = curl, Middle = curl, Ring = curl, Pinky = curl };

        public static HandCurls Lerp(HandCurls from, HandCurls to, float t)
        {
            var result = new HandCurls();
            for (var i = 0; i < FingerCount; i++)
                result[i] = Mathf.Lerp(from[i], to[i], t);
            return result;
        }

        /// <summary>Curl 0..1 to a byte for the wire (steps of 1/255).</summary>
        public static byte ToByte(float curl) => (byte)Mathf.RoundToInt(Mathf.Clamp01(curl) * 255f);

        public static float FromByte(byte value) => value / 255f;

        /// <summary>
        /// Curl of one finger from its joint positions: the wrist, the knuckle (proximal joint), the
        /// middle and end joints, and the tip. <paramref name="curlAxis"/> is the hand's curl axis
        /// (back of the hand × wrist-to-fingers, as in <see cref="MannequinRig"/>): bending toward the
        /// palm counts, bending backward subtracts, sideways spread is ignored.
        /// </summary>
        public static float FingerCurl(Vector3 wrist, Vector3 knuckle, Vector3 middle, Vector3 end, Vector3 tip, Vector3 curlAxis)
        {
            var bend = Bend(knuckle - wrist, middle - knuckle, curlAxis) +
                       Bend(middle - knuckle, end - middle, curlAxis) +
                       Bend(end - middle, tip - end, curlAxis);
            return Mathf.InverseLerp(FingerOpenDegrees, FingerFistDegrees, bend);
        }

        /// <summary>
        /// Curl of the thumb from its metacarpal base, proximal and distal joints and tip. The thumb
        /// bends across the palm in its own plane, so the bend is measured unsigned.
        /// </summary>
        public static float ThumbCurl(Vector3 metacarpal, Vector3 proximal, Vector3 distal, Vector3 tip)
        {
            var bend = Vector3.Angle(proximal - metacarpal, distal - proximal) +
                       Vector3.Angle(distal - proximal, tip - distal);
            return Mathf.InverseLerp(ThumbOpenDegrees, ThumbClosedDegrees, bend);
        }

        /// <summary>
        /// Curls for a hand holding a Touch controller: the index follows the trigger (slightly bent
        /// while resting on it), middle/ring/pinky follow the grip, the thumb is down while it
        /// touches the thumb rest, stick or face buttons and up (thumbs-up) when lifted off.
        /// </summary>
        public static HandCurls FromController(float trigger, bool indexOnTrigger, float grip, bool thumbDown)
        {
            var index = Mathf.Lerp(indexOnTrigger ? 0.3f : 0f, 0.85f, Mathf.Clamp01(trigger));
            var others = Mathf.Lerp(0.15f, 1f, Mathf.Clamp01(grip));
            return new HandCurls { Thumb = thumbDown ? 0.6f : 0f, Index = index, Middle = others, Ring = others, Pinky = others };
        }

        static float Bend(Vector3 from, Vector3 to, Vector3 axis)
        {
            from = Vector3.ProjectOnPlane(from, axis);
            to = Vector3.ProjectOnPlane(to, axis);
            if (from.sqrMagnitude < 1e-10f || to.sqrMagnitude < 1e-10f)
                return 0f;
            return Vector3.SignedAngle(from, to, axis);
        }
    }
}
