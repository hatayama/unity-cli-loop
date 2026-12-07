package architecture

import (
	"bytes"
	"encoding/json"
	"encoding/xml"
	"errors"
	"fmt"
	"io"
	"io/fs"
	"os"
	"path/filepath"
	"reflect"
	"regexp"
	"sort"
	"strings"
	"testing"
)

var (
	csharpCommentPattern            = regexp.MustCompile(`(?s)/\*.*?\*/|//[^\n]*`)
	systemDiagnosticsDebugPattern   = regexp.MustCompile(`\bSystem\s*\.\s*Diagnostics\s*\.\s*Debug\b`)
	systemDiagnosticsUsingPattern   = regexp.MustCompile(`(?m)^\s*(?:global\s+)?using\s+System\s*\.\s*Diagnostics\s*;`)
	debugAliasPattern               = regexp.MustCompile(`(?m)^\s*(?:global\s+)?using\s+Debug\s*=`)
	unqualifiedDebugAssertPattern   = regexp.MustCompile(`(?m)(?:^|[^\w.])Debug\s*\.\s*Assert\s*\(`)
	unityPackageSourceRelativePath  = filepath.Join("Packages", "src")
	dotnetTestProjectsRelativePath  = "tests"
	unityIgnoredDirectoryNameSuffix = "~"
)

// Tests that package sources that can call UnityEngine.Debug do not assert with
// System.Diagnostics.Debug, whose failures never reach the Unity Console or fail a Unity test.
func TestUnityPackageSourcesAssertWithUnityEngineDebug(t *testing.T) {
	repositoryRoot := findRepositoryRoot(t)
	scan, err := scanSystemDiagnosticsAsserts(repositoryRoot)
	if err != nil {
		t.Fatalf("failed to scan %s: %v", unityPackageSourceRelativePath, err)
	}
	if scan.checkedSourceCount == 0 {
		t.Fatal("no package sources were checked; the scan is broken, so this guard would pass without checking anything")
	}
	if len(scan.violations) > 0 {
		t.Fatalf("sources that assert with System.Diagnostics.Debug:\n%s\nUse UnityEngine.Debug.Assert: Unity drops a failed System.Diagnostics assertion without a Console entry or a test failure. Only engine-free assemblies (noEngineReferences) and sources that a project under tests/ also compiles may keep it.", strings.Join(scan.violations, "\n"))
	}
}

// Tests which sources count as asserting with System.Diagnostics.Debug, for every way C# can name it.
func TestAssertsWithSystemDiagnostics(t *testing.T) {
	cases := []struct {
		name     string
		source   string
		expected bool
	}{
		{name: "namespace import", source: "using System.Diagnostics;\nclass A { void M() { Debug.Assert(true); } }", expected: true},
		{name: "namespace import with Windows line endings", source: "using System.Diagnostics;\r\nclass A {\r\n  void M() {\r\n    Debug.Assert(true);\r\n  }\r\n}", expected: true},
		{name: "qualified name", source: "class A { void M() { System.Diagnostics.Debug.Assert(true); } }", expected: true},
		{name: "alias to System.Diagnostics", source: "using Debug = System.Diagnostics.Debug;\nclass A { void M() { Debug.Assert(true); } }", expected: true},
		{name: "static import", source: "using static System.Diagnostics.Debug;\nclass A { void M() { Assert(true); } }", expected: true},
		{name: "alias to UnityEngine beside the namespace import", source: "using System.Diagnostics;\nusing Debug = UnityEngine.Debug;\nclass A { void M() { Debug.Assert(true); } }", expected: false},
		{name: "UnityEngine import", source: "using UnityEngine;\nclass A { void M() { Debug.Assert(true); } }", expected: false},
		{name: "qualified UnityEngine beside the namespace import", source: "using System.Diagnostics;\nclass A { void M() { UnityEngine.Debug.Assert(true); } }", expected: false},
		{name: "namespace import without an assertion", source: "using System.Diagnostics;\nclass A { Stopwatch watch; }", expected: false},
		{name: "only in comments", source: "// System.Diagnostics.Debug.Assert\n/* System.Diagnostics.Debug */\nclass A { }", expected: false},
	}

	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			if actual := assertsWithSystemDiagnostics(testCase.source); actual != testCase.expected {
				t.Fatalf("%s: expected %v, got %v", testCase.name, testCase.expected, actual)
			}
		})
	}
}

