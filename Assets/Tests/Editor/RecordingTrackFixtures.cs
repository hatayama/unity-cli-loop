using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Enum read by the --track tests.
    /// </summary>
    internal enum RecordingTrackFixtureMode
    {
        Idle,
        Chase
    }

    /// <summary>
    /// Interface-typed field target for the --track tests.
    /// </summary>
    internal interface IRecordingTrackFixtureShape
    {
    }

    /// <summary>
    /// Plain nested data reached through a field chain in the --track tests.
    /// </summary>
    internal sealed class RecordingTrackFixtureStats
    {
        public int Level = 3;

        public RecordingTrackFixtureStats Next;
    }

    /// <summary>
    /// Base component whose private field must be found by walking base types.
    /// </summary>
    internal class RecordingTrackFixtureBase : MonoBehaviour
    {
#pragma warning disable CS0414
        private int _baseHp = 5;
#pragma warning restore CS0414

        public int BaseProperty => 7;
    }

    /// <summary>
    /// Component with every kind of member the --track resolver has to accept or reject.
    /// </summary>
    internal sealed class RecordingTrackFixture : RecordingTrackFixtureBase
    {
        public static int StaticValue = 1;

        public float Speed = 1.5f;

        public long BigNumber;

        public double Ratio;

        public bool Grounded;

        public string Title = "ready";

        public RecordingTrackFixtureMode Mode = RecordingTrackFixtureMode.Chase;

        public Vector3 Offset = new Vector3(1f, 2f, 3f);

        public RecordingTrackFixtureStats Stats = new RecordingTrackFixtureStats();

        public object Boxed = 1;

        public IRecordingTrackFixtureShape Shape;

        public decimal Money;

        public char Letter = 'a';

        public int UserProperty => 1;

        public int this[int index] => index;

        public void Jump()
        {
        }
    }

    /// <summary>
    /// Component hiding a base field with a property of the same name, which must not fall back to the base field.
    /// </summary>
    internal sealed class RecordingTrackHidingFixture : RecordingTrackFixtureBase
    {
        public int _baseHp => 9;
    }

    /// <summary>
    /// Generic component; generic types are not accepted as --track targets.
    /// </summary>
    internal class RecordingTrackGenericFixture<T> : MonoBehaviour
    {
        public int Value;
    }

    /// <summary>
    /// Closed generic component used to check that generic targets are rejected.
    /// </summary>
    internal sealed class RecordingTrackClosedGenericFixture : RecordingTrackGenericFixture<int>
    {
    }

    /// <summary>
    /// Component holding a nested component type reachable only by its reflection name.
    /// </summary>
    internal sealed class RecordingTrackOuterFixture : MonoBehaviour
    {
        /// <summary>
        /// Nested component type for the reflection-name test.
        /// </summary>
        internal sealed class Inner : MonoBehaviour
        {
            public int Depth = 4;
        }
    }
}

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.TrackDuplicateA
{
    /// <summary>
    /// First of two components sharing a simple name.
    /// </summary>
    internal sealed class RecordingTrackDuplicate : MonoBehaviour
    {
        public int Value;
    }
}

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.TrackDuplicateB
{
    /// <summary>
    /// Second of two components sharing a simple name.
    /// </summary>
    internal sealed class RecordingTrackDuplicate : MonoBehaviour
    {
        public int Value;
    }
}
