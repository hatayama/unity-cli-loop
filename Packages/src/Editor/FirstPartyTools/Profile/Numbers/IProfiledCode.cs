namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// What the names the Profiler writes leave out about the code behind them.
    /// </summary>
    internal interface IProfiledCode
    {
        /// <summary>
        /// Whether the assembly is compiled from scripts of this project, so its source can be read and changed.
        /// </summary>
        bool IsProjectAssembly(string assemblyName);

        /// <summary>
        /// Returns the type as C# writes it, with the namespace, the outer types and the type parameters. A type the
        /// compiler generated for a method gives the type that method belongs to. Null when no loaded type or more than
        /// one fits: the Profiler leaves out the outer types of a nested type, so the name alone can be ambiguous.
        /// </summary>
        string FindTypeName(string assemblyName, string namespaceName, string typeName, string methodName);
    }
}
