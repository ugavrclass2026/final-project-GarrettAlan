using System.Collections.Generic;

namespace FinalProject.Players
{
    /// <summary>
    /// Every player avatar currently in the room, local one included (experience hook: any game
    /// mode can ask who is where and at which scale). Avatars add themselves in OnEnable and remove
    /// themselves in OnDisable, so a player who leaves disappears from here when VelNet destroys
    /// their avatar.
    /// </summary>
    public static class PlayerRegistry
    {
        static readonly List<TableTopAvatarSync> s_All = new List<TableTopAvatarSync>();

        public static IReadOnlyCollection<TableTopAvatarSync> All => s_All;

        /// <summary>This headset's own avatar, or null before it has spawned.</summary>
        public static TableTopAvatarSync Local
        {
            get
            {
                foreach (var avatar in s_All)
                    if (avatar != null && avatar.IsLocal)
                        return avatar;
                return null;
            }
        }

        public static bool TryGet(int userId, out TableTopAvatarSync avatar)
        {
            foreach (var candidate in s_All)
            {
                if (candidate != null && candidate.UserId == userId)
                {
                    avatar = candidate;
                    return true;
                }
            }
            avatar = null;
            return false;
        }

        internal static void Register(TableTopAvatarSync avatar)
        {
            if (!s_All.Contains(avatar))
                s_All.Add(avatar);
        }

        internal static void Unregister(TableTopAvatarSync avatar) => s_All.Remove(avatar);

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_All.Clear(); // in case domain reload is off in the Editor
    }
}
