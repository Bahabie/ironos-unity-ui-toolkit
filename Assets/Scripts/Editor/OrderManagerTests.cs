// =============================================================================
// OrderManagerTests.cs
// Iron Legacy: Industrial Rise
// Logistics & Blueprint-to-Order Requisition Pipeline Verification
// =============================================================================

using NUnit.Framework;
using UnityEngine;
using IronLegacy.Logistics;

namespace IronLegacy.Editor
{
    [TestFixture]
    public class OrderManagerTests
    {
        private GameObject _orderManagerGO;
        private OrderManager _orderManager;

        [SetUp]
        public void SetUp()
        {
            _orderManagerGO = new GameObject("Test_OrderManager");
            _orderManager = _orderManagerGO.AddComponent<OrderManager>();
        }

        [TearDown]
        public void TearDown()
        {
            if (_orderManagerGO != null)
            {
                Object.DestroyImmediate(_orderManagerGO);
            }
        }

        [Test]
        public void OrderManager_BlueprintUnlock_EnablesHigherTierOrders()
        {
            // Initial state: Tier 0 is unlocked by default, Tier 1 is locked
            Assert.IsTrue(_orderManager.IsBlueprintUnlocked(0), "Tier 0 (Basic Fasteners) must be unlocked by default.");
            Assert.IsFalse(_orderManager.IsBlueprintUnlocked(1), "Tier 1 (Construction Framing Nails) must be locked initially.");

            int unlockedTierReceived = -1;
            _orderManager.OnBlueprintTierUnlocked += tier => unlockedTierReceived = tier;

            // Unlock Blueprint Tier 1 (Construction Framing Nails)
            _orderManager.UnlockBlueprintTier(1);

            Assert.IsTrue(_orderManager.IsBlueprintUnlocked(1), "OrderManager.IsBlueprintUnlocked(1) must be true after unlock.");
            Assert.AreEqual(1, unlockedTierReceived, "OnBlueprintTierUnlocked must fire with payload 1.");
            Assert.IsNotNull(_orderManager.AvailableOrders[1], "AvailableOrders[1] template must be populated.");
            Assert.AreEqual("ORD_002_FRAMING_NAILS", _orderManager.AvailableOrders[1].OrderID);
        }
    }
}
