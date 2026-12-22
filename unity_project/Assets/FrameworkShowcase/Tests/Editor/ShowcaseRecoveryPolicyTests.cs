using System;
using System.Reflection;
using System.Threading;
using NUnit.Framework;

namespace GGFramework.Demo.Tests
{
    public class ShowcaseRecoveryPolicyTests
    {
        private static MethodInfo Policy(string name) =>
            Type.GetType("GGFramework.Demo.ShowcaseRecoveryRequests, Assembly-CSharp", true)
                .GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic);

        [TestCase("/ggaccount/token")]
        [TestCase("/ggaccount/mock-payment")]
        [TestCase("/ggaccount/refresh")]
        [TestCase("/ggaccount/logout")]
        [TestCase("/ggaccount/profile?pay=true")]
        [TestCase("/unknown")]
        public void UnlistedHttpRoutesAreRejectedBeforeUsingTheSession(string path)
        {
            Assert.That(() => Policy("ReadAsync").Invoke(null, new object[] { null, path, CancellationToken.None }),
                Throws.TypeOf<TargetInvocationException>().With.InnerException.TypeOf<InvalidOperationException>());
        }

        [TestCase("score.subscribe", true)]
        [TestCase("score.changes", true)]
        [TestCase("score.award", false)]
        [TestCase("score.subscribe.more", false)]
        [TestCase("payment", false)]
        public void SocketRecoveryHasAnExactAllowList(string route, bool expected)
        {
            Assert.That(Policy("CanRepeatSocketRequest").Invoke(null, new object[] { route }), Is.EqualTo(expected));
        }
    }
}
