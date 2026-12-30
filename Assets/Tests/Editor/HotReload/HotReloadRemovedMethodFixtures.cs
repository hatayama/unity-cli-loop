using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// What an end-to-end test calls the overrides of the fixture below through.
    /// </summary>
    public abstract class HotReloadRemovedMethodFixtureBase : MonoBehaviour
    {
        public virtual int Level => 1;

        public virtual int Rank()
        {
            return 1;
        }
    }

    /// <summary>
    /// A compiled MonoBehaviour an end-to-end test takes members out of, in a copy of this source, to
    /// see which of them the run says the game goes on calling.
    /// </summary>
    public sealed class HotReloadRemovedMethodFixture : HotReloadRemovedMethodFixtureBase
    {
        public int Starts;

        public override int Level => 2;

        public int Score => 3;

        public override int Rank()
        {
            return 2;
        }

        public int Unused()
        {
            return 4;
        }

        private void Start()
        {
            Starts++;
        }

        // Public for the compiled caller in the test's own file.
        public void LateUpdate()
        {
            Starts--;
        }

        private static void Reset()
        {
        }
    }

    /// <summary>
    /// A compiled class Unity sends no messages to, with a method named like one.
    /// </summary>
    public sealed class HotReloadRemovedMethodPlainFixture
    {
        public int Updates;

        public void Update()
        {
            Updates++;
        }
    }
}
