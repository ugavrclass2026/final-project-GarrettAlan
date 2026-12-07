using UnityEngine;
using VelNet;

namespace FinalProject.Players
{
    /// <summary>
    /// Everything other headsets need to draw one player (design §5.3). All poses are in the
    /// SharedWorldAnchor's (board) frame, so every aligned headset reconstructs the same avatar
    /// wherever its own copy of the board is.
    /// </summary>
    public struct AvatarState
    {
        public PlayerMode Mode;

        /// <summary>False until this player's headset has aligned to the tags; unaligned poses are meaningless to others.</summary>
        public bool IsAligned;

        public Pose Head;
        public Pose LeftHand;
        public Pose RightHand;

        /// <summary>Whether each hand (tracked hand or controller) is currently tracked; untracked hands are hidden.</summary>
        public bool LeftTracked;
        public bool RightTracked;

        /// <summary>0 = open, 1 = closed (controller grip or hand pinch).</summary>
        public float LeftGrip;
        public float RightGrip;

        /// <summary>Per-finger curl of each hand (Task 21 Step 3c), for the giant mannequin's fingers.</summary>
        public HandCurls LeftCurls;
        public HandCurls RightCurls;

        /// <summary>Index into the avatar color palette.</summary>
        public byte ColorIndex;

        /// <summary>Power-ups active on this player (Task 30): <see cref="PowerUpMath.InvisibleFlag"/>, <see cref="PowerUpMath.ImmuneFlag"/>.</summary>
        public byte Powers;

        /// <summary>
        /// Size multiplier for drawing a player's body parts: giants are drawn at real size, tiny
        /// players at 1/S (their poses already arrive S times closer to the board, design §4).
        /// Transitioning uses the tiny size, but avatars are hidden while transitioning anyway.
        /// </summary>
        public static float AvatarScale(PlayerMode mode, float scale) =>
            mode == PlayerMode.Giant ? 1f : 1f / scale;
    }

    /// <summary>Wire format for <see cref="AvatarState"/>: fields in declaration order, 108 bytes (curls are one byte per finger; Powers added in Task 30).</summary>
    public static class AvatarStateCodec
    {
        public static void Write(NetworkWriter writer, in AvatarState state)
        {
            writer.Write((byte)state.Mode);
            writer.Write(state.IsAligned);
            WritePose(writer, state.Head);
            WritePose(writer, state.LeftHand);
            WritePose(writer, state.RightHand);
            writer.Write(state.LeftTracked);
            writer.Write(state.RightTracked);
            writer.Write(state.LeftGrip);
            writer.Write(state.RightGrip);
            WriteCurls(writer, state.LeftCurls);
            WriteCurls(writer, state.RightCurls);
            writer.Write(state.ColorIndex);
            writer.Write(state.Powers);
        }

        public static AvatarState Read(NetworkReader reader) => new AvatarState
        {
            Mode = (PlayerMode)reader.ReadByte(),
            IsAligned = reader.ReadBool(),
            Head = ReadPose(reader),
            LeftHand = ReadPose(reader),
            RightHand = ReadPose(reader),
            LeftTracked = reader.ReadBool(),
            RightTracked = reader.ReadBool(),
            LeftGrip = reader.ReadSingle(),
            RightGrip = reader.ReadSingle(),
            LeftCurls = ReadCurls(reader),
            RightCurls = ReadCurls(reader),
            ColorIndex = reader.ReadByte(),
            Powers = reader.ReadByte(),
        };

        static void WritePose(NetworkWriter writer, Pose pose)
        {
            writer.Write(pose.position);
            writer.Write(pose.rotation);
        }

        static void WriteCurls(NetworkWriter writer, HandCurls curls)
        {
            for (var i = 0; i < HandCurls.FingerCount; i++)
                writer.Write(HandCurls.ToByte(curls[i]));
        }

        static HandCurls ReadCurls(NetworkReader reader)
        {
            var curls = new HandCurls();
            for (var i = 0; i < HandCurls.FingerCount; i++)
                curls[i] = HandCurls.FromByte(reader.ReadByte());
            return curls;
        }

        static Pose ReadPose(NetworkReader reader) => new Pose(reader.ReadVector3(), reader.ReadQuaternion());
    }
}
