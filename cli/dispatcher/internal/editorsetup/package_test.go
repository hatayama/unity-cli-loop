package editorsetup

import (
	"context"
	"encoding/json"
	"errors"
	"os"
	"os/exec"
	"path/filepath"
	"reflect"
	"runtime"
	"strings"
	"testing"
)

func TestHubModulesAreWhatTheHubWrites(t *testing.T) {
	// Verifies the list of modules against entries Unity Hub wrote itself: a module of its own, one inside it that the
	// Hub shows, one it selects together with its parent, and a program that has to be started with arguments.
	offered := `[{
		"id": "android", "name": "Android Build Support", "description": "Allows <b>Android</b>", "category": "PLATFORM",
		"url": "https://example.com/android.pkg", "integrity": "md5-abc==",
		"downloadSize": {"value": 11}, "installedSize": {"value": 12}, "hidden": false, "preSelected": false,
		"destination": "{UNITY_PATH}/PlaybackEngines/AndroidPlayer",
		"subModules": [{
			"id": "sdk", "name": "SDK", "description": "Tools", "category": "PLATFORM", "url": "https://example.com/sdk.zip", "integrity": "",
			"downloadSize": {"value": 21}, "installedSize": {"value": 22}, "hidden": false, "preSelected": true, "destination": "{UNITY_PATH}/SDK",
			"eula": [{"url": "https://example.com/terms", "label": "Terms", "message": "Read them"}],
			"subModules": [{
				"id": "build-tools", "name": "Build Tools", "description": "", "category": "PLATFORM", "url": "https://example.com/tools.zip",
				"downloadSize": {"value": 31}, "installedSize": {"value": 32}, "hidden": true, "destination": "{UNITY_PATH}/SDK/tools",
				"extractedPathRename": {"from": "{UNITY_PATH}/SDK/tools/android-16", "to": "{UNITY_PATH}/SDK/tools/36.0.0"}
			}]
		}]
	}, {
		"id": "language-ja", "name": "日本語", "description": "日本語", "category": "LANGUAGE_PACK", "url": "https://example.com/ja",
		"downloadSize": {"value": 41}, "installedSize": {"value": 41}
	}, {
		"id": "documentation", "name": "Documentation", "description": "Manual", "category": "DOCUMENTATION", "url": "https://example.com/docs.zip",
		"downloadSize": {"value": 51}, "installedSize": {"value": 52}
	}, {
		"id": "visualstudio", "name": "Visual Studio", "description": "", "category": "PLUGIN", "url": "https://example.com/vs.exe",
		"cmd": "\"{FILENAME}\" --add \"Workload\" --wait", "downloadSize": {"value": 61}, "installedSize": {"value": 62}
	}]`
	written := `[{
		"id": "android", "name": "Android Build Support", "description": "Allows <b>Android</b>", "category": "Platforms",
		"downloadUrl": "https://example.com/android.pkg", "downloadSize": 11, "installedSize": 12, "visible": true, "selected": false,
		"destination": "{UNITY_PATH}/PlaybackEngines/AndroidPlayer", "parent": "", "sync": "", "eulaUrl1": "", "eulaLabel1": "",
		"eulaMessage": "", "renameTo": "", "renameFrom": "", "preselected": false, "checksum": "md5-abc=="
	}, {
		"id": "sdk", "name": "SDK", "description": "Tools", "category": "Platforms", "downloadUrl": "https://example.com/sdk.zip",
		"downloadSize": 21, "installedSize": 22, "visible": true, "selected": false, "destination": "{UNITY_PATH}/SDK",
		"parent": "android", "sync": "", "eulaUrl1": "https://example.com/terms", "eulaLabel1": "Terms", "eulaMessage": "Read them",
		"renameTo": "", "renameFrom": "", "preselected": true
	}, {
		"id": "build-tools", "name": "Build Tools", "description": "", "category": "Platforms", "downloadUrl": "https://example.com/tools.zip",
		"downloadSize": 31, "installedSize": 32, "visible": false, "selected": false, "destination": "{UNITY_PATH}/SDK/tools",
		"parent": "sdk", "sync": "sdk", "eulaUrl1": "", "eulaLabel1": "", "eulaMessage": "",
		"renameTo": "{UNITY_PATH}/SDK/tools/36.0.0", "renameFrom": "{UNITY_PATH}/SDK/tools/android-16", "preselected": false
	}, {
		"id": "language-ja", "name": "日本語", "description": "日本語", "category": "Language packs (Preview)", "downloadUrl": "https://example.com/ja",
		"downloadSize": 41, "installedSize": 41, "visible": true, "selected": false, "destination": "", "parent": "", "sync": "",
		"eulaUrl1": "", "eulaLabel1": "", "eulaMessage": "", "renameTo": "", "renameFrom": "", "preselected": false
	}, {
		"id": "documentation", "name": "Documentation", "description": "Manual", "category": "Documentation", "downloadUrl": "https://example.com/docs.zip",
		"downloadSize": 51, "installedSize": 52, "visible": true, "selected": false, "destination": "", "parent": "", "sync": "",
		"eulaUrl1": "", "eulaLabel1": "", "eulaMessage": "", "renameTo": "", "renameFrom": "", "preselected": false
	}, {
		"id": "visualstudio", "name": "Visual Studio", "description": "", "category": "Dev tools", "downloadUrl": "https://example.com/vs.exe",
		"cmd": "--add \"Workload\" --wait", "downloadSize": 61, "installedSize": 62, "visible": true, "selected": false, "destination": "",
		"parent": "", "sync": "", "eulaUrl1": "", "eulaLabel1": "", "eulaMessage": "", "renameTo": "", "renameFrom": "", "preselected": false
	}]`
	var modules []offeredModule
	if err := json.Unmarshal([]byte(offered), &modules); err != nil {
		t.Fatal(err)
	}

	content, err := hubModules(modules)
	if err != nil {
		t.Fatal(err)
	}

	var got, want []map[string]any
	if err := errors.Join(json.Unmarshal(content, &got), json.Unmarshal([]byte(written), &want)); err != nil {
		t.Fatal(err)
	}
	if !reflect.DeepEqual(got, want) {
		t.Fatalf("got  %v\nwant %v", got, want)
	}
}

