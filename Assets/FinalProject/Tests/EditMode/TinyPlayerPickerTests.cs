using System.Collections.Generic;
using FinalProject.Players;
using NUnit.Framework;
using UnityEngine;

namespace FinalProject.Tests
{
    public class TinyPlayerPickerTests
    {
        const float k_Radius = 0.03f;
        const float k_Height = 0.038f;

        static List<(int, Vector3, float)> One(Vector3 feet) => new List<(int, Vector3, float)> { (7, feet, k_Height) };

        [Test]
        public void DirectlyAbove_Picked()
        {
            Assert.IsTrue(TinyPlayerPicker.TryPick(new Vector3(0.1f, 0.02f, 0.1f), One(new Vector3(0.1f, 0f, 0.1f)), k_Radius, out var id));
            Assert.AreEqual(7, id);
        }

        [Test]
        public void TooFarSideways_NotPicked()
        {
            Assert.IsFalse(TinyPlayerPicker.TryPick(new Vector3(0.04f, 0.02f, 0f), One(Vector3.zero), k_Radius, out var id));
            Assert.AreEqual(-1, id);
        }

        [Test]
        public void TooHigh_NotPicked() =>
            Assert.IsFalse(TinyPlayerPicker.TryPick(new Vector3(0f, 0.1f, 0f), One(Vector3.zero), k_Radius, out _));

        [Test]
        public void JustAboveTheHead_Picked() =>
            Assert.IsTrue(TinyPlayerPicker.TryPick(new Vector3(0f, k_Height + 0.02f, 0f), One(Vector3.zero), k_Radius, out _));

        [Test]
        public void TwoPlayers_PicksNearest()
        {
            var players = new List<(int, Vector3, float)>
            {
                (1, new Vector3(0f, 0f, 0f), k_Height),
                (2, new Vector3(0.02f, 0f, 0f), k_Height),
            };
            Assert.IsTrue(TinyPlayerPicker.TryPick(new Vector3(0.015f, 0.02f, 0f), players, k_Radius, out var id));
            Assert.AreEqual(2, id);
        }

        [Test]
        public void NoPlayers_NotPicked() =>
            Assert.IsFalse(TinyPlayerPicker.TryPick(Vector3.zero, new List<(int, Vector3, float)>(), k_Radius, out _));
    }
}
