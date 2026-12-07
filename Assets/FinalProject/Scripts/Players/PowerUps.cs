using System.Collections;
using System.Collections.Generic;
using FinalProject.Anchoring;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using VelNet;

namespace FinalProject.Players
{
    /// <summary>
    /// Power-up tokens (Task 30, design §5.7): crystal tokens that float over the spots in
    /// <see cref="PowerUpSpots"/> during a hide-and-seek game. A hider who walks into one gets its power
    /// for <see cref="TableTopSettings.PowerUpSeconds"/> (15 s): invisibility (giants don't see them,
    /// pings skip them) or immunity (giants' grabs can't catch them). The token's spot stays lit (grey
    /// ring) and a new token appears there <see cref="TableTopSettings.PowerUpRespawnSeconds"/> later.
    ///
    /// Shared state (a VelNet scene object, id <see cref="SceneNetworkId"/>): the game round the tokens
    /// belong to, a random seed picked by the owner at the start of each game, a bitmask of taken spots
    /// and a generation per spot (how many tokens it has given). Each token's power is
    /// <see cref="PowerUpMath.PowerFor"/>(seed, spot, generation), so every headset agrees on it without
    /// sending it. A hider takes a token by taking ownership and marking the spot; the owner respawns
    /// spots. Active powers travel in each player's own avatar state (<see cref="AvatarState.Powers"/>).
    ///
    /// Editor: P adds a spot (tiny: under your feet; giant: where you look), O removes the nearest one;
    /// spots show as grey rings outside a game. I / U give yourself invisibility / immunity while tiny.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PowerUps : SyncState
    {
        /// <summary>VelNet scene network id: unique, at least 100 (see HideAndSeekGame.SceneNetworkId), roofs use 100–199, the game 200.</summary>
        public static readonly int SceneNetworkId = 201;

        const float k_TinyEyeHeight = 1.6f; // as in GiantCatcher: feet are this far (human m / S) below the head
        static readonly int k_BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly Color k_InvisibleColor = new Color(0.93f, 0.28f, 0.60f);
        static readonly Color k_ImmuneColor = new Color(0.23f, 0.51f, 0.96f);
        static readonly Color k_TakenColor = new Color(0.36f, 0.39f, 0.47f);

        [Header("References (set by the scene builder)")]
        [SerializeField] SharedWorldAnchor m_Anchor;
        [SerializeField] Material m_InvisibilityMaterial;
        [SerializeField] Material m_ImmunityMaterial;
        [SerializeField] Material m_RingMaterial;

        [Header("Look (city meters: as a tiny player sees it)")]
        [SerializeField] float m_TokenSize = 0.8f;
        [SerializeField] float m_TokenHeight = 1.2f;
        [SerializeField] float m_BobHeight = 0.12f;
        [SerializeField] float m_SpinDegreesPerSecond = 90f;
        [SerializeField] float m_RingSize = 1.4f;

        [Header("Pickup (city meters)")]
        [SerializeField] float m_PickupRadius = 0.7f;
        [Tooltip("How far above or below the spot a hider's feet may be, so a player on another floor doesn't take it.")]
        [SerializeField] float m_PickupHeight = 1.5f;

        public static PowerUps Instance { get; private set; }

        /// <summary>This headset's active powers as <see cref="AvatarState.Powers"/> flags (0 unless tiny).</summary>
        public static byte LocalPowerFlags => Instance != null ? Instance.CurrentFlags() : (byte)0;

        // Shared state.
        int m_Round = -1;
        int m_Seed;
        int m_TakenMask;
        readonly byte[] m_Generation = new byte[PowerUpSpots.MaxSpots];
        readonly float[] m_TakenAt = new float[PowerUpSpots.MaxSpots]; // local clock, for respawning

        // This headset's powers (unscaled time they run out).
        float m_InvisibleUntil = -1f;
        float m_ImmuneUntil = -1f;

        sealed class SpotView
        {
            public GameObject Root;
            public Transform Token, Ring;
            public Renderer TokenRenderer, RingRenderer;
        }

        readonly List<SpotView> m_Views = new List<SpotView>();
        MaterialPropertyBlock m_Block;
        TextMeshPro m_Label;
        float m_LabelUntil;
        Transform m_Head;

        protected override void Awake()
        {
            base.Awake();
            if (Instance != null && Instance != this)
                Debug.LogError("[PowerUps] More than one in the scene; only the first is used.", this);
            else
                Instance = this;
            m_Block = new MaterialPropertyBlock();
            if (m_Anchor == null)
                m_Anchor = FindAnyObjectByType<SharedWorldAnchor>();
            m_Label = CreateLabel();
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (Instance == this)
                Instance = null;
            foreach (var view in m_Views)
                if (view.Root != null)
                    Destroy(view.Root); // they live under the anchor, not under this object
        }

        void Update()
        {
            if (m_Head == null && Camera.main != null)
                m_Head = Camera.main.transform;

            var game = HideAndSeekGame.Instance;
            var running = game != null && game.IsRunning;
            if (!running)
                m_InvisibleUntil = m_ImmuneUntil = -1f; // powers end with the game

            // The owner deals a fresh set of tokens at the start of each game.
            if (running && IsMine && m_Round != game.Round)
                ResetForRound(game.Round);

            var active = running && m_Round == game.Round;
            if (active && IsMine)
                RespawnTakenSpots();
            if (active)
                TryPickUp();

            UpdateViews(active);
            EditorKeys();
        }

        void LateUpdate()
        {
            var show = Time.unscaledTime < m_LabelUntil && m_Head != null;
            if (m_Label.gameObject.activeSelf != show)
                m_Label.gameObject.SetActive(show);
            if (!show)
                return;
            var position = m_Head.position + m_Head.forward * 0.9f + Vector3.down * 0.1f;
            m_Label.transform.position = position;
            var away = position - m_Head.position;
            away.y = 0f;
            if (away.sqrMagnitude > 1e-6f)
                m_Label.transform.rotation = Quaternion.LookRotation(away, Vector3.up); // TMP reads facing away from the viewer
        }

        // ---------------------------------------------------------------- shared state

        void ResetForRound(int round)
        {
            m_Round = round;
            m_Seed = Random.Range(int.MinValue, int.MaxValue);
            m_TakenMask = 0;
            for (var i = 0; i < m_Generation.Length; i++)
                m_Generation[i] = 0;
            Debug.Log($"[PowerUps] Round {round}: {PowerUpSpots.Instance.Count} token spot(s), seed {m_Seed}.", this);
        }

        void RespawnTakenSpots()
        {
            var respawn = Mathf.Max(0f, TableTopSettings.Instance.PowerUpRespawnSeconds);
            var count = PowerUpSpots.Instance.Count;
            for (var i = 0; i < count; i++)
                if (IsTaken(i) && Time.unscaledTime - m_TakenAt[i] >= respawn)
                    m_TakenMask &= ~(1 << i);
        }

        bool IsTaken(int spot) => (m_TakenMask & (1 << spot)) != 0;

        void TryPickUp()
        {
            var controller = LocalModeController.Instance;
            var me = PlayerRegistry.Local;
            if (controller == null || controller.Mode != PlayerMode.Tiny || me == null || !me.HasState)
                return;
            var scale = TableTopSettings.Instance.Scale;
            var feet = me.State.Head.position + Vector3.down * (k_TinyEyeHeight / scale);
            var spots = PowerUpSpots.Instance;
            for (var i = 0; i < spots.Count; i++)
            {
                if (IsTaken(i) || !PowerUpMath.CanPickUp(feet, spots.Spots[i], m_PickupRadius / scale, m_PickupHeight / scale))
                    continue;
                Take(i);
                return;
            }
        }

        void Take(int spot)
        {
            if (VelNetManager.InRoom && !IsMine)
                networkObject.TakeOwnership(); // applies locally at once; our state goes out next tick
            var kind = PowerUpMath.PowerFor(m_Seed, spot, m_Generation[spot]);
            m_TakenMask |= 1 << spot;
            m_Generation[spot]++;
            m_TakenAt[spot] = Time.unscaledTime;
            Grant(kind);
        }

        void Grant(PowerUpKind kind)
        {
            var until = Time.unscaledTime + Mathf.Max(0f, TableTopSettings.Instance.PowerUpSeconds);
            if (kind == PowerUpKind.Invisibility)
            {
                m_InvisibleUntil = until;
                ShowLabel("<color=#F9A8D4><b>INVISIBLE</b></color>\n<size=55%>15 s: the giant can't see you</size>");
            }
            else if (kind == PowerUpKind.Immunity)
            {
                m_ImmuneUntil = until;
                ShowLabel("<color=#93C5FD><b>IMMUNE</b></color>\n<size=55%>15 s: grabs can't catch you</size>");
            }
            Debug.Log($"[PowerUps] Got {kind}.", this);
            StartCoroutine(Buzz());
        }

        byte CurrentFlags()
        {
            var controller = LocalModeController.Instance;
            if (controller == null || controller.Mode != PlayerMode.Tiny)
                return 0;
            byte flags = 0;
            if (Time.unscaledTime < m_InvisibleUntil)
                flags |= PowerUpMath.InvisibleFlag;
            if (Time.unscaledTime < m_ImmuneUntil)
                flags |= PowerUpMath.ImmuneFlag;
            return flags;
        }

        /// <summary>Wrist text for a tiny player with an active power, or null.</summary>
        public string TinyStatusLine()
        {
            var flags = CurrentFlags();
            if (flags == 0)
                return null;
            var line = "";
            if ((flags & PowerUpMath.InvisibleFlag) != 0)
                line += $"<color=#F9A8D4>Invisible {Mathf.CeilToInt(m_InvisibleUntil - Time.unscaledTime)} s</color>";
            if ((flags & PowerUpMath.ImmuneFlag) != 0)
                line += (line.Length > 0 ? "  " : "") + $"<color=#93C5FD>Immune {Mathf.CeilToInt(m_ImmuneUntil - Time.unscaledTime)} s</color>";
            return line;
        }

        protected override void SendState(NetworkWriter writer)
        {
            writer.Write(m_Round);
            writer.Write(m_Seed);
            writer.Write(m_TakenMask);
            for (var i = 0; i < m_Generation.Length; i++)
                writer.Write(m_Generation[i]);
        }

        protected override void ReceiveState(NetworkReader reader)
        {
            var round = reader.ReadInt32();
            var seed = reader.ReadInt32();
            var mask = reader.ReadInt32();
            var generations = new byte[PowerUpSpots.MaxSpots];
            for (var i = 0; i < generations.Length; i++)
                generations[i] = reader.ReadByte();
            if (round < m_Round)
                return; // an older game's message arriving late

            var newRound = round != m_Round;
            m_Round = round;
            m_Seed = seed;
            for (var i = 0; i < generations.Length; i++)
            {
                // Per spot, the side that has seen more tokens taken there is newer: a stale state from
                // someone else must not put back a token this headset just took.
                if (!newRound && generations[i] < m_Generation[i])
                    continue;
                var takenThere = (mask & (1 << i)) != 0;
                if (takenThere && !IsTaken(i))
                    m_TakenAt[i] = Time.unscaledTime;
                m_Generation[i] = generations[i];
                if (takenThere)
                    m_TakenMask |= 1 << i;
                else
                    m_TakenMask &= ~(1 << i);
            }
        }

        // ---------------------------------------------------------------- tokens on the board

        void UpdateViews(bool active)
        {
            var spots = PowerUpSpots.Instance;
            var count = spots.Count;
            var aligned = m_Anchor != null && m_Anchor.IsAligned;
            var markersOnly = !active && Application.isEditor; // see the spots while placing them
            var show = aligned && (active || markersOnly);

            while (m_Views.Count < count && aligned)
                m_Views.Add(CreateView(m_Views.Count));
            for (var i = 0; i < m_Views.Count; i++)
            {
                var view = m_Views[i];
                var visible = show && i < count;
                if (view.Root.activeSelf != visible)
                    view.Root.SetActive(visible);
                if (!visible)
                    continue;

                var scale = TableTopSettings.Instance.Scale;
                var root = view.Root.transform;
                if (root.parent != m_Anchor.transform)
                    root.SetParent(m_Anchor.transform, false);
                root.localPosition = spots.Spots[i];
                root.localRotation = Quaternion.identity;
                root.localScale = Vector3.one;

                var ringSize = m_RingSize / scale;
                view.Ring.localScale = new Vector3(ringSize, ringSize, 1f);
                view.Ring.localPosition = Vector3.up * (0.03f / scale);

                if (!active)
                {
                    view.Token.gameObject.SetActive(false);
                    Tint(view.RingRenderer, k_TakenColor);
                    continue;
                }

                var taken = IsTaken(i);
                var kind = PowerUpMath.PowerFor(m_Seed, i, m_Generation[i]);
                if (view.Token.gameObject.activeSelf == taken)
                    view.Token.gameObject.SetActive(!taken);
                Tint(view.RingRenderer, taken ? k_TakenColor : kind == PowerUpKind.Invisibility ? k_InvisibleColor : k_ImmuneColor);
                if (taken)
                    continue;

                var t = Time.unscaledTime;
                view.Token.localPosition = Vector3.up * ((m_TokenHeight + m_BobHeight * Mathf.Sin(t * 2f + i)) / scale);
                view.Token.localRotation = Quaternion.Euler(0f, (t * m_SpinDegreesPerSecond + i * 40f) % 360f, 0f);
                view.Token.localScale = Vector3.one * (m_TokenSize / scale);
                var material = kind == PowerUpKind.Invisibility ? m_InvisibilityMaterial : m_ImmunityMaterial;
                if (view.TokenRenderer.sharedMaterial != material)
                    view.TokenRenderer.sharedMaterial = material;
            }
        }

        SpotView CreateView(int index)
        {
            var root = new GameObject($"Power-up Spot {index}");
            root.transform.SetParent(m_Anchor.transform, false);
            var token = Quad(root.transform, "Token", m_InvisibilityMaterial);
            var ring = Quad(root.transform, "Ring", m_RingMaterial);
            ring.localRotation = Quaternion.Euler(90f, 0f, 0f); // flat on the street
            root.SetActive(false);
            return new SpotView
            {
                Root = root, Token = token, Ring = ring,
                TokenRenderer = token.GetComponent<Renderer>(), RingRenderer = ring.GetComponent<Renderer>(),
            };
        }

        static Transform Quad(Transform parent, string name, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            Destroy(go.GetComponent<Collider>()); // visual only: nothing walks on, grabs or shrinks onto it
            go.layer = 2;                          // Ignore Raycast
            go.transform.SetParent(parent, false);
            var renderer = go.GetComponent<Renderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            if (material != null)
                renderer.sharedMaterial = material;
            return go.transform;
        }

        void Tint(Renderer renderer, Color color)
        {
            renderer.GetPropertyBlock(m_Block);
            m_Block.SetColor(k_BaseColorId, color);
            renderer.SetPropertyBlock(m_Block);
        }

        // ---------------------------------------------------------------- feedback

        void ShowLabel(string text)
        {
            m_Label.text = text;
            m_LabelUntil = Time.unscaledTime + 2f;
        }

        TextMeshPro CreateLabel()
        {
            var labelObject = new GameObject("Power-up Label");
            labelObject.transform.SetParent(transform, false);
            var label = labelObject.AddComponent<TextMeshPro>();
            label.fontSize = 0.5f;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.rectTransform.sizeDelta = new Vector2(1.2f, 0.4f);
            label.color = Color.white;
            labelObject.SetActive(false);
            return label;
        }

        static IEnumerator Buzz()
        {
            OVRInput.SetControllerVibration(1f, 0.7f, OVRInput.Controller.LTouch);
            OVRInput.SetControllerVibration(1f, 0.7f, OVRInput.Controller.RTouch);
            yield return new WaitForSecondsRealtime(0.25f);
            OVRInput.SetControllerVibration(0f, 0f, OVRInput.Controller.LTouch);
            OVRInput.SetControllerVibration(0f, 0f, OVRInput.Controller.RTouch);
        }

        // ---------------------------------------------------------------- placing spots (Editor only)

        void EditorKeys()
        {
#if UNITY_EDITOR
            var keyboard = Keyboard.current;
            if (keyboard == null || m_Head == null || m_Anchor == null || !m_Anchor.IsAligned)
                return;
            var tiny = LocalModeController.Instance != null && LocalModeController.Instance.Mode == PlayerMode.Tiny;
            if (tiny && keyboard.iKey.wasPressedThisFrame)
                Grant(PowerUpKind.Invisibility);
            if (tiny && keyboard.uKey.wasPressedThisFrame)
                Grant(PowerUpKind.Immunity);

            var add = keyboard.pKey.wasPressedThisFrame;
            var remove = keyboard.oKey.wasPressedThisFrame;
            if (!add && !remove)
                return;
            // Tiny: straight down from the head (under your feet). Giant: where you look.
            var direction = tiny ? Vector3.down : m_Head.forward;
            if (!Physics.Raycast(m_Head.position, direction, out var hit, tiny ? 50f : 3f, ~(1 << 2), QueryTriggerInteraction.Ignore))
            {
                Debug.Log("[PowerUps] P/O: nothing under you / where you look.", this);
                return;
            }
            var point = m_Anchor.WorldToAnchor(hit.point);
            var asset = PowerUpSpots.Instance;
            UnityEditor.Undo.RecordObject(asset, add ? "Add power-up spot" : "Remove power-up spot");
            if (add)
            {
                if (asset.Spots.Count >= PowerUpSpots.MaxSpots)
                {
                    Debug.LogWarning($"[PowerUps] Already {PowerUpSpots.MaxSpots} spots, the most there can be.", this);
                    return;
                }
                asset.Spots.Add(point);
                Debug.Log($"[PowerUps] Added spot {asset.Spots.Count - 1} at {point.ToString("F4")} (on {hit.collider.name}).", this);
            }
            else
            {
                var nearest = -1;
                var best = 2f / TableTopSettings.Instance.Scale; // within 2 city meters
                for (var i = 0; i < asset.Spots.Count; i++)
                {
                    var d = Vector3.Distance(asset.Spots[i], point);
                    if (d < best)
                    {
                        best = d;
                        nearest = i;
                    }
                }
                if (nearest < 0)
                {
                    Debug.Log("[PowerUps] O: no spot within 2 m of there.", this);
                    return;
                }
                asset.Spots.RemoveAt(nearest);
                Debug.Log($"[PowerUps] Removed spot {nearest}; {asset.Spots.Count} left.", this);
            }
            UnityEditor.EditorUtility.SetDirty(asset);
            UnityEditor.AssetDatabase.SaveAssetIfDirty(asset);
#endif
        }
    }
}
