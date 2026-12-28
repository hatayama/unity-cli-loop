using System.Reflection;

namespace io.github.hatayama.UnityCliLoop.Domain
{
    /// <summary>
    /// Implemented by a tool that stands for a member of another class, such as a static method. The rules its author
    /// set with attributes are on that member, not on the tool's own class.
    /// </summary>
    public interface IToolDeclaredByMember
    {
        /// <summary>
        /// The member that carries the UnityCliLoopTool attribute.
        /// </summary>
        MemberInfo Declaration { get; }
    }
}
