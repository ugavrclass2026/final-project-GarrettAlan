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

        void HandleDisconnected() =>
            Debug.LogWarning("[NetworkBootstrap] Disconnected from the VelNet server; VelNet will try to reconnect.", this);
    }
}
