using System;
using System.Reflection;
using NUnit.Framework;

namespace GGFramework.Demo.Tests
{
    public class SmokeDeadlineTests
    {
        private const BindingFlags Members = BindingFlags.NonPublic | BindingFlags.Instance;
        private static readonly Type Policy = Type.GetType(
            "GGFramework.Demo.Editor.SmokeDeadline, Assembly-CSharp-Editor", true);
        private object clock;

        [SetUp]
        public void Begin() => clock = Activator.CreateInstance(Policy, Members, null, new object[] { 10d }, null);

        private double Deadline => (double)Policy.GetProperty("Deadline", Members).GetValue(clock);
        private void Advance(double now, int checks) =>
            Policy.GetMethod("Advance", Members).Invoke(clock, new object[] { now, checks });
        private void Hot(double now, double elapsed) =>
            Policy.GetMethod("ObserveHot", Members).Invoke(clock, new object[] { now, elapsed });

        [Test]
        public void SlowDomainReloadDoesNotConsumeExerciseWindowOrExtendEntryLimit()
        {
            var entry = Policy.GetMethod("CanEnter", BindingFlags.NonPublic | BindingFlags.Static);
            bool CanEnter(double start, double now) => (bool)entry.Invoke(null, new object[] { start, now });
            Assert.IsFalse(CanEnter(-1, 20));
            Assert.IsFalse(CanEnter(10, 9));
            Assert.IsTrue(CanEnter(10, 268));
            Assert.IsTrue(CanEnter(10, 609.99));
            Assert.IsFalse(CanEnter(10, 610));
            clock = Activator.CreateInstance(Policy, Members, null, new object[] { 268d }, null);
            Assert.AreEqual(368, Deadline);
            Advance(368, 1);
            Assert.AreEqual(368, Deadline);
        }

        [Test]
        public void NoProgressAndRepeatedChecksDoNotRenew()
        {
            Advance(55, 0);
            Assert.AreEqual(110, Deadline);
            Advance(90, 37);
            Advance(121, 37);
            Advance(125, 36);
            Assert.AreEqual(190, Deadline);
        }

        [Test]
        public void ProgressCanCrossOriginalDeadlineButCannotRenewForever()
        {
            Advance(89, 91);
            Advance(115, 96);
            Advance(205, 101);
            Assert.AreEqual(210, Deadline);
        }

        [Test]
        public void LateStageAndLateHotProgressCannotReviveExpiredRun()
        {
            Advance(110, 1);
            Hot(111, 30);
            Assert.AreEqual(110, Deadline);
        }

        [Test]
        public void CumulativeHotTimeIsCreditedOnceAndCapped()
        {
            Advance(100, 101);
            Assert.AreEqual(200, Deadline);
            Hot(130, 30);
            Assert.AreEqual(230, Deadline);
            Hot(133, 30);
            Hot(140, 25);
            Assert.AreEqual(230, Deadline);
            Hot(150, 50);
            Hot(210, 110);
            Hot(270, 170);
            Hot(350, 250);
            Assert.AreEqual(450, Deadline);
            Hot(420, 320);
            Hot(500, 400);
            Hot(580, 480);
            Hot(660, 560);
            Hot(740, 640);
            Assert.AreEqual(800, Deadline);
            Advance(780, 216);
            Assert.AreEqual(810, Deadline);
        }
    }
}
