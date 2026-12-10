using BeneathTheVeil.Player;
using NUnit.Framework;

namespace BeneathTheVeil.Tests
{
    /// <summary>Edit Mode checks of the reusable hold-to-confirm logic used by every prompt.</summary>
    public class HoldInteractionTests
    {
        private readonly object target = new object();
        private readonly object other = new object();

        [Test]
        public void Completes_Once_AfterTheDuration()
        {
            var hold = new HoldInteraction();
            hold.Begin(target, 0, 0.5f);
            Assert.IsFalse(hold.Tick(target, true, 0.3f, out _));
            Assert.That(hold.Progress, Is.EqualTo(0.6f).Within(0.001f));
            Assert.IsTrue(hold.Tick(target, true, 0.3f, out object completed));
            Assert.AreSame(target, completed);
            Assert.IsFalse(hold.IsHolding, "A finished hold ends itself");
            Assert.IsFalse(hold.Tick(target, true, 1f, out _), "Keeping the key held does not trigger again");
        }

        [Test]
        public void ReleasingTheKey_Cancels()
        {
            var hold = new HoldInteraction();
            hold.Begin(target, 1, 0.8f);
            hold.Tick(target, true, 0.5f, out _);
            Assert.IsFalse(hold.Tick(target, false, 0.5f, out _));
            Assert.IsFalse(hold.IsHolding);
            Assert.That(hold.Progress, Is.Zero);
        }

        [Test]
        public void LookingAwayOrLeavingRange_Cancels()
        {
            var hold = new HoldInteraction();
            hold.Begin(target, 0, 0.5f);
            hold.Tick(target, true, 0.2f, out _);
            Assert.IsFalse(hold.Tick(other, true, 0.5f, out _), "Different target");
            Assert.IsFalse(hold.IsHolding);

            hold.Begin(target, 0, 0.5f);
            Assert.IsFalse(hold.Tick(null, true, 0.5f, out _), "Out of range / nothing looked at");
            Assert.IsFalse(hold.IsHolding);
        }

        [Test]
        public void ExplicitCancel_StopsTheHold()
        {
            var hold = new HoldInteraction();
            hold.Begin(target, 0, 1.5f);
            hold.Cancel();
            Assert.IsFalse(hold.Tick(target, true, 2f, out _));
        }
    }
}
