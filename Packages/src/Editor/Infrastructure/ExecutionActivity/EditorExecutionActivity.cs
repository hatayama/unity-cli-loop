using System;
using System.Collections.Generic;
using System.Threading;
using UnityEditor;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Infrastructure
{
    /// <summary>
    /// Keeps the operating system from throttling the Editor while it runs a command, and knows whether one runs.
    /// Each hold starts one activity, and that activity ends exactly once: when the hold is disposed,
    /// or when the registry closes before a domain reload, whichever comes first.
    /// </summary>
    internal sealed class EditorExecutionActivity
    {
        private const string ActivityReason = UnityCliLoopConstants.DISPLAY_NAME + " is executing a command";

        private readonly IProcessActivityApi _api;
        private readonly object _gate = new object();

        // Why one set of live tokens: it is the single record of which token is still owed an End, so a
        // second Dispose, or a Dispose after closing, finds nothing and cannot end a token twice. Ending a
        // token twice touches released native memory and brings the Editor down.
        private readonly HashSet<IntPtr> _liveTokens = new HashSet<IntPtr>();
        private bool _closed;
        private bool _unavailable;

        // Why counted apart from the live tokens: a platform without an activity gives out no token, and a command
        // runs there all the same.
        private int _openHoldCount;

        internal EditorExecutionActivity(IProcessActivityApi api)
        {
            UnityEngine.Debug.Assert(api != null, "api must not be null");

            _api = api ?? throw new ArgumentNullException(nameof(api));
        }

        /// <summary>
        /// Creates the registry for this Editor domain: it holds the macOS activity on macOS and holds
        /// nothing on other platforms. It closes itself before the next domain reload,
        /// because a reload abandons awaiting commands without disposing their holds, and the native
        /// activity would outlive the domain that started it.
        /// </summary>
        internal static EditorExecutionActivity CreateForEditor()
        {
            IProcessActivityApi api = UnityEngine.Application.platform == UnityEngine.RuntimePlatform.OSXEditor
                ? new MacProcessActivityApi()
                : new InertProcessActivityApi();
            EditorExecutionActivity activity = new EditorExecutionActivity(api);
            AssemblyReloadEvents.beforeAssemblyReload += activity.ReleaseAllAndClose;
            return activity;
        }

        /// <summary>
        /// Whether a command is running, on every platform. Any thread may read it.
        /// </summary>
        internal bool IsHeld => Volatile.Read(ref _openHoldCount) > 0;

        /// <summary>
        /// Starts holding an activity for one command and returns the handle that ends it.
        /// Any thread may call it. The handle holds no activity when the registry is closed or the platform
        /// starts none; disposing it is still required and still safe.
        /// </summary>
        internal IDisposable Hold()
        {
            IntPtr token = BeginActivity();
            Interlocked.Increment(ref _openHoldCount);
            return new CommandHold(this, token);
        }

        // Returns IntPtr.Zero when no activity was started.
        private IntPtr BeginActivity()
        {
            // Why Begin runs inside the lock: a close that races with this call must either see the new
            // token in the set and end it, or have closed before Begin, so no token escapes the set.
            lock (_gate)
            {
                if (_closed || _unavailable)
                {
                    return IntPtr.Zero;
                }

                IntPtr token;
                try
                {
                    token = _api.Begin(ActivityReason);
                }
                catch (Exception exception) when (exception is DllNotFoundException || exception is EntryPointNotFoundException)
                {
                    // Why only these two are caught: they mean the platform lacks the native entry points,
                    // and the activity only keeps a command fast, so a missing API must cost speed, never the
                    // command. Any other exception is a bug in the adapter and reaches the caller.
                    _unavailable = true;
                    UnityEngine.Debug.LogWarning(
                        $"[{UnityCliLoopConstants.PROJECT_NAME}] Commands may run slower while the Editor is in the background until the next domain reload: the activity that stops the operating system from throttling the Editor is unavailable ({exception.Message}).");
                    return IntPtr.Zero;
                }

                if (token != IntPtr.Zero)
                {
                    _liveTokens.Add(token);
                }

                return token;
            }
        }

        /// <summary>
        /// Ends every live activity and stops starting new ones. It runs before a domain reload;
        /// calling it again does nothing.
        /// </summary>
        internal void ReleaseAllAndClose()
        {
            lock (_gate)
            {
                _closed = true;
                IntPtr[] tokens = new IntPtr[_liveTokens.Count];
                _liveTokens.CopyTo(tokens);
                // Why clear before ending: every token handed to End has already left the set, so a hold
                // disposed later finds nothing and cannot end it a second time. A second end is a crash, not
                // an exception: endActivity: on an ended token stops the Editor with SIGTRAP. A mutation test
                // brought the Editor down this way when a hold disposed after a reload's close ended its token.
                _liveTokens.Clear();
                foreach (IntPtr token in tokens)
                {
                    // Why a failure is logged instead of thrown: Unity runs every beforeAssemblyReload
                    // subscriber from one loop with no isolation, so an exception here would skip the
                    // subscribers after this one, including the one that stops the server before the
                    // domain is unloaded. The domain is about to be discarded, so the log is the only
                    // place left to report it, and the remaining tokens are still ended.
                    try
                    {
                        _api.End(token);
                    }
                    catch (Exception exception)
                    {
                        UnityEngine.Debug.LogException(exception);
                    }
                }
            }
        }

        private void Release(IntPtr token)
        {
            // Why before End: the command is over even when End throws.
            Interlocked.Decrement(ref _openHoldCount);
            lock (_gate)
            {
                // Why remove before End: the token must leave the set even when End throws, so neither a
                // second Dispose nor a later close can end it again. Ending a token twice does not throw: the
                // Editor stops with SIGTRAP, as a mutation test that skipped this check showed.
                if (!_liveTokens.Remove(token))
                {
                    return;
                }

                _api.End(token);
            }
        }

        /// <summary>
        /// Handle for one running command; disposing it ends the command's activity, if it has one, once.
        /// </summary>
        private sealed class CommandHold : IDisposable
        {
            private readonly EditorExecutionActivity _owner;
            private readonly IntPtr _token;
            private int _disposed;

            internal CommandHold(EditorExecutionActivity owner, IntPtr token)
            {
                _owner = owner;
                _token = token;
            }

            public void Dispose()
            {
                if (Interlocked.Exchange(ref _disposed, 1) != 0)
                {
                    return;
                }

                _owner.Release(_token);
            }
        }
    }
}