func TestHasIntegrity(t *testing.T) {
	// Verifies every kind of hash with the right value and with a wrong one, and that a kind nobody knows yet does not
	// stand in the way.
	path := filepath.Join(t.TempDir(), "file")
	if err := os.WriteFile(path, []byte("content"), 0o644); err != nil {
		t.Fatal(err)
	}
	cases := map[string]bool{
		"md5-mgNkuembtIDdJeHwKEyFVQ==":                        true,
		"md5-AgNkuembtIDdJeHwKEyFVQ==":                        false,
		"sha256-7XACtDnprIRfIjV9giusFERzD722AW0+yUMil7nsn3M=": true,
		"sha256-AAAAAAnprIRfIjV9giusFERzD6ccRbqREXu9PnucM3M=": false,
		"sha384-AAAA": false,
		"sha512-AAAA": false,
		"blake9-AAAA": true,
		"":            true,
	}
	for integrity, want := range cases {
		if got, err := hasIntegrity(context.Background(), path, integrity); err != nil || got != want {
			t.Errorf("%q: got %t, %v, want %t", integrity, got, err, want)
		}
	}
}

func TestMacSignerError(t *testing.T) {
	// Verifies that only a package Unity signed is accepted, going by what macOS says about it, and that it is nobody's
	// fault when macOS says nothing.
	refusal := exec.Command(os.Args[0], "-no-such-flag").Run()
	const chain = "\n   Certificate Chain:\n    1. Developer ID Installer: "
	cases := map[string]struct {
		output    string
		runErr    error
		isFine    bool
		isRevoked bool
		// isUnknown is true when macOS could not be asked.
		isUnknown bool
	}{
		"Unity":               {output: "Status: signed by a developer certificate issued by Apple for distribution" + chain + "Unity Technologies SF (9QW8UQUTAA)", isFine: true},
		"Unity, before 2024":  {output: "Status: signed by a developer certificate issued by Apple for distribution" + chain + "Unity Technologies ApS (BVPN9UFA9B)", isFine: true},
		"another developer":   {output: "Status: signed by a developer certificate issued by Apple for distribution" + chain + "Somebody Else (ABCDE12345)"},
		"self-made":           {output: "Status: signed by untrusted certificate" + chain + "Unity Technologies SF (9QW8UQUTAA)"},
		"revoked":             {output: "Status: revoked signature" + chain + "Unity Technologies SF (9QW8UQUTAA)", runErr: refusal, isRevoked: true},
		"revoked, no failure": {output: "Status: revoked signature" + chain + "Unity Technologies SF (9QW8UQUTAA)", isRevoked: true},
		"no signature":        {output: "Status: no signature", runErr: refusal},
		"broken signature":    {output: "Status: package is invalid" + chain + "Unity Technologies SF (9QW8UQUTAA)", runErr: refusal},
		"not asked":           {runErr: errors.New("operation not permitted"), isUnknown: true},
	}
	if runtime.GOOS != "windows" {
		stopped := cases["not asked"]
		stopped.runErr = exec.Command("/bin/sh", "-c", "kill -9 $$").Run()
		cases["stopped by a signal"] = stopped
	}
	for name, testCase := range cases {
		t.Run(name, func(t *testing.T) {
			err := macSignerError(testCase.output, testCase.runErr)
			isForeign := !testCase.isFine && !testCase.isRevoked && !testCase.isUnknown
			if (err == nil) != testCase.isFine || errors.Is(err, errNotSignedByUnity) != isForeign || errors.Is(err, errRevoked) != testCase.isRevoked {
				t.Fatalf("got %v", err)
			}
		})
	}
}