// Tests that the scan leaves out the sources that cannot call UnityEngine.Debug, and nothing else:
// engine-free assemblies, folders Unity ignores, and sources a project under tests/ also compiles.
func TestScanSystemDiagnosticsAssertsExemptsSourcesWithoutUnityEngine(t *testing.T) {
	const assertingSource = "using System.Diagnostics;\nclass A { void M() { Debug.Assert(true); } }\n"
	repositoryRoot := t.TempDir()
	packageRoot := filepath.Join(repositoryRoot, "Packages", "src")
	writeTestFile(t, filepath.Join(packageRoot, "Tool", "Tool.asmdef"), `{"name": "Tool"}`)
	writeTestFile(t, filepath.Join(packageRoot, "Tool", "Nested", "Reported.cs"), assertingSource)
	writeTestFile(t, filepath.Join(packageRoot, "Tool", "Linked.cs"), assertingSource)
	writeTestFile(t, filepath.Join(packageRoot, "Tool", "Globbed", "First.cs"), assertingSource)
	writeTestFile(t, filepath.Join(packageRoot, "Tool", "Worker~", "Ignored.cs"), assertingSource)
	writeTestFile(t, filepath.Join(packageRoot, "Domain", "Domain.asmdef"), "\xef\xbb\xbf"+`{"name": "Domain", "noEngineReferences": true}`)
	writeTestFile(t, filepath.Join(packageRoot, "Domain", "Rules", "EngineFree.cs"), assertingSource)
	writeTestFile(t, filepath.Join(packageRoot, "Domain", "Adapter", "Adapter.asmdef"), `{"name": "Adapter", "noEngineReferences": false}`)
	writeTestFile(t, filepath.Join(packageRoot, "Domain", "Adapter", "Reported.cs"), assertingSource)
	writeTestFile(t, filepath.Join(repositoryRoot, "tests", "Unit", "Unit.csproj"),
		"<Project><ItemGroup>\n<Compile Include=\"../../Packages/src/Tool/Linked.cs\" Link=\"Production/Linked.cs\" />\n<Compile Include=\"..\\..\\Packages\\src\\Tool\\Globbed\\*.cs\" />\n</ItemGroup></Project>")

	scan, err := scanSystemDiagnosticsAsserts(repositoryRoot)
	if err != nil {
		t.Fatalf("unexpected scan error: %v", err)
	}

	expected := []string{"Packages/src/Domain/Adapter/Reported.cs", "Packages/src/Tool/Nested/Reported.cs"}
	if !reflect.DeepEqual(scan.violations, expected) {
		t.Fatalf("expected %v, got %v", expected, scan.violations)
	}
	if scan.checkedSourceCount != len(expected) {
		t.Fatalf("expected %d checked sources, got %d", len(expected), scan.checkedSourceCount)
	}
}

type systemDiagnosticsAssertScan struct {
	violations         []string
	checkedSourceCount int
}

// scanSystemDiagnosticsAsserts returns the repository-relative, forward-slash paths of the package
// sources that assert with System.Diagnostics.Debug although they can call UnityEngine.Debug, sorted.
// The exemptions are read from the asmdef and csproj files, so a source loses its exemption as soon
// as the reason for it is gone.
func scanSystemDiagnosticsAsserts(repositoryRoot string) (systemDiagnosticsAssertScan, error) {
	packageRoot := filepath.Join(repositoryRoot, unityPackageSourceRelativePath)
	sources, engineFreeByDirectory, err := unityPackageSources(packageRoot)
	if err != nil {
		return systemDiagnosticsAssertScan{}, err
	}
	linkedSources, err := sourcesCompiledByDotnetProjects(filepath.Join(repositoryRoot, dotnetTestProjectsRelativePath))
	if err != nil {
		return systemDiagnosticsAssertScan{}, err
	}

	scan := systemDiagnosticsAssertScan{violations: []string{}}
	for _, source := range sources {
		if linkedSources[source] || isInEngineFreeAssembly(source, packageRoot, engineFreeByDirectory) {
			continue
		}
		content, readErr := os.ReadFile(source)
		if readErr != nil {
			return systemDiagnosticsAssertScan{}, readErr
		}
		scan.checkedSourceCount++
		if !assertsWithSystemDiagnostics(string(content)) {
			continue
		}
		relativePath, relErr := filepath.Rel(repositoryRoot, source)
		if relErr != nil {
			return systemDiagnosticsAssertScan{}, relErr
		}
		scan.violations = append(scan.violations, filepath.ToSlash(relativePath))
	}
	sort.Strings(scan.violations)
	return scan, nil
}

