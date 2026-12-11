using System.Collections.Generic;
using UnityEngine;
using VelNet;

namespace FinalProject.Networking
{
    /// <summary>
    /// Starts the multiuser session (design §5.3): once VelNetManager has logged in, join the shared
    /// room; once in the room, spawn this player's networked avatar. Everyone at the table joins the
    /// same fixed room, because everyone is co-located (no lobby or room picker to explain at the demo).
    ///
    /// VelNetManager (on the same GameObject) connects in its own OnEnable and logs in automatically
    /// with the app's product name, so rooms here never mix with other teams' apps on the same server.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class NetworkBootstrap : MonoBehaviour
    {
        [Tooltip("Every headset joins this room.")]
        [SerializeField] string m_RoomName = "tabletop";

        [Tooltip("Networked player prefab spawned for this headset after joining (Task 4). Must also be in VelNetManager's Prefabs list.")]
        [SerializeField] NetworkObject m_PlayerPrefab;

        static bool s_HasConnected;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_HasConnected = false; // in case domain reload is off in the Editor

        public string RoomName => m_RoomName;

        /// <summary>
        /// One-line connection status for HUDs: Connecting / Logged in / In room, N players / Disconnected.
        /// </summary>
        public static string StatusText
        {
            get
            {
                var manager = VelNetManager.instance;
                if (manager == null || !manager.connected)
                    return s_HasConnected ? "Disconnected" : "Connecting";
                if (VelNetManager.InRoom)
                {
                    var count = VelNetManager.PlayerCount;
                    return $"In room, {count} player{(count == 1 ? "" : "s")}";
                }
                return manager.userid >= 0 ? "Logged in" : "Connecting";
            }
        }

        /// <summary>
        /// Name of the git-ignored text asset that holds the real VelNet server, one line "host:port"
        /// (Assets/FinalProject/Resources/VelNetServer.txt). The repo is public and must not name the
        /// lab's server (Task 40), so the scene only has a placeholder host; every team member who
        /// builds keeps this file locally. Resources files are packed into every build.
        /// </summary>
        public const string ServerResourceName = "VelNetServer";

        void Awake()
        {
            // Runs before VelNetManager.OnEnable (execution order -100 vs 0), which is where VelNet
            // connects, so the override is in place for the first connection.
            var manager = GetComponent<VelNetManager>();
            if (manager == null)
                return;
            var file = Resources.Load<TextAsset>(ServerResourceName);
            if (file != null && TryParseServer(file.text, out var host, out var port))
            {
                manager.host = host;
                manager.port = port;
                Resources.UnloadAsset(file);
                return;
            }
            Debug.LogError($"[NetworkBootstrap] No VelNet server set. Create Assets/FinalProject/Resources/{ServerResourceName}.txt " +
                           "with one line \"host:port\" (it is git-ignored) and rebuild. Using the placeholder " +
                           $"'{manager.host}:{manager.port}', which can't connect.", this);
        }

        /// <summary>Parses "host:port" (whitespace and a trailing newline allowed). Pure, for tests.</summary>
        public static bool TryParseServer(string text, out string host, out int port)
        {
            host = null;
            port = 0;
            if (string.IsNullOrWhiteSpace(text))
                return false;
            var line = text.Trim().Split('\n')[0].Trim();
            var colon = line.LastIndexOf(':');
            if (colon <= 0 || colon == line.Length - 1)
                return false;
            if (!int.TryParse(line.Substring(colon + 1).Trim(), out port) || port <= 0 || port > 65535)
                return false;
            host = line.Substring(0, colon).Trim();
            return host.Length > 0;
        }

        void OnEnable()
        {
            VelNetManager.OnConnectedToServer += HandleConnected;
            VelNetManager.OnLoggedIn += HandleLoggedIn;
            VelNetManager.OnJoinedRoom += HandleJoinedRoom;
            VelNetManager.OnDisconnectedFromServer += HandleDisconnected;
        }

        void OnDisable()
        {
            // VelNet's events are static, so they outlive this object (and Play mode in the Editor).
            VelNetManager.OnConnectedToServer -= HandleConnected;
            VelNetManager.OnLoggedIn -= HandleLoggedIn;
            VelNetManager.OnJoinedRoom -= HandleJoinedRoom;
            VelNetManager.OnDisconnectedFromServer -= HandleDisconnected;
        }

        static void HandleConnected() => s_HasConnected = true;

        void HandleLoggedIn()
        {
            Debug.Log($"[NetworkBootstrap] Logged in as user {VelNetManager.instance.userid}; joining room '{m_RoomName}'.", this);
            VelNetManager.JoinRoom(m_RoomName);
        }

        void HandleJoinedRoom(string room)
        {
            Debug.Log($"[NetworkBootstrap] Joined room '{room}' ({VelNetManager.PlayerCount} player(s)).", this);
            DropStaleSession();
            if (FinalProject.Spectator.SpectatorMode.IsActive)
            {
                Debug.Log("[NetworkBootstrap] Spectator screen: watching, so no avatar is spawned.", this);
                return;
            }
            if (m_PlayerPrefab == null)
            {
                Debug.Log("[NetworkBootstrap] No player prefab set yet (Task 4), so no avatar is spawned.", this);
                return;
            }
            VelNetManager.NetworkInstantiate(m_PlayerPrefab.name);
        }

        /// <summary>
        /// Clears what is left of a connection that dropped on its own (demo day, 8 Dec: a headset that
        /// went to sleep came back as two giants on top of each other, and the counts showed an extra
        /// player). VelNet cleans up only when it disconnects on purpose (DisconnectFromServer). When
        /// the socket dies instead, it just reconnects, and the old session stays: its network objects
        /// are still in VelNetManager.objects, owned by the old session's players, and the old local
        /// VelNetPlayer is still subscribed to OnPlayerJoined. On rejoin that old player re-sends our
        /// old avatar to the room (it still counts as ours, so it keeps following our head), next to
        /// the new avatar spawned below. Runs from OnJoinedRoom, which VelNet raises after rebuilding
        /// its player list and before its OnPlayerJoined calls, so it does what DisconnectFromServer
        /// would have: every non-scene object whose owner is not a player in the room now is destroyed
        /// here only (the others' avatars come back from the room as usual), and scene objects lose
        /// that owner. On a first join nothing is stale, so it does nothing.
        /// </summary>
        static void DropStaleSession()
        {
            var manager = VelNetManager.instance;
            if (manager == null)
                return;

            var current = new HashSet<VelNetPlayer>(manager.players.Values);
            var stalePlayers = new HashSet<VelNetPlayer>();
            var staleObjects = new List<long>();
            foreach (var entry in manager.objects)
            {
                var obj = entry.Value;
                if (obj == null)
                {
                    staleObjects.Add(entry.Key); // VelNet drops null entries the same way
                    continue;
                }
                if (obj.owner == null || current.Contains(obj.owner))
                    continue;
                stalePlayers.Add(obj.owner);
                if (obj.isSceneObject)
                    obj.owner = null;
                else
                    staleObjects.Add(entry.Key);
            }
            if (manager.sceneObjects != null)
            {
                foreach (var obj in manager.sceneObjects)
                {
                    if (obj != null && obj.owner != null && !current.Contains(obj.owner))
                    {
                        stalePlayers.Add(obj.owner);
                        obj.owner = null;
                    }
                }
            }

            foreach (var networkId in staleObjects)
                VelNetManager.SomebodyDestroyedNetworkObject(networkId); // local only: nothing is sent
            foreach (var player in stalePlayers)
                VelNetManager.OnPlayerJoined -= player.HandlePlayerJoined;

            if (staleObjects.Count > 0 || stalePlayers.Count > 0)
                Debug.LogWarning($"[NetworkBootstrap] Rejoined after a dropped connection: cleared {staleObjects.Count} object(s) left from the old session.");
        }

        void HandleDisconnected() =>
            Debug.LogWarning("[NetworkBootstrap] Disconnected from the VelNet server; VelNet will try to reconnect.", this);
    }
}