func TestThisMachineUnpacksAPackageAndKnowsWhoSignedIt(t *testing.T) {
	// Verifies the programs of macOS that the installation relies on, with a package made here: its files come out where
	// the Editor is looked for, and its missing signature is noticed.
	if runtime.GOOS != "darwin" {
		t.Skip("only macOS has these packages")
	}
	machine := thisMachine(t.TempDir())
	files := t.TempDir()
	if err := writeFile(filepath.Join(files, "Unity", macExecutable), []byte("editor")); err != nil {
		t.Fatal(err)
	}
	place := place{
		version: wantedVersion, target: filepath.Join(machine.folder, wantedVersion), staging: t.TempDir(), packaging: machine.packaging,
	}
	component := filepath.Join(t.TempDir(), "Unity.pkg.tmp")
	for _, command := range [][]string{
		{"/usr/bin/pkgbuild", "--root", files, "--identifier", "com.example.editor", "--install-location", "/Applications/Unity", component},
		{"/usr/bin/productbuild", "--package", component, place.packagePath()},
	} {
		if output, err := exec.Command(command[0], command[1:]...).CombinedOutput(); err != nil {
			t.Fatalf("%v: %s", err, output)
		}
	}

	if _, err := machine.packaging.put(context.Background(), place, release{version: wantedVersion}, func(string) {}); err != nil {
		t.Fatal(err)
	}

	if content, err := os.ReadFile(filepath.Join(place.target, macExecutable)); err != nil || string(content) != "editor" {
		t.Fatalf("got %q, %v", content, err)
	}
	if err := machine.checkSigner(context.Background(), place.packagePath()); err == nil || !strings.Contains(err.Error(), "no signature") {
		t.Fatalf("a package without a signature: %v", err)
	}
}

func TestThisMachineBlamesNobodyWithoutTheProgramForAPackage(t *testing.T) {
	// Verifies that a machine which cannot look at a package says so, instead of calling the package a foreign one, and
	// does not claim to have installed it.
	t.Setenv("PATH", "")
	path := filepath.Join(t.TempDir(), "package")
	if runtime.GOOS != "darwin" {
		if err := checkMacSigner(context.Background(), path); err == nil || errors.Is(err, errNotSignedByUnity) {
			t.Errorf("the signature of a package for macOS: %v", err)
		}
		if err := unpackPackage(context.Background(), path, path+" unpacked"); err == nil {
			t.Error("unpacked a package without the program for it")
		}
	}
	if err := checkWindowsSigner(context.Background(), path); err == nil || errors.Is(err, errNotSignedByUnity) {
		t.Errorf("the signature of a package for Windows: %v", err)
	}
	if err := runInstaller(context.Background(), path, "", false); err == nil {
		t.Error("ran an installer that does not exist")
	}
}

func TestThisMachineKnowsItsFreeSpace(t *testing.T) {
	// Verifies the question to the operating system that a fake answers in the other tests.
	folder := t.TempDir()
	if found, err := diskOf(folder); err != nil || found.freeBytes <= 0 {
		t.Errorf("got %+v, %v", found, err)
	}
	// On Windows the folder of the Editors is asked for before the installer makes it.
	if found, err := diskOf(filepath.Join(folder, "missing")); (err == nil) != (runtime.GOOS == "windows") || err == nil && found.freeBytes <= 0 {
		t.Errorf("a folder that does not exist: %+v, %v", found, err)
	}
}
