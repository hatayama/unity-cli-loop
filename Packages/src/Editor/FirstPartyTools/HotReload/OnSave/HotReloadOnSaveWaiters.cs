using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// The commands that wait for saved edits, each answered by the first work that began after
    /// it came: work that was under way can have passed a script before its save.
    /// </summary>
    internal sealed class HotReloadOnSaveWaiters
    {
        private readonly List<Waiter> _waiters = new List<Waiter>();

        /// <summary>Whether a command waits that needs a new look at the scripts.</summary>
        internal bool HasUnanswered
        {
            get
            {
                RemoveEnded();
                return _waiters.Exists(waiter => !waiter.IsAnswered);
            }
        }

        /// <summary>Whether a command waits for the work that is under way.</summary>
        internal bool HasAnswered
        {
            get
            {
                RemoveEnded();
                return _waiters.Exists(waiter => waiter.IsAnswered);
            }
        }

        /// <summary>
        /// Adds a command and returns the task it awaits. <paramref name="isAnsweredByRunningWork"/>
        /// lets the work that is under way answer it.
        /// </summary>
        internal Task Add(bool isAnsweredByRunningWork, CancellationToken ct)
        {
            if (ct.IsCancellationRequested)
            {
                return Task.FromCanceled(ct);
            }

            Waiter waiter = new Waiter(isAnsweredByRunningWork, ct);
            _waiters.Add(waiter);
            return waiter.Task;
        }

        /// <summary>Lets the work that begins now answer every command that waits.</summary>
        internal void AnswerAll()
        {
            foreach (Waiter waiter in _waiters)
            {
                waiter.IsAnswered = true;
            }
        }

        /// <summary>Lets go the commands that the work that just ended answers.</summary>
        internal void ReleaseAnswered()
        {
            foreach (Waiter waiter in _waiters)
            {
                if (waiter.IsAnswered)
                {
                    waiter.Release();
                }
            }

            RemoveEnded();
        }

        internal void ReleaseAll()
        {
            AnswerAll();
            ReleaseAnswered();
        }

        // A cancelled command ends by itself, so it is only found here.
        private void RemoveEnded()
        {
            _waiters.RemoveAll(waiter => waiter.Task.IsCompleted);
        }

        private sealed class Waiter
        {
            // Why asynchronously: the command would otherwise run on inside the update that releases
            // it, in the middle of the state change that made it go on.
            private readonly TaskCompletionSource<bool> _ended =
                new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            private readonly CancellationTokenRegistration _cancellation;

            internal Waiter(bool isAnswered, CancellationToken ct)
            {
                IsAnswered = isAnswered;
                _cancellation = ct.Register(() => _ended.TrySetCanceled(ct));
            }

            internal bool IsAnswered { get; set; }

            internal Task Task => _ended.Task;

            internal void Release()
            {
                _cancellation.Dispose();
                _ended.TrySetResult(true);
            }
        }
    }
}
