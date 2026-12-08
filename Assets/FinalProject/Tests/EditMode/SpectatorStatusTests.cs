using FinalProject.Spectator;
using NUnit.Framework;
using UnityEngine;

namespace FinalProject.Tests
{
    public class SpectatorStatusTests
    {
        [Test]
        public void NotInRoom_ShowsTheConnectionStatus()
        {
            Assert.That(SpectatorStatus.Line("Connecting", false, false, false, 0f, -1f, 0, 0), Is.EqualTo("Connecting"));
        }

        [Test]
        public void NoGame_ShowsWhoIsAtTheTable()
        {
            Assert.That(SpectatorStatus.Line("In room, 4 players", true, false, false, 0f, -1f, 2, 1),
                Is.EqualTo("Waiting for the next game  ·  1 giant, 2 tiny"));
            Assert.That(SpectatorStatus.Line("In room, 4 players", true, false, false, 0f, -1f, 1, 3),
                Is.EqualTo("Waiting for the next game  ·  3 giants, 1 tiny"));
        }

        [Test]
        public void Countdown_SaysHidersAreHiding()
        {
            Assert.That(SpectatorStatus.Line("In room", true, true, true, 6.2f, 120f, 2, 1),
                Is.EqualTo("Hiders are hiding!  Seeking starts in 7"));
        }

        [Test]
        public void Seeking_ShowsTimeLeftAndHidersLeft()
        {
            Assert.That(SpectatorStatus.Line("In room", true, true, false, 0f, 83f, 2, 1),
                Is.EqualTo("1:23 left  ·  2 hiders still hiding"));
            Assert.That(SpectatorStatus.Line("In room", true, true, false, 0f, 9.5f, 1, 1),
                Is.EqualTo("0:10 left  ·  1 hider still hiding"));
        }

        [Test]
        public void Seeking_WithNoTimeLimit_ShowsOnlyHidersLeft()
        {
            Assert.That(SpectatorStatus.Line("In room", true, true, false, 0f, -1f, 2, 1),
                Is.EqualTo("2 hiders still hiding"));
        }

        [Test]
        public void ShouldSpectate_WindowsPlayer_Yes_Quest_No()
        {
            Assert.That(SpectatorMode.ShouldSpectate(RuntimePlatform.WindowsPlayer, new string[0], false), Is.True);
            Assert.That(SpectatorMode.ShouldSpectate(RuntimePlatform.Android, new string[0], false), Is.False);
        }

        [Test]
        public void ShouldSpectate_Arguments_OverrideThePlatform()
        {
            Assert.That(SpectatorMode.ShouldSpectate(RuntimePlatform.WindowsPlayer, new[] { "x.exe", "-player" }, false), Is.False);
            Assert.That(SpectatorMode.ShouldSpectate(RuntimePlatform.OSXPlayer, new[] { "x", "-spectator" }, false), Is.True);
        }

        [Test]
        public void WantsWindowed_OnlyWhenTheCommandLineAsks()
        {
            Assert.That(SpectatorMode.WantsWindowed(new[] { "x.exe" }), Is.False);
            Assert.That(SpectatorMode.WantsWindowed(new[] { "x.exe", "-windowed" }), Is.True);
            Assert.That(SpectatorMode.WantsWindowed(new[] { "x.exe", "-screen-fullscreen", "0" }), Is.True);
            Assert.That(SpectatorMode.WantsWindowed(null), Is.False);
        }

        [Test]
        public void ShouldSpectate_InTheEditor_OnlyTheToggleCounts()
        {
            Assert.That(SpectatorMode.ShouldSpectate(RuntimePlatform.WindowsEditor, new string[0], true), Is.True);
            Assert.That(SpectatorMode.ShouldSpectate(RuntimePlatform.WindowsEditor, new string[0], false), Is.False);
            Assert.That(SpectatorMode.ShouldSpectate(RuntimePlatform.WindowsEditor, new[] { "-spectator" }, false), Is.False);
        }
    }
}
