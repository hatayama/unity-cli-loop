using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

using Newtonsoft.Json.Linq;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.Domain;
using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.ToolContracts;
using DescriptionAttribute = System.ComponentModel.DescriptionAttribute;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies that the rules a tool's author sets with attributes are read where the author wrote them: on the tool
    /// class, or on the member the tool stands for.
    /// </summary>
    public sealed class ToolDeclarationTests
    {
        private const string ToolName = "declared-tool";

        /// <summary>
        /// Verifies a security setting on the member blocks the tool: its class has none and would let it through.
        /// </summary>
        [Test]
        public void IsToolAllowed_WhenTheMemberRequiresABlockedSetting_ReturnsFalse()
        {
            UnityCliLoopToolRegistry registry = CreateRegistry(new MemberTool(MethodOf(nameof(Restricted))));

            Assert.That(UnityCliLoopSecurityChecker.IsToolAllowed(registry, ToolName), Is.False);
        }

        /// <summary>
        /// Verifies a member without a security setting is as free to run as a class without one.
        /// </summary>
        [Test]
        public void IsToolAllowed_WhenTheMemberRequiresNothing_ReturnsTrue()
        {
            UnityCliLoopToolRegistry registry = CreateRegistry(new MemberTool(MethodOf(nameof(Plain))));

            Assert.That(UnityCliLoopSecurityChecker.IsToolAllowed(registry, ToolName), Is.True);
        }

        /// <summary>
        /// Verifies a development-only member is marked in both catalogs, so neither the CLI nor the settings window
        /// shows it to others.
        /// </summary>
        [Test]
        public void Catalogs_WhenTheMemberIsDevelopmentOnly_MarkTheTool()
        {
            UnityCliLoopToolRegistry registry = CreateRegistry(new MemberTool(MethodOf(nameof(Restricted))));

            Assert.That(registry.GetRegisteredToolsIncludingInternal().Single().DisplayDevelopmentOnly, Is.True);
            Assert.That(ReadSettingsItem(registry).DisplayDevelopmentOnly, Is.True);
        }

        /// <summary>
        /// Verifies the settings window groups a tool by the assembly its author wrote it in, not by the assembly of
        /// the class that stands for it.
        /// </summary>
        [Test]
        public void SettingsCatalog_GroupsTheToolByTheAssemblyOfTheMember()
        {
            MethodInfo bundledMethod = typeof(ClearConsoleTool).GetMethods().First();

            ToolSettingsCatalogItem own = ReadSettingsItem(CreateRegistry(new MemberTool(MethodOf(nameof(Plain)))));
            ToolSettingsCatalogItem bundled = ReadSettingsItem(CreateRegistry(new MemberTool(bundledMethod)));

            Assert.That(own.IsThirdParty, Is.True);
            Assert.That(bundled.IsThirdParty, Is.False);
        }

        /// <summary>
        /// Verifies the catalog the CLI reads carries the description from the member or the class, and has no such
        /// field when there is none.
        /// </summary>
        [Test]
        public void ToolInfo_CarriesTheDescriptionOnlyWhenThereIsOne()
        {
            Assert.That((string)ReadCatalogEntry(new MemberTool(MethodOf(nameof(Restricted))))["description"],
                Is.EqualTo("Does something."));
            Assert.That((string)ReadCatalogEntry(new DescribedTool())["description"], Is.EqualTo("Described class."));
            Assert.That(ReadCatalogEntry(new MemberTool(MethodOf(nameof(Plain)))).ContainsKey("description"), Is.False);
        }

        // Development-only and blocked, because the attribute also makes a live tool of it in the development project.
        [UnityCliLoopTool(
            Name = "tool-declaration-test",
            DisplayDevelopmentOnly = true,
            RequiredSecuritySetting = (UnityCliLoopSecuritySetting)999)]
        [Description("Does something.")]
        private static void Restricted()
        {
        }

        private static void Plain()
        {
        }

        private static MethodInfo MethodOf(string name)
        {
            return typeof(ToolDeclarationTests).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static);
        }

        private static UnityCliLoopToolRegistry CreateRegistry(IUnityCliLoopTool tool)
        {
            return new UnityCliLoopToolRegistry(
                new AlwaysEnabledToolSettingsPort(),
                internalToolNameProvider: null,
                toolDiscovery: () => new[] { tool });
        }

        private static ToolSettingsCatalogItem ReadSettingsItem(UnityCliLoopToolRegistry registry)
        {
            return registry.GetToolSettingsCatalog().Single();
        }

        private static JObject ReadCatalogEntry(IUnityCliLoopTool tool)
        {
            return JObject.FromObject(CreateRegistry(tool).GetRegisteredToolsIncludingInternal().Single());
        }

        private sealed class MemberTool : IUnityCliLoopTool, IToolDeclaredByMember
        {
            public MemberTool(MemberInfo declaration)
            {
                Declaration = declaration;
            }

            public MemberInfo Declaration { get; }
            public string ToolName => ToolDeclarationTests.ToolName;
            public ToolParameterSchema ParameterSchema { get; } = new();

            public Task<UnityCliLoopToolResponse> ExecuteAsync(JToken paramsToken, CancellationToken ct)
            {
                return Task.FromResult<UnityCliLoopToolResponse>(null);
            }
        }

        [Description("Described class.")]
        private sealed class DescribedTool : IUnityCliLoopTool
        {
            public string ToolName => ToolDeclarationTests.ToolName;
            public ToolParameterSchema ParameterSchema { get; } = new();

            public Task<UnityCliLoopToolResponse> ExecuteAsync(JToken paramsToken, CancellationToken ct)
            {
                return Task.FromResult<UnityCliLoopToolResponse>(null);
            }
        }
    }
}
