using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies that get-hierarchy and find-game-objects read the objects inside a prefab asset from its current
    /// file, refuse what an asset cannot answer, and leave the scene, the selection, and Prefab Mode alone.
    /// </summary>
    public sealed class PrefabAssetReadingTests
    {
        private const string FolderName = "PrefabAssetReadingTestsTemp";
        private const string Folder = "Assets/" + FolderName;
        private const string PanelPath = Folder + "/ReadPanel.prefab";
        private const string BadgePath = Folder + "/ReadBadge.prefab";
        private const string VariantPath = Folder + "/ReadBadgeVariant.prefab";
        private const string NotAPrefabPath = Folder + "/Notes.txt";
        private const string BrokenPrefabPath = Folder + "/Damaged.prefab";
        private const string ModelPath = Folder + "/Shape.obj";
        private const int UiLayer = 5;

        [SetUp]
        public void SetUp()
        {
            AssetDatabase.CreateFolder("Assets", FolderName);
            CreateBadge();
            CreatePanel();
        }

        [TearDown]
        public void TearDown()
        {
            PrefabStage stage = PrefabStageUtility.GetCurrentPrefabStage();
            if (stage != null)
            {
                // Leaving a dirty stage would ask whether to save it.
                stage.ClearDirtiness();
                StageUtility.GoToMainStage();
            }

            AssetDatabase.DeleteAsset(Folder);
        }

        /// <summary>
        /// Verifies the tree of a prefab asset holds inactive and nested objects, and the context names the asset.
        /// </summary>
        [Test]
        public void GetHierarchy_OfAPrefabAsset_ReturnsItsTreeAndNamesTheAsset()
        {
            GetHierarchyResponse response = GetHierarchy(new GetHierarchySchema { PrefabPath = PanelPath, IncludePaths = true });

            Assert.That(response.Context.sceneType, Is.EqualTo("prefabAsset"));
            Assert.That(response.Context.sceneName, Is.EqualTo(PanelPath));
            Assert.That(response.Hierarchy.Single().sceneName, Is.EqualTo(PanelPath));
            Assert.That(GetPaths(response), Is.EqualTo(new[]
            {
                "ReadPanel",
                "ReadPanel/On",
                "ReadPanel/Off",
                "ReadPanel/Off/UnderOff",
                "ReadPanel/ReadBadge",
                "ReadPanel/ReadBadge/BadgeLabel"
            }));
        }

        /// <summary>
        /// Verifies leaving out inactive objects follows the active switches of the object and its parents, for the
        /// whole tree and for a root path below an inactive object.
        /// </summary>
        [TestCase(null, new[] { "ReadPanel", "ReadPanel/On", "ReadPanel/ReadBadge", "ReadPanel/ReadBadge/BadgeLabel" })]
        [TestCase("ReadPanel/On", new[] { "On" })]
        [TestCase("ReadPanel/Off/UnderOff", new string[0])]
        public void GetHierarchy_WithoutInactiveObjects_KeepsTheObjectsThatWouldBeActive(string rootPath, string[] expectedPaths)
        {
            GetHierarchyResponse response = GetHierarchy(new GetHierarchySchema
            {
                PrefabPath = PanelPath,
                RootPath = rootPath,
                IncludeInactive = false,
                IncludePaths = true
            });

            Assert.That(GetPaths(response), Is.EqualTo(expectedPaths));
        }

        /// <summary>
        /// Verifies an empty tree says that the requested object is inactive, for a root path and for the root of the asset.
        /// </summary>
        [TestCase("ReadPanel/Off/UnderOff", "--root-path 'ReadPanel/Off/UnderOff' is inactive")]
        [TestCase(null, "The root of '" + PanelPath + "' is inactive")]
        public void GetHierarchy_WithoutInactiveObjects_SaysThatTheRequestedObjectIsInactive(string rootPath, string expectedText)
        {
            GameObject contents = PrefabUtility.LoadPrefabContents(PanelPath);
            contents.SetActive(false);
            PrefabUtility.SaveAsPrefabAsset(contents, PanelPath);
            PrefabUtility.UnloadPrefabContents(contents);

            GetHierarchyResponse response = GetHierarchy(new GetHierarchySchema
            {
                PrefabPath = PanelPath,
                RootPath = rootPath,
                IncludeInactive = false
            });

            Assert.That(response.Hierarchy, Is.Empty);
            Assert.That(response.Message, Does.StartWith(expectedText));
        }

        /// <summary>
        /// Verifies a root path that is not in the asset is refused with a search that looks in the same asset.
        /// </summary>
        [Test]
        public void GetHierarchy_WithARootPathThatIsNotInTheAsset_PointsAtASearchInTheAsset()
        {
            string message = RefuseHierarchy(new GetHierarchySchema { PrefabPath = PanelPath, RootPath = "ReadPanel/on" });

            Assert.That(message, Does.Contain("--root-path 'ReadPanel/on'"));
            Assert.That(
                message,
                Does.Contain($"find-game-objects --prefab-path '{PanelPath}' --search-mode regex --name-pattern '(?i)on'"));
        }

        /// <summary>
        /// Verifies the selection cannot be combined with a prefab asset.
        /// </summary>
        [Test]
        public void GetHierarchy_WithUseSelection_IsRefused()
        {
            string message = RefuseHierarchy(new GetHierarchySchema { PrefabPath = PanelPath, UseSelection = true });

            Assert.That(message, Does.Contain("--use-selection"));
            Assert.That(message, Does.Contain("--prefab-path"));
        }

        /// <summary>
        /// Verifies a search in a prefab asset names the asset, reports an object as active when its switches say so,
        /// and returns its components with their values.
        /// </summary>
        [Test]
        public void FindGameObjects_InAPrefabAsset_ReturnsActiveObjectsWithComponents()
        {
            FindGameObjectsResponse response = Find(new FindGameObjectsSchema
            {
                PrefabPath = PanelPath,
                RequiredComponents = new[] { "BoxCollider" }
            });

            FindGameObjectResult found = response.Results.Single();
            Assert.That(response.PrefabPath, Is.EqualTo(PanelPath));
            Assert.That(found.Path, Is.EqualTo("ReadPanel/On"));
            Assert.That(found.ActiveInHierarchy, Is.True);
            ComponentInfo collider = found.Components.Single(component => component.Type == "BoxCollider");
            Assert.That(collider.Properties.Single(property => property.Name == "Is Trigger").Value, Is.EqualTo(true));
        }

        /// <summary>
        /// Verifies every search mode and filter finds the same object inside the asset.
        /// </summary>
        [Test]
        public void FindGameObjects_InAPrefabAsset_AppliesEveryModeAndFilter()
        {
            FindGameObjectsSchema[] searches =
            {
                new() { NamePattern = "On" },
                new() { NamePattern = "ReadPanel/On", SearchMode = SearchMode.path },
                new() { NamePattern = "^On$", SearchMode = SearchMode.regex },
                new() { NamePattern = "On", SearchMode = SearchMode.contains },
                new() { Tag = "MainCamera" },
                new() { Layer = UiLayer }
            };

            foreach (FindGameObjectsSchema search in searches)
            {
                search.PrefabPath = PanelPath;
                Assert.That(Find(search).Results.Select(result => result.Path), Is.EqualTo(new[] { "ReadPanel/On" }));
            }
        }

        /// <summary>
        /// Verifies an object under an inactive parent is only returned with inactive objects included, and is
        /// reported as switched on but not active. Without them the answer says that it is left out.
        /// </summary>
        [Test]
        public void FindGameObjects_UnderAnInactiveParent_NeedsIncludeInactive()
        {
            FindGameObjectsSchema search = new() { PrefabPath = PanelPath, NamePattern = "UnderOff" };

            FindGameObjectsResponse activeOnly = Find(search);
            Assert.That(activeOnly.Results, Is.Empty);
            Assert.That(activeOnly.Message, Does.Contain("1 of 1 matching GameObjects"));

            search.IncludeInactive = true;
            FindGameObjectResult found = Find(search).Results.Single();
            Assert.That(found.ActiveSelf, Is.True);
            Assert.That(found.ActiveInHierarchy, Is.False);
        }

        /// <summary>
        /// Verifies the search for the current selection cannot be combined with a prefab asset.
        /// </summary>
        [Test]
        public void FindGameObjects_WithSelectedMode_IsRefused()
        {
            FindGameObjectsResponse response = Find(new FindGameObjectsSchema { PrefabPath = PanelPath, SearchMode = SearchMode.selected });

            Assert.That(response.Success, Is.False);
            Assert.That(response.ErrorMessage, Does.Contain("--search-mode selected"));
            Assert.That(response.ErrorMessage, Does.Contain("--prefab-path"));
        }

        /// <summary>
        /// Verifies a path that is not the exact path of a prefab or model asset is refused with the reason, and with
        /// the right path when only the letters or the folder are wrong.
        /// </summary>
        [TestCase(Folder + "/ReadPanle.prefab", PanelPath)]
        [TestCase("Assets/ReadPanel.prefab", PanelPath)]
        [TestCase(Folder + "/readpanel.prefab", PanelPath)]
        [TestCase(Folder + "/NothingIsNamedLikeThis.prefab", "does not exist")]
        [TestCase(Folder, "is a folder")]
        [TestCase(NotAPrefabPath, "is not a prefab or model asset")]
        [TestCase(BrokenPrefabPath, "could not import")]
        [TestCase("ProjectSettings/TagManager.asset", "Assets/ or Packages/")]
        [TestCase("Assets/../" + PanelPath, "Assets/ or Packages/")]
        public void BothCommands_WithAPathThatIsNoPrefab_AreRefusedWithTheReason(string prefabPath, string expectedText)
        {
            File.WriteAllText(NotAPrefabPath, "notes");
            AssetDatabase.ImportAsset(NotAPrefabPath);
            File.WriteAllText(BrokenPrefabPath, "%YAML 1.1\n");

            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
            string hierarchyMessage = RefuseHierarchy(new GetHierarchySchema { PrefabPath = prefabPath });
            FindGameObjectsResponse found = Find(new FindGameObjectsSchema { PrefabPath = prefabPath, NamePattern = "On" });

            Assert.That(hierarchyMessage, Does.StartWith($"--prefab-path '{prefabPath}'"));
            Assert.That(hierarchyMessage, Does.Contain(expectedText));
            Assert.That(found.Success, Is.False);
            Assert.That(found.ErrorMessage, Is.EqualTo(hierarchyMessage));
        }

        /// <summary>
        /// Verifies a model asset is read like a prefab asset.
        /// </summary>
        [Test]
        public void FindGameObjects_InAModelAsset_ReturnsItsObjects()
        {
            File.WriteAllText(ModelPath, "v 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3\n");
            AssetDatabase.ImportAsset(ModelPath);

            FindGameObjectsResponse response = Find(new FindGameObjectsSchema
            {
                PrefabPath = ModelPath,
                RequiredComponents = new[] { "MeshFilter" }
            });

            Assert.That(response.Results.Single().Path, Does.StartWith("Shape"));
        }

        /// <summary>
        /// Verifies a file Unity has not imported since it was changed or created is read with its current content,
        /// also when the change is in a nested prefab or in the base of a variant.
        /// </summary>
        [TestCase(BadgePath, BadgePath, "ReadBadge/ChangedLabel")]
        [TestCase(BadgePath, PanelPath, "ReadPanel/ReadBadge/ChangedLabel")]
        [TestCase(BadgePath, VariantPath, "ReadBadgeVariant/ChangedLabel")]
        public void GetHierarchy_AfterAFileChangedOnDisk_ReadsTheCurrentContent(string changedPath, string readPath, string expectedPath)
        {
            RenameOnDisk(changedPath, "BadgeLabel", "ChangedLabel");

            GetHierarchyResponse response = GetHierarchy(new GetHierarchySchema { PrefabPath = readPath, IncludePaths = true });

            Assert.That(GetPaths(response), Does.Contain(expectedPath));
        }

        /// <summary>
        /// Verifies a prefab file Unity has never imported can be read.
        /// </summary>
        [Test]
        public void GetHierarchy_OfAFileUnityHasNotImported_ReadsIt()
        {
            string newPath = Folder + "/BrandNew.prefab";
            File.Copy(BadgePath, newPath);

            GetHierarchyResponse response = GetHierarchy(new GetHierarchySchema { PrefabPath = newPath, IncludePaths = true });

            Assert.That(GetPaths(response), Is.EqualTo(new[] { "BrandNew", "BrandNew/BadgeLabel" }));
        }

        /// <summary>
        /// Verifies a new file that is no prefab is refused without importing it.
        /// </summary>
        [Test]
        public void GetHierarchy_OfANewFileThatIsNoPrefab_IsRefusedAndNotImported()
        {
            File.WriteAllText(NotAPrefabPath, "notes");

            string message = RefuseHierarchy(new GetHierarchySchema { PrefabPath = NotAPrefabPath });

            Assert.That(message, Does.Contain("is not an asset Unity has imported"));
            Assert.That(message, Does.Contain("uloop compile"));
            Assert.That(AssetDatabase.AssetPathToGUID(NotAPrefabPath, AssetPathToGUIDOptions.OnlyExistingAssets), Is.Empty);
        }

        /// <summary>
        /// Verifies a new prefab file is refused with its right path when the letter case of its name or of a folder
        /// differs, so that Unity never registers it under a wrong path.
        /// </summary>
        [TestCase(Folder + "/Sub/brandnew.prefab")]
        [TestCase(Folder + "/sub/BrandNew.prefab")]
        public void GetHierarchy_OfANewFileInOtherLetterCase_IsRefusedWithTheRightPath(string wrongPath)
        {
            string newPath = Folder + "/Sub/BrandNew.prefab";
            Directory.CreateDirectory(Path.GetDirectoryName(newPath));
            File.Copy(BadgePath, newPath);
            if (!File.Exists(wrongPath))
            {
                Assert.Ignore("Only a case-insensitive file system finds a file under another letter case.");
            }

            string message = RefuseHierarchy(new GetHierarchySchema { PrefabPath = wrongPath });

            Assert.That(message, Does.Contain($"Pass '{newPath}'"));
            Assert.That(AssetDatabase.AssetPathToGUID(newPath, AssetPathToGUIDOptions.OnlyExistingAssets), Is.Empty);
        }

        /// <summary>
        /// Verifies a new variant whose base is new as well is not called damaged, but asks to import the base.
        /// </summary>
        [Test]
        public void GetHierarchy_OfANewVariantWhoseBaseIsNotImported_SaysToImportTheBase()
        {
            // Unity logs an error for the incomplete import.
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
            CopyAsNewFiles("ReadBadge", "ReadBadgeVariant");

            string message = RefuseHierarchy(new GetHierarchySchema { PrefabPath = Folder + "/NewReadBadgeVariant.prefab" });

            Assert.That(message, Does.Contain("could not load its base prefab"));
            Assert.That(message, Does.Contain("uloop compile"));
            Assert.That(message, Does.Not.Contain("Repair"));
        }

        /// <summary>
        /// Verifies both commands say which nested prefab Unity could not load and how to import it, because its
        /// content is missing in the answer.
        /// </summary>
        [Test]
        public void BothCommands_OnANewPrefabWhoseNestedPrefabIsNotImported_SayWhatIsMissing()
        {
            // Unity logs an error for the incomplete import.
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
            CopyAsNewFiles("ReadBadge", "ReadPanel");
            string newPanelPath = Folder + "/NewReadPanel.prefab";

            GetHierarchyResponse hierarchy = GetHierarchy(new GetHierarchySchema { PrefabPath = newPanelPath });
            FindGameObjectsResponse found = Find(new FindGameObjectsSchema { PrefabPath = newPanelPath, NamePattern = "BadgeLabel" });

            foreach (string message in new[] { hierarchy.Message, found.Message })
            {
                Assert.That(message, Does.Contain("'NewReadPanel/ReadBadge (Missing Prefab"));
                Assert.That(message, Does.Contain("uloop compile"));
            }
        }

        /// <summary>
        /// Verifies a prefab with all its nested prefabs carries no message.
        /// </summary>
        [Test]
        public void GetHierarchy_OfACompletePrefab_HasNoMessage()
        {
            Assert.That(GetHierarchy(new GetHierarchySchema { PrefabPath = PanelPath }).Message, Is.Null.Or.Empty);
        }

        /// <summary>
        /// Verifies the content of a nested or base prefab whose file is gone is not answered as current: the
        /// refusal names the missing file and the prefab that needs it.
        /// </summary>
        [TestCase(PanelPath)]
        [TestCase(VariantPath)]
        public void GetHierarchy_AfterASourcePrefabWasDeletedOnDisk_NamesTheMissingFile(string readPath)
        {
            File.Delete(BadgePath);

            string message = RefuseHierarchy(new GetHierarchySchema { PrefabPath = readPath });

            Assert.That(message, Does.Contain($"'{BadgePath}' no longer exists"));
            Assert.That(message, Does.Contain($"'{readPath}'"));
            Assert.That(message, Does.Contain("uloop compile"));
        }

        /// <summary>
        /// Verifies a prefab that Unity could not load completely because its nested or base prefab was damaged is
        /// read again once that file is repaired on disk.
        /// </summary>
        [TestCase(PanelPath, "ReadPanel/ReadBadge/BadgeLabel")]
        [TestCase(VariantPath, "ReadBadgeVariant/BadgeLabel")]
        public void GetHierarchy_AfterADamagedSourcePrefabWasRepaired_ReadsItsContent(string readPath, string expectedPath)
        {
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
            string content = File.ReadAllText(BadgePath);
            File.WriteAllText(BadgePath, "%YAML 1.1\n");
            AssetDatabase.ImportAsset(BadgePath);
            File.WriteAllText(BadgePath, content);

            GetHierarchyResponse response = GetHierarchy(new GetHierarchySchema { PrefabPath = readPath, IncludePaths = true });

            Assert.That(GetPaths(response), Does.Contain(expectedPath));
        }

        /// <summary>
        /// Verifies a prefab asset selected in the Project window counts as inactive without --prefab-path, so it is
        /// not mistaken for an active object of the scene.
        /// </summary>
        [Test]
        public void BothCommands_ReadingASelectedPrefabAsset_TreatItAsInactive()
        {
            Object[] previousSelection = Selection.objects;
            Selection.objects = new Object[] { AssetDatabase.LoadAssetAtPath<GameObject>(PanelPath) };
            try
            {
                GetHierarchyResponse hierarchy = GetHierarchy(new GetHierarchySchema { UseSelection = true, IncludeInactive = false });
                FindGameObjectsResponse activeOnly = Find(new FindGameObjectsSchema { SearchMode = SearchMode.selected });
                FindGameObjectsResponse all = Find(new FindGameObjectsSchema { SearchMode = SearchMode.selected, IncludeInactive = true });

                Assert.That(hierarchy.Hierarchy, Is.Empty);
                Assert.That(activeOnly.Results, Is.Empty);
                Assert.That(all.Results.Single().ActiveInHierarchy, Is.False);
            }
            finally
            {
                Selection.objects = previousSelection;
            }
        }

        /// <summary>
        /// Verifies a prefab open in Prefab Mode with unsaved edits is read as it is saved, while the open stage keeps
        /// its edits.
        /// </summary>
        [Test]
        public void GetHierarchy_WhileThePrefabIsOpenWithUnsavedEdits_ReadsTheSavedAsset()
        {
            PrefabStage stage = OpenBadgeWithUnsavedEdit();

            GetHierarchyResponse response = GetHierarchy(new GetHierarchySchema { PrefabPath = BadgePath, IncludePaths = true });

            Assert.That(GetPaths(response), Is.EqualTo(new[] { "ReadBadge", "ReadBadge/BadgeLabel" }));
            AssertUnsavedEditIsKept(stage);
        }

        /// <summary>
        /// Verifies a prefab that is open in Prefab Mode while its file changed is refused, also when it is only nested
        /// in the prefab to read, because importing it would reload the open prefab.
        /// </summary>
        [TestCase(BadgePath)]
        [TestCase(PanelPath)]
        public void GetHierarchy_WhileTheChangedPrefabIsOpen_SaysToCloseItAndKeepsItOpen(string readPath)
        {
            PrefabStage stage = OpenBadgeWithUnsavedEdit();
            RenameOnDisk(BadgePath, "BadgeLabel", "ChangedLabel");

            string message = RefuseHierarchy(new GetHierarchySchema { PrefabPath = readPath });

            Assert.That(message, Does.Contain(BadgePath));
            Assert.That(message, Does.Contain("Close Prefab Mode"));
            AssertUnsavedEditIsKept(stage);
        }

        /// <summary>
        /// Verifies reading an asset whose file did not change keeps an edit that is only in memory, which an import
        /// would undo.
        /// </summary>
        [Test]
        public void GetHierarchy_OfAnUnchangedFile_KeepsAnEditThatIsNotSaved()
        {
            Transform on = AssetDatabase.LoadAssetAtPath<GameObject>(PanelPath).transform.GetChild(0);
            on.name = "EditedInMemory";

            GetHierarchy(new GetHierarchySchema { PrefabPath = PanelPath });

            Assert.That(on == null, Is.False);
            Assert.That(on.name, Is.EqualTo("EditedInMemory"));
        }

        /// <summary>
        /// Verifies reading an asset leaves the scene clean, the selection as it was, and the asset unmodified.
        /// </summary>
        [Test]
        public void BothCommands_LeaveTheSceneTheSelectionAndTheAssetAlone()
        {
            Scene scene = SceneManager.GetActiveScene();
            bool wasDirty = scene.isDirty;
            int rootCount = scene.rootCount;
            Object[] selection = Selection.objects;
            byte[] fileBefore = File.ReadAllBytes(PanelPath);

            GetHierarchy(new GetHierarchySchema { PrefabPath = PanelPath });
            Find(new FindGameObjectsSchema { PrefabPath = PanelPath, NamePattern = "On" });

            Assert.That(scene.isDirty, Is.EqualTo(wasDirty));
            Assert.That(scene.rootCount, Is.EqualTo(rootCount));
            Assert.That(Selection.objects, Is.EqualTo(selection));
            Assert.That(EditorUtility.IsDirty(AssetDatabase.LoadAssetAtPath<GameObject>(PanelPath)), Is.False);
            Assert.That(File.ReadAllBytes(PanelPath), Is.EqualTo(fileBefore));
        }

        private static void CreateBadge()
        {
            GameObject badge = new("ReadBadge");
            AddChild(badge, "BadgeLabel");
            GameObject asset = PrefabUtility.SaveAsPrefabAsset(badge, BadgePath);
            Object.DestroyImmediate(badge);

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            PrefabUtility.SaveAsPrefabAsset(instance, VariantPath);
            Object.DestroyImmediate(instance);
        }

        private static void CreatePanel()
        {
            GameObject panel = new("ReadPanel");
            GameObject on = AddChild(panel, "On");
            on.tag = "MainCamera";
            on.layer = UiLayer;
            on.AddComponent<BoxCollider>().isTrigger = true;
            GameObject off = AddChild(panel, "Off");
            AddChild(off, "UnderOff");
            off.SetActive(false);
            PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(BadgePath), panel.transform);
            PrefabUtility.SaveAsPrefabAsset(panel, PanelPath);
            Object.DestroyImmediate(panel);
        }

        private static GameObject AddChild(GameObject parent, string name)
        {
            GameObject child = new(name);
            child.transform.SetParent(parent.transform);
            return child;
        }

        /// <summary>
        /// Writes copies named New*.prefab that refer to each other like the originals, without telling Unity.
        /// </summary>
        private static void CopyAsNewFiles(params string[] names)
        {
            Dictionary<string, string> newGuids = names.ToDictionary(
                name => AssetDatabase.AssetPathToGUID($"{Folder}/{name}.prefab"),
                _ => System.Guid.NewGuid().ToString("N"));
            foreach (string name in names)
            {
                foreach (string extension in new[] { ".prefab", ".prefab.meta" })
                {
                    string content = File.ReadAllText($"{Folder}/{name}{extension}");
                    File.WriteAllText(
                        $"{Folder}/New{name}{extension}",
                        newGuids.Aggregate(content, (text, guid) => text.Replace(guid.Key, guid.Value)));
                }
            }
        }

        private static void RenameOnDisk(string prefabPath, string oldName, string newName)
        {
            string content = File.ReadAllText(prefabPath);
            Assert.That(content, Does.Contain(oldName));
            File.WriteAllText(prefabPath, content.Replace(oldName, newName));
        }

        private static PrefabStage OpenBadgeWithUnsavedEdit()
        {
            PrefabStage stage = PrefabStageUtility.OpenPrefab(BadgePath);
            stage.prefabContentsRoot.transform.GetChild(0).name = "UnsavedLabel";
            EditorSceneManager.MarkSceneDirty(stage.scene);
            return stage;
        }

        private static void AssertUnsavedEditIsKept(PrefabStage stage)
        {
            Assert.That(PrefabStageUtility.GetCurrentPrefabStage(), Is.EqualTo(stage));
            Assert.That(stage.prefabContentsRoot.transform.GetChild(0).name, Is.EqualTo("UnsavedLabel"));
        }

        private static string RefuseHierarchy(GetHierarchySchema parameters)
        {
            return Assert.Throws<UnityCliLoopToolParameterValidationException>(() => GetHierarchy(parameters)).Message;
        }

        private static GetHierarchyResponse GetHierarchy(GetHierarchySchema parameters)
        {
            GetHierarchyUseCase useCase = new(new HierarchyService(), new HierarchySerializer(), int.MaxValue);
            return useCase.ExecuteAsync(parameters, CancellationToken.None).GetAwaiter().GetResult();
        }

        private static FindGameObjectsResponse Find(FindGameObjectsSchema parameters)
        {
            FindGameObjectsUseCase useCase = new(new GameObjectFinderService(), new ComponentSerializer());
            Task<FindGameObjectsResponse> task = useCase.ExecuteAsync(parameters, CancellationToken.None);
            Assert.That(task.IsCompletedSuccessfully, Is.True);
            return task.Result;
        }

        private static string[] GetPaths(GetHierarchyResponse response)
        {
            List<string> paths = new();
            foreach (HierarchyNodeNested root in response.Hierarchy.SelectMany(group => group.roots))
            {
                CollectPaths(root, paths);
            }

            return paths.ToArray();
        }

        private static void CollectPaths(HierarchyNodeNested node, List<string> paths)
        {
            paths.Add(node.path);
            node.children.ForEach(child => CollectPaths(child, paths));
        }
    }
}
