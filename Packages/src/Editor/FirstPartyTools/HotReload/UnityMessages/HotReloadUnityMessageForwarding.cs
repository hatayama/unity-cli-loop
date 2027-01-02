using System;
using System.Collections.Generic;
using System.Reflection;

using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Keeps the proxies in step with the domain: it reads which added methods are Unity messages
    /// right now and tells the attacher what to bind, unbind, or leave alone.
    /// </summary>
    /// <remarks>
    /// Why the domain is re-read rather than told what changed: a group commit, a re-applied file,
    /// a revert, and a run cancelled halfway all leave the domain as the one truthful record, and
    /// reconciling from it means the next tick agrees with it no matter which path got there.
    /// </remarks>
    internal sealed class HotReloadUnityMessageForwarding
    {
        private readonly HotReloadDomain _domain;
        private readonly HotReloadUnityMessageProxyAttacher _attacher;
        // The shims each target type was last bound with, whose methods are compared by reference: a re-applied
        // edit produces new MethodInfo objects even when the method keys are unchanged, and that is
        // exactly the case a rebuild is needed for.
        private readonly Dictionary<Type, HotReloadUnityMessageShim[]> _boundShimsByTarget =
            new Dictionary<Type, HotReloadUnityMessageShim[]>();
        // The shim methods that already failed to build, with the failure they produced: the build
        // is not retried until the user edits the file again, while the message is kept so a run
        // can still report a failure an editor update happened to find first.
        private readonly Dictionary<Type, FailedBinding> _failedShimsByTarget =
            new Dictionary<Type, FailedBinding>();

        internal HotReloadUnityMessageForwarding(
            HotReloadDomain domain,
            HotReloadUnityMessageProxyAttacher attacher)
        {
            Debug.Assert(domain != null, "domain must not be null.");
            Debug.Assert(attacher != null, "attacher must not be null.");
            _domain = domain;
            _attacher = attacher;
        }

        /// <summary>
        /// Brings the bindings up to date with the domain, adding a line to
        /// <paramref name="warnings"/> for every target type whose proxy could not be built.
        /// </summary>
        internal void Reconcile(List<string> warnings)
        {
            Dictionary<Type, HotReloadUnityMessageShim[]> grouped = GroupForwardedShims();
            UnbindTypesNoLongerForwarded(grouped);
            foreach (KeyValuePair<Type, HotReloadUnityMessageShim[]> pair in grouped)
            {
                ReconcileTargetType(pair.Key, pair.Value, warnings);
            }
        }

        /// <summary>Reconciles and then attaches; the editor update calls this.</summary>
        internal void Tick()
        {
            Reconcile(null);
            _attacher.Tick();
        }

        /// <summary>Takes every proxy off and forgets what was bound.</summary>
        internal void Clear()
        {
            _attacher.Clear();
            _boundShimsByTarget.Clear();
            _failedShimsByTarget.Clear();
        }

        internal void Suspend()
        {
            _attacher.Suspend();
        }

        internal void Resume()
        {
            _attacher.Resume();
        }

        private Dictionary<Type, HotReloadUnityMessageShim[]> GroupForwardedShims()
        {
            Dictionary<Type, List<HotReloadUnityMessageShim>> shimsByTarget = new Dictionary<Type, List<HotReloadUnityMessageShim>>();
            // The domain hands them back sorted by method key, which is what makes the reference
            // comparison below stable across reconciles that changed nothing.
            foreach (HotReloadAddedMemberInfo member in _domain.DescribeAddedMembers())
            {
                MethodInfo shim = member.ShimMethod;
                if (shim == null)
                {
                    continue;
                }

                HotReloadUnityMessageDetector.Classification classification =
                    HotReloadUnityMessageDetector.Classify(member.MethodName, shim, out Type targetType);
                if (classification != HotReloadUnityMessageDetector.Classification.Forwarded)
                {
                    continue;
                }

                if (!shimsByTarget.TryGetValue(targetType, out List<HotReloadUnityMessageShim> shims))
                {
                    shims = new List<HotReloadUnityMessageShim>();
                    shimsByTarget.Add(targetType, shims);
                }

                shims.Add(new HotReloadUnityMessageShim(member.MethodName, shim));
            }

            Dictionary<Type, HotReloadUnityMessageShim[]> grouped = new Dictionary<Type, HotReloadUnityMessageShim[]>();
            foreach (KeyValuePair<Type, List<HotReloadUnityMessageShim>> pair in shimsByTarget)
            {
                grouped.Add(pair.Key, pair.Value.ToArray());
            }

            return grouped;
        }

        private void UnbindTypesNoLongerForwarded(Dictionary<Type, HotReloadUnityMessageShim[]> grouped)
        {
            List<Type> gone = new List<Type>();
            foreach (KeyValuePair<Type, HotReloadUnityMessageShim[]> pair in _boundShimsByTarget)
            {
                if (!grouped.ContainsKey(pair.Key))
                {
                    gone.Add(pair.Key);
                }
            }

            foreach (Type targetType in gone)
            {
                _attacher.Unbind(targetType);
                _boundShimsByTarget.Remove(targetType);
                _failedShimsByTarget.Remove(targetType);
            }
        }

        private void ReconcileTargetType(Type targetType, HotReloadUnityMessageShim[] shims, List<string> warnings)
        {
            if (SameReferences(Lookup(_boundShimsByTarget, targetType), shims))
            {
                return;
            }

            if (_failedShimsByTarget.TryGetValue(targetType, out FailedBinding failed)
                && SameReferences(failed.Shims, shims))
            {
                // Why the warning is repeated while the build is not: the editor update reconciles
                // with nowhere to report to, so it can meet a failure first and leave the run that
                // asked for warnings finishing silently about a message that will never arrive.
                warnings?.Add(FailureWarning(targetType, failed.Failure));
                return;
            }

            if (!TryBind(targetType, shims, out string failure))
            {
                // The type keeps nothing until the user edits it again, so a failed rebuild never
                // silently leaves the previous messages running against the new shims.
                _attacher.Unbind(targetType);
                _boundShimsByTarget.Remove(targetType);
                _failedShimsByTarget[targetType] = new FailedBinding(shims, failure);
                warnings?.Add(FailureWarning(targetType, failure));
                return;
            }

            _boundShimsByTarget[targetType] = shims;
            _failedShimsByTarget.Remove(targetType);
        }

        // The only place this feature catches: building the forwarders and emitting the proxy type
        // run the runtime's own IL checks over shapes that came from the user's edit, and a refusal
        // has to become one warning rather than take the whole run down.
        private bool TryBind(Type targetType, HotReloadUnityMessageShim[] shims, out string failure)
        {
            try
            {
                HotReloadUnityMessageBinding binding =
                    HotReloadUnityMessageForwarderFactory.CreateBinding(targetType, shims);
                // New shims for the same messages keep the proxies already attached, so only a
                // reload that changed the messages themselves puts new ones on and reruns Start.
                if (!_attacher.TryRebind(targetType, binding))
                {
                    _attacher.Bind(targetType, binding);
                }
                failure = null;
                return true;
            }
            catch (Exception exception)
            {
                failure = exception.Message;
                return false;
            }
        }

        private static string FailureWarning(Type targetType, string failure)
        {
            return $"Unity message forwarding for {targetType.FullName} is unavailable: {failure}";
        }

        private static HotReloadUnityMessageShim[] Lookup(Dictionary<Type, HotReloadUnityMessageShim[]> source, Type targetType)
        {
            return source.TryGetValue(targetType, out HotReloadUnityMessageShim[] shims) ? shims : null;
        }

        private static bool SameReferences(HotReloadUnityMessageShim[] left, HotReloadUnityMessageShim[] right)
        {
            if (left == null || right == null || left.Length != right.Length)
            {
                return false;
            }

            for (int index = 0; index < left.Length; index++)
            {
                if (!ReferenceEquals(left[index].Method, right[index].Method))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>The shims a build was last refused for, and the refusal it reported.</summary>
        private readonly struct FailedBinding
        {
            internal FailedBinding(HotReloadUnityMessageShim[] shims, string failure)
            {
                Debug.Assert(shims != null, "shims must not be null.");
                Debug.Assert(!string.IsNullOrEmpty(failure), "failure must not be empty.");
                Shims = shims;
                Failure = failure;
            }

            internal HotReloadUnityMessageShim[] Shims { get; }

            internal string Failure { get; }
        }
    }
}
