using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Pins how get-hierarchy chooses between returning the hierarchy inline and saving it to a file,
    /// and which node keys are left out. Each test builds the use case with an explicit byte limit so
    /// the result does not depend on how large the open scenes are.
    /// </summary>
    public sealed class GetHierarchyUseCaseInlineTests
    {
        private const string UntaggedObjectName = "GetHierarchyInlineTests_Untagged";
        private const string TaggedObjectName = "GetHierarchyInlineTests_Tagged";
        private const int UiLayer = 5;

        private GameObject _untaggedObject;
        private GameObject _taggedObject;
        private string _exportedFilePath;

        [SetUp]
        public void SetUp()
        {
            _untaggedObject = new GameObject(UntaggedObjectName);
            _taggedObject = new GameObject(TaggedObjectName);
            _taggedObject.tag = "MainCamera";
            _taggedObject.layer = UiLayer;
            _exportedFilePath = string.Empty;
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(_untaggedObject);
            UnityEngine.Object.DestroyImmediate(_taggedObject);
            DeleteExportedFile(_exportedFilePath);
        }

        /// <summary>
        /// What: a hierarchy within the limit comes back inline without file keys and without any null value.
        /// </summary>
        [Test]
        public async Task SmallHierarchy_IsReturnedInlineWithoutNullKeys()
        {
            GetHierarchyResponse response = await Execute(int.MaxValue, "false");
            JObject parsed = Serialize(response);

            Assert.That(parsed.ContainsKey("Context"), Is.True);
            Assert.That(parsed.ContainsKey("Hierarchy"), Is.True);
            Assert.That(parsed.ContainsKey("HierarchyFilePath"), Is.False);
            Assert.That(parsed.ContainsKey("Message"), Is.False);
            Assert.That(CountNullTokens(parsed), Is.EqualTo(0));
        }

        /// <summary>
        /// What: with the components lookup table, an inline node carries componentsIdx instead of components and no null value.
        /// </summary>
        [Test]
        public async Task SmallHierarchyWithComponentsLut_IsReturnedInlineWithoutNullKeys()
        {
            GetHierarchyResponse response = await Execute(int.MaxValue, "true");
            JObject parsed = Serialize(response);
            JObject node = FindNode(parsed, UntaggedObjectName);

            Assert.That(parsed.ContainsKey("Hierarchy"), Is.True);
            Assert.That(node.ContainsKey("components"), Is.False);
            Assert.That(node.ContainsKey("componentsIdx"), Is.True);
            Assert.That(CountNullTokens(parsed), Is.EqualTo(0));
        }

        /// <summary>
        /// What: a hierarchy over the limit is saved to a file that exists, and the response carries only the file keys.
        /// </summary>
        [Test]
        public async Task LargeHierarchy_IsSavedToFile()
        {
            GetHierarchyResponse response = await Execute(1, "false");
            JObject parsed = Serialize(response);

            Assert.That(parsed.ContainsKey("HierarchyFilePath"), Is.True);
            Assert.That(parsed.ContainsKey("Message"), Is.True);
            Assert.That(parsed.ContainsKey("Context"), Is.False);
            Assert.That(parsed.ContainsKey("Hierarchy"), Is.False);
            Assert.That(File.Exists(ToAbsolutePath(response.HierarchyFilePath)), Is.True);
        }

        /// <summary>
        /// What: a hierarchy exactly at the limit is still returned inline.
        /// </summary>
        [Test]
        public async Task HierarchyExactlyAtLimit_IsReturnedInline()
        {
            int inlineBytes = await MeasureInlineBytes();

            GetHierarchyResponse response = await Execute(inlineBytes, "false");

            Assert.That(response.Hierarchy, Is.Not.Null);
            Assert.That(response.HierarchyFilePath, Is.Empty);
        }

        /// <summary>
        /// What: a hierarchy one byte over the limit is saved to a file.
        /// </summary>
        [Test]
        public async Task HierarchyOneByteOverLimit_IsSavedToFile()
        {
            int inlineBytes = await MeasureInlineBytes();

            GetHierarchyResponse response = await Execute(inlineBytes - 1, "false");

            Assert.That(response.Hierarchy, Is.Null);
            Assert.That(response.HierarchyFilePath, Is.Not.Empty);
        }

        /// <summary>
        /// What: the use case refuses a limit below one byte.
        /// </summary>
        [TestCase(0)]
        [TestCase(-1)]
        public void Constructor_RejectsNonPositiveInlineByteLimit(int inlineByteLimit)
        {
            Assert.Throws<ArgumentOutOfRangeException>(
                () => new GetHierarchyUseCase(new HierarchyService(), new HierarchySerializer(), inlineByteLimit));
        }

        /// <summary>
        /// What: Untagged and layer 0 are left out of a node, while a set tag and layer are kept with their values.
        /// </summary>
        [Test]
        public async Task DefaultTagAndLayer_AreLeftOutOfTheNode()
        {
            GetHierarchyResponse response = await Execute(int.MaxValue, "false");
            JObject parsed = Serialize(response);
            JObject untagged = FindNode(parsed, UntaggedObjectName);
            JObject tagged = FindNode(parsed, TaggedObjectName);

            Assert.That(untagged.ContainsKey("tag"), Is.False);
            Assert.That(untagged.ContainsKey("layer"), Is.False);
            Assert.That(tagged.Value<string>("tag"), Is.EqualTo("MainCamera"));
            Assert.That(tagged.Value<int>("layer"), Is.EqualTo(UiLayer));
        }

        /// <summary>
        /// What: a node counts the scripts Unity cannot find, because its components cannot list them, with and without the
        /// lookup table, and a node without such a script does not mention the count.
        /// </summary>
        [TestCase("false")]
        [TestCase("true")]
        public async Task ScriptsUnityCannotFind_AreCountedOnTheirNode(string useComponentsLut)
        {
            FindGameObjectsUseCaseSearchTests.AddScriptUnityCannotFind(_taggedObject);
            FindGameObjectsUseCaseSearchTests.AddScriptUnityCannotFind(_taggedObject);

            JObject parsed = Serialize(await Execute(int.MaxValue, useComponentsLut));

            Assert.That(FindNode(parsed, TaggedObjectName).Value<int?>("missingScriptCount"), Is.EqualTo(2));
            Assert.That(FindNode(parsed, UntaggedObjectName).ContainsKey("missingScriptCount"), Is.False);
        }

        /// <summary>
        /// What: without component information, a node does not mention its scripts either.
        /// </summary>
        [Test]
        public async Task ScriptsUnityCannotFind_AreNotCountedWithoutComponents()
        {
            FindGameObjectsUseCaseSearchTests.AddScriptUnityCannotFind(_taggedObject);
            GetHierarchyUseCase useCase = new(new HierarchyService(), new HierarchySerializer(), int.MaxValue);

            GetHierarchyResponse response = await useCase.ExecuteAsync(
                new GetHierarchySchema { IncludeComponents = false }, CancellationToken.None);

            Assert.That(FindNode(Serialize(response), TaggedObjectName).ContainsKey("missingScriptCount"), Is.False);
        }

        private async Task<GetHierarchyResponse> Execute(int inlineByteLimit, string useComponentsLut)
        {
            GetHierarchyUseCase useCase = new(new HierarchyService(), new HierarchySerializer(), inlineByteLimit);
            GetHierarchySchema parameters = new()
            {
                UseComponentsLut = useComponentsLut,
                IncludePaths = false
            };

            GetHierarchyResponse response = await useCase.ExecuteAsync(parameters, CancellationToken.None);
            if (!string.IsNullOrEmpty(response.HierarchyFilePath))
            {
                _exportedFilePath = response.HierarchyFilePath;
            }

            return response;
        }

        // Runs once with no limit and counts the inline part the same way the use case does, so
        // the boundary tests use the exact size of the hierarchy that is open during this test.
        private async Task<int> MeasureInlineBytes()
        {
            GetHierarchyResponse response = await Execute(int.MaxValue, "false");
            string inlineJson = JsonConvert.SerializeObject(
                new { Context = response.Context, Hierarchy = response.Hierarchy },
                UnityCliLoopJsonResponseSerializerSettings.Settings);
            return Encoding.UTF8.GetByteCount(inlineJson);
        }

        private static JObject Serialize(GetHierarchyResponse response)
        {
            string json = JsonConvert.SerializeObject(response, UnityCliLoopJsonResponseSerializerSettings.Settings);
            return JObject.Parse(json);
        }

        private static JObject FindNode(JObject parsed, string name)
        {
            JObject node = parsed
                .Descendants()
                .OfType<JObject>()
                .FirstOrDefault(candidate => candidate.Value<string>("name") == name);
            Assert.That(node, Is.Not.Null, $"No hierarchy node named {name}.");
            return node;
        }

        private static int CountNullTokens(JContainer root)
        {
            return root.Descendants().Count(token => token.Type == JTokenType.Null);
        }

        private static string ToAbsolutePath(string relativePath)
        {
            return Path.Combine(UnityCliLoopPathResolver.GetProjectRoot(), relativePath);
        }

        private static void DeleteExportedFile(string relativePath)
        {
            if (string.IsNullOrEmpty(relativePath))
            {
                return;
            }

            string absolutePath = ToAbsolutePath(relativePath);
            if (File.Exists(absolutePath))
            {
                File.Delete(absolutePath);
            }
        }
    }
}
