using System.Runtime.CompilerServices;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Compiled subscriber whose edited copy subscribes to events of HotReloadAddedEventPublisher.
    /// </summary>
    public sealed class HotReloadAddedEventSubscriber
    {
        private int _received;

        private HotReloadAddedEventPublisher _publisher = new HotReloadAddedEventPublisher();

        public int Received => _received;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void Wire(HotReloadAddedEventPublisher publisher)
        {
            publisher.Existing += Accept;
        }

        // An iterator, so an edit that touches a private member rewrites the whole body.
        public System.Collections.IEnumerator WireLater(HotReloadAddedEventPublisher publisher)
        {
            yield return null;
        }

        public void Accept(int value)
        {
            _received += value;
        }

        public void Tick()
        {
            _received++;
        }

        private void OnValue(int value)
        {
            _received += value;
        }
    }

    /// <summary>
    /// Compiled class that code in another assembly cannot name, so a getter of it that needs an
    /// accessor delegate is refused and one that needs none is applied.
    /// </summary>
    internal static class HotReloadAddedEventHiddenSubscriber
    {
        public static int WireCount => 0;
    }
}
