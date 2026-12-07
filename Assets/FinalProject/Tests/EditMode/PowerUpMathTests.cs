using FinalProject.Players;
using NUnit.Framework;
using UnityEngine;

namespace FinalProject.Tests
{
    public class PowerUpMathTests
    {
        [Test]
        public void PowerFor_SameInputs_SamePower()
        {
            for (var g = 0; g < 20; g++)
                Assert.AreEqual(PowerUpMath.PowerFor(1234, 3, g), PowerUpMath.PowerFor(1234, 3, g));
        }

        [Test]
        public void PowerFor_GivesBothPowers()
        {
            int invisible = 0, immune = 0;
            for (var spot = 0; spot < 10; spot++)
                for (var g = 0; g < 10; g++)
                {
                    var kind = PowerUpMath.PowerFor(98765, spot, g);
                    Assert.AreNotEqual(PowerUpKind.None, kind);
                    if (kind == PowerUpKind.Invisibility) invisible++; else immune++;
                }
            Assert.Greater(invisible, 25, "invisibility should come up often");
            Assert.Greater(immune, 25, "immunity should come up often");
        }

        [Test]
        public void PowerFor_DifferentSeeds_DifferentLayouts()
        {
            var differences = 0;
            for (var spot = 0; spot < 16; spot++)
                if (PowerUpMath.PowerFor(1, spot, 0) != PowerUpMath.PowerFor(2, spot, 0))
                    differences++;
            Assert.Greater(differences, 0);
        }

        [Test]
        public void CanPickUp_StandingOnSpot() =>
            Assert.IsTrue(PowerUpMath.CanPickUp(new Vector3(0.1f, 0f, 0.1f), new Vector3(0.1f, 0f, 0.1f), 0.015f, 0.04f));

        [Test]
        public void CanPickUp_TooFarSideways() =>
            Assert.IsFalse(PowerUpMath.CanPickUp(new Vector3(0.12f, 0f, 0.1f), new Vector3(0.1f, 0f, 0.1f), 0.015f, 0.04f));

        [Test]
        public void CanPickUp_FloorAbove() =>
            Assert.IsFalse(PowerUpMath.CanPickUp(new Vector3(0.1f, 0.1f, 0.1f), new Vector3(0.1f, 0f, 0.1f), 0.015f, 0.04f));

        [Test]
        public void Flag_MatchesKind()
        {
            Assert.AreEqual(PowerUpMath.InvisibleFlag, PowerUpMath.Flag(PowerUpKind.Invisibility));
            Assert.AreEqual(PowerUpMath.ImmuneFlag, PowerUpMath.Flag(PowerUpKind.Immunity));
            Assert.AreEqual((byte)0, PowerUpMath.Flag(PowerUpKind.None));
        }
    }
}
