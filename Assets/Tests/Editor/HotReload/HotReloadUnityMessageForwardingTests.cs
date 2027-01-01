using System;
using System.Collections.Generic;
using System.Reflection;

using NUnit.Framework;

using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Covers reconciling the proxies against the domain: which target types get bound, when a
    /// binding is rebuilt, and how a proxy that cannot be built is reported.
    /// </summary>
    public class HotReloadUnityMessageForwardingTests
    {
        private const string FixturePath = "Assets/Tests/Editor/HotReload/ForwardingFixture.cs";
        private const string SecondPath = "Assets/Tests/Editor/HotReload/ForwardingSecondFixture.cs";

        private readonly List<GameObject> _created = new List<GameObject>();
        private HotReloadDomainTestScope _scope;
        private HotReloadDomainTestAccess _access;
        private HotReloadUnityMessageProxyAttacher _attacher;
        private HotReloadUnityMessageForwarding _forwarding;

        [SetUp]
        public void SetUp()
        {
            _scope = new HotReloadDomainTestScope();
            _access = new HotReloadDomainTestAccess();
            _attacher = new HotReloadUnityMessageProxyAttacher(
                new HotReloadStubPlayModeQuery { IsPlaying = false },
                new HotReloadUnityMessageProxyTypeBuilder());
            _forwarding = new HotReloadUnityMessageForwarding(_access.Domain, _attacher);
        }

        [TearDown]
        public void TearDown()
        {
            _forwarding.Clear();
            foreach (GameObject gameObject in _created)
            {
                if (gameObject != null)
                {
                    UnityEngine.Object.DestroyImmediate(gameObject);
                }
            }

            _created.Clear();
            _scope.Dispose();
        }

        /// <summary>
        /// What: an added method the engine would dispatch as a Unity message binds its target type.
        /// </summary>
        [Test]
        public void Reconcile_WithAnAddedForwardedMessage_BindsTheTargetType()
        {
            RegisterAdded(FixturePath, "Fixture.Update", ShimOf(typeof(HotReloadUnityMessageProxyFixtureShims), "Update"));

            _forwarding.Reconcile(null);

            Assert.That(_attacher.FindProxyType(typeof(HotReloadUnityMessageProxyFixture)), Is.Not.Null);
        }

        /// <summary>
        /// What: reconciling again over unchanged shims keeps the proxy type already built, so an
        /// editor update does not emit a new type every tick.
        /// </summary>
        [Test]
        public void Reconcile_RunTwiceOverTheSameShims_KeepsTheProxyTypeItBuilt()
        {
            RegisterAdded(FixturePath, "Fixture.Update", ShimOf(typeof(HotReloadUnityMessageProxyFixtureShims), "Update"));
            _forwarding.Reconcile(null);
            Type first = _attacher.FindProxyType(typeof(HotReloadUnityMessageProxyFixture));

            _forwarding.Reconcile(null);

            Assert.That(_attacher.FindProxyType(typeof(HotReloadUnityMessageProxyFixture)), Is.SameAs(first));
        }

        /// <summary>
        /// What: re-applying the same method produces a new shim, and the proxy type already
        /// attached is kept while its messages now reach the new shim, so an added Start does not
        /// run again on a reload that left this type's messages as they were.
        /// </summary>
        [Test]
        public void Reconcile_AfterTheSameMethodKeyGotANewShim_KeepsTheProxyTypeAndForwardsToTheNewShim()
        {
            RegisterAdded(FixturePath, "Fixture.Update", ShimOf(typeof(HotReloadUnityMessageProxyFixtureShims), "Update"));
            _forwarding.Reconcile(null);
            Type first = _attacher.FindProxyType(typeof(HotReloadUnityMessageProxyFixture));
            RegisterAdded(
                FixturePath,
                "Fixture.Update",
                ShimOf(typeof(HotReloadUnityMessageDuplicateFixtureShims), "Update"));

            _forwarding.Reconcile(null);

            Type second = _attacher.FindProxyType(typeof(HotReloadUnityMessageProxyFixture));
            Assert.That(second, Is.SameAs(first));
            HotReloadUnityMessageProxyFixture target = CreateFixture();
            InvokeMessage(Attach(second, target), "Update");
            Assert.That(target.UpdateCount, Is.EqualTo(100), "The new shim adds 100; the first one adds 1.");
        }

        /// <summary>
        /// What: a reload that adds another message to the same type rebuilds the proxy type,
        /// because the proxy has to declare the new message for Unity to call it.
        /// </summary>
        [Test]
        public void Reconcile_AfterTheMessageSetChanged_RebuildsTheProxyType()
        {
            RegisterAdded(FixturePath, "Fixture.Update", ShimOf(typeof(HotReloadUnityMessageProxyFixtureShims), "Update"));
            _forwarding.Reconcile(null);
            Type first = _attacher.FindProxyType(typeof(HotReloadUnityMessageProxyFixture));
            RegisterAdded(FixturePath, "Fixture.Start", ShimOf(typeof(HotReloadUnityMessageProxyFixtureShims), "Start"));

            _forwarding.Reconcile(null);

            Type second = _attacher.FindProxyType(typeof(HotReloadUnityMessageProxyFixture));
            Assert.That(second, Is.Not.Null);
            Assert.That(second, Is.Not.SameAs(first));
        }

        /// <summary>
        /// What: reverting everything leaves the domain with no added messages, and the next
        /// reconcile unbinds the type rather than leaving proxies bound to shims that are gone.
        /// </summary>
        [Test]
        public void Reconcile_AfterEverythingWasReverted_UnbindsTheTargetType()
        {
            RegisterAdded(FixturePath, "Fixture.Update", ShimOf(typeof(HotReloadUnityMessageProxyFixtureShims), "Update"));
            _forwarding.Reconcile(null);
            HotReloadCompositionRoot.Services.Patcher.RevertAll();

            _forwarding.Reconcile(null);

            Assert.That(_attacher.FindProxyType(typeof(HotReloadUnityMessageProxyFixture)), Is.Null);
            Assert.That(_attacher.BoundTargetTypes, Is.Empty);
        }

        /// <summary>
        /// What: a target type whose proxy cannot be emitted is reported once and left unbound,
        /// while the other types of the same run are bound as usual.
        /// </summary>
        [Test]
        public void Reconcile_WhenAProxyCannotBeBuilt_WarnsAndStillBindsTheOtherTypes()
        {
            RegisterUnbuildableFixture();
            RegisterAdded(
                SecondPath,
                "Internal.Update",
                ShimOf(typeof(HotReloadUnityMessageInternalFixtureShims), "Update"));
            List<string> warnings = new List<string>();

            _forwarding.Reconcile(warnings);

            Assert.That(warnings.Count, Is.EqualTo(1));
            Assert.That(warnings[0], Does.Contain(typeof(HotReloadUnityMessageProxyFixture).FullName));
            Assert.That(_attacher.FindProxyType(typeof(HotReloadUnityMessageProxyFixture)), Is.Null);
            Assert.That(_attacher.FindProxyType(typeof(HotReloadUnityMessageInternalFixture)), Is.Not.Null);
        }

        /// <summary>
        /// What: an editor update that meets the failure first records it silently, and the run
        /// that asks for warnings still gets exactly one line about it.
        /// </summary>
        [Test]
        public void Reconcile_AfterATickMetTheFailureFirst_StillReportsItToTheRun()
        {
            RegisterUnbuildableFixture();
            _forwarding.Tick();
            List<string> warnings = new List<string>();

            _forwarding.Reconcile(warnings);

            Assert.That(warnings.Count, Is.EqualTo(1));
            Assert.That(warnings[0], Does.Contain(typeof(HotReloadUnityMessageProxyFixture).FullName));
            Assert.That(_attacher.FindProxyType(typeof(HotReloadUnityMessageProxyFixture)), Is.Null);
        }

        /// <summary>
        /// What: the shims that already failed are not built again, so a reconcile over them
        /// reports the failure the first attempt produced rather than a newly raised one.
        /// </summary>
        [Test]
        public void Reconcile_RunAgainOverFailingShims_ReportsTheFailureItAlreadyKnows()
        {
            RegisterUnbuildableFixture();
            List<string> first = new List<string>();
            _forwarding.Reconcile(first);
            List<string> second = new List<string>();

            _forwarding.Reconcile(second);

            Assert.That(second, Is.EqualTo(first));
        }

        // The same message added to one type twice: a proxy could only declare it once, so building
        // the binding refuses, which is the failure this feature has to survive.
        private void RegisterUnbuildableFixture()
        {
            HotReloadFileGeneration generation = _access.GetOrBeginAddedMemberGeneration(FixturePath);
            generation.RegisterAddedMethod(
                "Fixture.Update.A",
                ShimOf(typeof(HotReloadUnityMessageProxyFixtureShims), "Update"),
                FixturePath,
                "Update",
                "Fixture",
                HotReloadUnreadInvocationCounter.Field);
            generation.RegisterAddedMethod(
                "Fixture.Update.B",
                ShimOf(typeof(HotReloadUnityMessageDuplicateFixtureShims), "Update"),
                FixturePath,
                "Update",
                "Fixture",
                HotReloadUnreadInvocationCounter.Field);
        }

        private void RegisterAdded(string projectRelativePath, string methodKey, MethodInfo shim)
        {
            _access.GetOrBeginAddedMemberGeneration(projectRelativePath)
                .RegisterAddedMethod(
                    methodKey,
                    shim,
                    projectRelativePath,
                    shim.Name,
                    "Fixture",
                    HotReloadUnreadInvocationCounter.Field);
        }

        private HotReloadUnityMessageProxyFixture CreateFixture()
        {
            GameObject owner = new GameObject("ForwardingTests_Target");
            _created.Add(owner);
            return owner.AddComponent<HotReloadUnityMessageProxyFixture>();
        }

        private static HotReloadUnityMessageProxy Attach(Type proxyType, MonoBehaviour target)
        {
            using (HotReloadUnityMessageProxy.BeginPendingTarget(target))
            {
                return (HotReloadUnityMessageProxy)target.gameObject.AddComponent(proxyType);
            }
        }

        private static void InvokeMessage(HotReloadUnityMessageProxy proxy, string messageName)
        {
            MethodInfo message = proxy.GetType().GetMethod(
                messageName,
                BindingFlags.Public | BindingFlags.Instance);
            Assert.That(message, Is.Not.Null, "The generated proxy must declare " + messageName + ".");
            message.Invoke(proxy, null);
        }

        private static MethodInfo ShimOf(Type host, string methodName)
        {
            MethodInfo shim = host.GetMethod(methodName, BindingFlags.Public | BindingFlags.Static);
            Assert.That(shim, Is.Not.Null, "The fixture shim method must exist.");
            return shim;
        }
    }
}
