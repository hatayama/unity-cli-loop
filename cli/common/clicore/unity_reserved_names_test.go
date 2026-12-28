package clicore

import (
	"os"
	"regexp"
	"slices"
	"testing"
)

// The path is relative to this package directory (cli/common/clicore).
const unityReservedNamesPath = "../../../Packages/src/Editor/Infrastructure/MethodTools/CliReservedNames.cs"

var (
	unityReservedCommandsPattern = regexp.MustCompile(`(?s)HashSet<string> Commands = [^{]*\{(.*?)\}`)
	unityReservedNamePattern     = regexp.MustCompile(`"([^"]+)"`)
)

// Verifies the Unity package knows every command that the CLI answers itself. A tool method with such a
// name could never be reached, so Unity refuses it and has to know the names for that.
func TestNativeCommandsAreReservedInTheUnityPackage(t *testing.T) {
	data, err := os.ReadFile(unityReservedNamesPath)
	if err != nil {
		t.Fatalf("read %s: %v", unityReservedNamesPath, err)
	}
	block := unityReservedCommandsPattern.FindSubmatch(data)
	if block == nil {
		t.Fatalf("%s does not declare Commands", unityReservedNamesPath)
	}
	reserved := []string{}
	for _, match := range unityReservedNamePattern.FindAllSubmatch(block[1], -1) {
		reserved = append(reserved, string(match[1]))
	}
	native := []string{}
	for _, command := range NativeCommands {
		native = append(native, command.Name)
	}

	slices.Sort(reserved)
	slices.Sort(native)
	if !slices.Equal(reserved, native) {
		t.Fatalf("command names mismatch; change NativeCommands and %s together:\nnative:   %v\nreserved: %v",
			unityReservedNamesPath, native, reserved)
	}
}