// assertsWithSystemDiagnostics reports whether a C# source names System.Diagnostics.Debug, directly
// or as the Debug that "using System.Diagnostics" brings in.
func assertsWithSystemDiagnostics(source string) bool {
	code := csharpCommentPattern.ReplaceAllString(source, "")
	if systemDiagnosticsDebugPattern.MatchString(code) {
		return true
	}
	return systemDiagnosticsUsingPattern.MatchString(code) &&
		!debugAliasPattern.MatchString(code) &&
		unqualifiedDebugAssertPattern.MatchString(code)
}

// unityPackageSources returns the .cs files Unity compiles under packageRoot, and for every
// directory with an asmdef whether that assembly is engine-free.
func unityPackageSources(packageRoot string) ([]string, map[string]bool, error) {
	sources := []string{}
	engineFreeByDirectory := map[string]bool{}
	walkErr := filepath.WalkDir(packageRoot, func(path string, entry fs.DirEntry, err error) error {
		if err != nil {
			return err
		}
		if entry.IsDir() {
			if strings.HasSuffix(entry.Name(), unityIgnoredDirectoryNameSuffix) {
				return filepath.SkipDir
			}
			return nil
		}
		switch filepath.Ext(path) {
		case ".cs":
			sources = append(sources, path)
		case ".asmdef":
			engineFree, readErr := isEngineFreeAsmdef(path)
			if readErr != nil {
				return readErr
			}
			engineFreeByDirectory[filepath.Dir(path)] = engineFree
		}
		return nil
	})
	return sources, engineFreeByDirectory, walkErr
}

func isEngineFreeAsmdef(path string) (bool, error) {
	content, err := os.ReadFile(path)
	if err != nil {
		return false, err
	}
	var document struct {
		NoEngineReferences bool `json:"noEngineReferences"`
	}
	// Unity accepts an asmdef that starts with a byte order mark, encoding/json does not.
	if err := json.Unmarshal(bytes.TrimPrefix(content, []byte("\xef\xbb\xbf")), &document); err != nil {
		return false, fmt.Errorf("parse %s: %w", path, err)
	}
	return document.NoEngineReferences, nil
}

// isInEngineFreeAssembly follows Unity's rule that a source belongs to the closest asmdef above it.
func isInEngineFreeAssembly(source string, packageRoot string, engineFreeByDirectory map[string]bool) bool {
	for directory := filepath.Dir(source); ; directory = filepath.Dir(directory) {
		if engineFree, hasAsmdef := engineFreeByDirectory[directory]; hasAsmdef {
			return engineFree
		}
		if directory == packageRoot || directory == filepath.Dir(directory) {
			return false
		}
	}
}

// sourcesCompiledByDotnetProjects returns the files that the Compile items of the csproj files under
// projectsRoot include. Those projects build without Unity, so their sources cannot use UnityEngine.
func sourcesCompiledByDotnetProjects(projectsRoot string) (map[string]bool, error) {
	compiled := map[string]bool{}
	walkErr := filepath.WalkDir(projectsRoot, func(path string, entry fs.DirEntry, err error) error {
		if err != nil {
			return err
		}
		if entry.IsDir() || filepath.Ext(path) != ".csproj" {
			return nil
		}
		content, readErr := os.ReadFile(path)
		if readErr != nil {
			return readErr
		}
		includes, parseErr := compileIncludes(content)
		if parseErr != nil {
			return fmt.Errorf("parse %s: %w", path, parseErr)
		}
		for _, include := range includes {
			pattern := filepath.Join(filepath.Dir(path), filepath.FromSlash(strings.ReplaceAll(include, `\`, "/")))
			matches, globErr := filepath.Glob(pattern)
			if globErr != nil {
				return fmt.Errorf("expand %s in %s: %w", include, path, globErr)
			}
			for _, match := range matches {
				compiled[match] = true
			}
		}
		return nil
	})
	return compiled, walkErr
}

func compileIncludes(content []byte) ([]string, error) {
	decoder := xml.NewDecoder(bytes.NewReader(content))
	includes := []string{}
	for {
		token, err := decoder.Token()
		if errors.Is(err, io.EOF) {
			return includes, nil
		}
		if err != nil {
			return nil, err
		}
		element, isStartElement := token.(xml.StartElement)
		if !isStartElement || element.Name.Local != "Compile" {
			continue
		}
		for _, attribute := range element.Attr {
			if attribute.Name.Local == "Include" {
				includes = append(includes, attribute.Value)
			}
		}
	}
}
