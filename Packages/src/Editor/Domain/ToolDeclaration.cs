using System.ComponentModel;
using System.Reflection;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Domain
{
    /// <summary>
    /// What a tool's author declared about it in code. Every rule that depends on it reads it here, so that a tool
    /// made of a member cannot escape the rules of a tool class.
    /// </summary>
    internal sealed class ToolDeclaration
    {
        private readonly MemberInfo _member;
        private readonly UnityCliLoopToolAttribute _attribute;

        private ToolDeclaration(MemberInfo member)
        {
            _member = member;
            _attribute = member.GetCustomAttribute<UnityCliLoopToolAttribute>();
        }

        internal static ToolDeclaration Of(IUnityCliLoopTool tool)
        {
            return new ToolDeclaration(tool is IToolDeclaredByMember declared ? declared.Declaration : tool.GetType());
        }

        internal bool IsDevelopmentOnly => _attribute?.DisplayDevelopmentOnly ?? false;

        internal UnityCliLoopSecuritySetting RequiredSecuritySetting =>
            _attribute?.RequiredSecuritySetting ?? UnityCliLoopSecuritySetting.None;

        internal bool IsThirdParty => ToolAssemblyClassifier.IsThirdPartyAssembly(_member.Module.Assembly.GetName().Name);

        /// <summary>
        /// The text of the Description attribute, or null without one.
        /// </summary>
        internal string Description => _member.GetCustomAttribute<DescriptionAttribute>()?.Description;
    }
}
