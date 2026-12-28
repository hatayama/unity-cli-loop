using System;

namespace io.github.hatayama.UnityCliLoop.ToolContracts
{
    /// <summary>
    /// Makes a tool of a class that implements IUnityCliLoopTool, or of one static method.
    /// The class name is historical and remains part of the public extension API.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
    public class UnityCliLoopToolAttribute : Attribute
    {
        /// <summary>
        /// Gets the tool name of a method when it should differ from the method's own name in kebab-case.
        /// A class names itself with its ToolName property, so it has no use for this.
        /// </summary>
        public string Name { get; set; }

        /// <summary>
        /// Gets whether this tool should only be displayed in development mode
        /// </summary>
        public bool DisplayDevelopmentOnly { get; set; } = false;

        /// <summary>
        /// Gets the specific security setting required to execute this command
        /// </summary>
        public UnityCliLoopSecuritySetting RequiredSecuritySetting { get; set; } = UnityCliLoopSecuritySetting.None;

        /// <summary>
        /// Public parameterless constructor required for attribute usage.
        /// </summary>
        public UnityCliLoopToolAttribute()
        {
        }
    }
}
