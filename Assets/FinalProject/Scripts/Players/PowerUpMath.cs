using UnityEngine;

namespace FinalProject.Players
{
    /// <summary>The two power-ups (Task 30, design §5.7).</summary>
    public enum PowerUpKind : byte
    {
        None = 0,
        /// <summary>15 s: giants can't see you (and pings skip you).</summary>
        Invisibility = 1,
        /// <summary>15 s: giants' grabs can't catch you.</summary>
        Immunity = 2,
    }

    /// <summary>
    /// Pure power-up rules (Task 30), unit tested in PowerUpMathTests.
    /// <see cref="PowerFor"/> is how every headset agrees on a token's power without sending it: the
    /// power of spot <c>spot</c> the <c>generation</c>-th time a token appears there is a hash of the
    /// game's random seed, the spot and the generation, so it looks random but is the same everywhere.
    /// </summary>
    public static class PowerUpMath
    {
        public const byte InvisibleFlag = 1;
        public const byte ImmuneFlag = 2;

        public static PowerUpKind PowerFor(int seed, int spot, int generation)
        {
            unchecked
            {
                var h = (uint)seed * 2654435761u ^ (uint)(spot + 1) * 2246822519u ^ (uint)(generation + 1) * 3266489917u;
                h ^= h >> 15;
                h *= 2246822519u;
                h ^= h >> 13;
                h *= 3266489917u;
                h ^= h >> 16;
                return (h & 1u) == 0u ? PowerUpKind.Invisibility : PowerUpKind.Immunity;
            }
        }

        /// <summary>
        /// True when a tiny player's feet (anchor space) are close enough to the token over a spot to take
        /// it: within <paramref name="radius"/> sideways, and within <paramref name="height"/> above or below
        /// the spot (so a player on the floor above or below a spot doesn't take it).
        /// </summary>
        public static bool CanPickUp(Vector3 feetAnchor, Vector3 spotAnchor, float radius, float height)
        {
            var sideways = new Vector2(feetAnchor.x - spotAnchor.x, feetAnchor.z - spotAnchor.z).magnitude;
            return sideways <= radius && Mathf.Abs(feetAnchor.y - spotAnchor.y) <= height;
        }

        public static byte Flag(PowerUpKind kind) =>
            kind == PowerUpKind.Invisibility ? InvisibleFlag : kind == PowerUpKind.Immunity ? ImmuneFlag : (byte)0;
    }
}
