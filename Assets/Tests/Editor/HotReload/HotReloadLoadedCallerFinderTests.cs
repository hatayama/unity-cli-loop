using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

using NUnit.Framework;

using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Covers which loaded methods count as callers of a method.
    /// </summary>
    public class HotReloadLoadedCallerFinderTests
    {
        /// <summary>
        /// What: every method that calls the target is found once, and so are the callers of an
        /// accepted caller, also when it calls itself; the callers of another one, a method that only
        /// makes a delegate of the target and a static constructor are not.
        /// </summary>
        [Test]
        public void Find_FollowsAcceptedCallers_AndLeavesOutWhatCannotHoldABody()
        {
            IReadOnlyList<HotReloadLoadedCall> calls = Find(
                GetMethod(nameof(CallerFixture.Target)),
                caller => caller.Name == nameof(CallerFixture.Direct) || caller.Name == nameof(CallerFixture.Recursive));

            Assert.That(
                calls.Select(call => call.Caller.Name + " calls " + call.Target.Name),
                Is.EquivalentTo(new[]
                {
                    "Direct calls Target",
                    "Twice calls Target",
                    "Recursive calls Target",
                    "ThroughDirect calls Direct",
                    "Recursive calls Recursive"
                }));
            Assert.That(
                calls.Select(call => call.Caller.DeclaringType).Distinct(),
                Is.EqualTo(new[] { typeof(CallerFixture) }));
        }

        /// <summary>
        /// What: the call an iterator makes belongs to its state machine, and is named after the
        /// method the user wrote.
        /// </summary>
        [Test]
        public void Find_CallInsideAnIterator_ReturnsTheStateMachineUnderTheUsersName()
        {
            HotReloadLoadedCall call = Find(GetMethod(nameof(CallerFixture.IteratorTarget)), _ => false).Single();

            Assert.That(call.Caller.Name, Is.EqualTo("MoveNext"));
            Assert.That(call.CallerLabel, Does.EndWith("CallerFixture.Iterator()"));
        }

        /// <summary>
        /// What: a method of an assembly the project does not compile has no callers, and does not
        /// make the search fail.
        /// </summary>
        [Test]
        public void Find_MethodOfNoCompiledAssembly_FindsNothing()
        {
            Assert.That(Find(typeof(string).GetMethod(nameof(string.Trim), Type.EmptyTypes), _ => true), Is.Empty);
        }

        private static IReadOnlyList<HotReloadLoadedCall> Find(MethodBase target, Func<MethodBase, bool> follow)
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            return new HotReloadLoadedCallerFinder(projectRoot).Find(new[] { target }, follow);
        }

        private static MethodBase GetMethod(string name)
        {
            return typeof(CallerFixture).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic);
        }

        private static class CallerFixture
        {
            private static readonly int FromStaticConstructor = Target();

            [MethodImpl(MethodImplOptions.NoInlining)]
            internal static int Target()
            {
                return 1;
            }

            internal static int Direct()
            {
                return Target();
            }

            internal static int Twice()
            {
                return Target() + Target();
            }

            internal static int ThroughTwice()
            {
                return Twice();
            }

            internal static int Recursive(int depth)
            {
                return depth == 0 ? Target() : Recursive(depth - 1);
            }

            internal static int ThroughDirect()
            {
                return Direct() + FromStaticConstructor;
            }

            internal static Func<int> MakesADelegate()
            {
                return Target;
            }

            internal static int IteratorTarget()
            {
                return 1;
            }

            internal static IEnumerable<int> Iterator()
            {
                yield return IteratorTarget();
            }
        }
    }
}
