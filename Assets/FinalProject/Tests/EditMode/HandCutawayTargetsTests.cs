using FinalProject.Board;
using NUnit.Framework;
using UnityEngine;

namespace FinalProject.Tests
{
    /// <summary>Which city objects get the hand cutaway (Task 28): towers (with their roofs and balconies) and bridges; nothing else.</summary>
    public class HandCutawayTargetsTests
    {
        GameObject m_City;

        [SetUp]
        public void SetUp() => m_City = new GameObject("City");

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(m_City);

        Transform Add(string name, Transform parent)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        Transform Buildings => m_City.transform.Find("Buildings") ?? Add("Buildings", m_City.transform);

        [Test]
        public void TowerFloor_IsTarget()
        {
            var tower = Add("Tower_03", Buildings);
            Assert.IsTrue(HandCutawayTargets.IsTarget(Add("Tower_03_Floor_2", tower)));
        }

        [Test]
        public void TowerRoof_IsTarget()
        {
            var tower = Add("Tower_03", Buildings);
            Assert.IsTrue(HandCutawayTargets.IsTarget(Add("Tower_03_Roof", tower)));
        }

        [Test]
        public void BalconyOnTowerFloor_IsTarget()
        {
            var floor = Add("Tower_12_Floor_4", Add("Tower_12", Buildings));
            Assert.IsTrue(HandCutawayTargets.IsTarget(Add("Tower_12_Balcony_NS", floor)));
        }

        [Test]
        public void Bridge_IsTarget()
        {
            var bridges = Add("Bridges", m_City.transform);
            Assert.IsTrue(HandCutawayTargets.IsTarget(Add("Bridge_01_Tower_19_Tower_20", bridges)));
        }

        [Test]
        public void HouseRoof_IsNotTarget()
        {
            var house = Add("House_02", Buildings);
            Assert.IsFalse(HandCutawayTargets.IsTarget(Add("House_02_Roof", house)));
        }

        [Test]
        public void HouseFloor_IsNotTarget()
        {
            var house = Add("House_02", Buildings);
            Assert.IsFalse(HandCutawayTargets.IsTarget(Add("House_02_Floor_1", house)));
        }

        [Test]
        public void GroundSidewalksAndGroups_AreNotTargets()
        {
            Assert.IsFalse(HandCutawayTargets.IsTarget(Add("Bridges", m_City.transform)));
            Assert.IsFalse(HandCutawayTargets.IsTarget(Add("Ground", m_City.transform)));
            Assert.IsFalse(HandCutawayTargets.IsTarget(Add("Sidewalks", m_City.transform)));
            Assert.IsFalse(HandCutawayTargets.IsTarget(Buildings));
        }
    }
}
