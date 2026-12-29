using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// A ScriptableObject that only the Editor compiles, in a script of its own, so an asset can hold one.
    /// </summary>
    internal sealed class ScriptAssembliesAssetFixture : ScriptAssembliesAssetFixtureBase<int>
    {
    }

    /// <summary>
    /// A generic base, which the singletons of the Editor have as well.
    /// </summary>
    internal abstract class ScriptAssembliesAssetFixtureBase<T> : ScriptableObject
    {
    }
}
