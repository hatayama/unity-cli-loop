package editorsetup

import (
	"context"
	"encoding/base64"
	"encoding/json"
	"errors"
	"os"
	"path/filepath"
	"runtime"
	"slices"
	"strings"
	"testing"

	"github.com/hatayama/unity-cli-loop/dispatcher/internal/editorinstall"
	"github.com/hatayama/unity-cli-loop/dispatcher/internal/nativepath"
)

const windowsPackageName = "UnitySetup.exe"

// fakeInstaller stands in for Unity's installer for Windows, and for Windows, which starts it.
type fakeInstaller struct {
	// installed is what it writes into the folder it gets, in order.
	installed []string
	// err is how it ends.
	err error
	// whileRunning is called before it ends.
	whileRunning func(target string)
	// isAtWork is true while an installer of an earlier command runs.
	isAtWork bool
	// starts are the arguments it was started with, and asAdministrator what was asked for the last time.
	starts          []string
	asAdministrator bool
}

// newFakeWindows is newFakeUnity for Windows, where the download is not beside the Editors.
func newFakeWindows(t *testing.T) (*fakeUnity, *fakeInstaller) {
	t.Helper()
	unity := newFakeUnity(t)
	installer := &fakeInstaller{installed: []string{"Unity.exe", "Uninstall.exe"}, whileRunning: func(string) {}}
	run := func(_ context.Context, programPath string, arguments string, asAdministrator bool) error {
		installer.starts = append(installer.starts, arguments)
		installer.asAdministrator = asAdministrator
		content, err := os.ReadFile(programPath)
		if err != nil {
			return err
		}
		target := strings.TrimPrefix(arguments, "/S /D=")
		for _, name := range installer.installed {
			if err := writeFile(filepath.Join(target, "Editor", name), content); err != nil {
				return err
			}
		}
		installer.whileRunning(target)
		return installer.err
	}
	downloads := filepath.Join(t.TempDir(), "downloads")
	unity.setup.folderForDownload = func(version string) (string, error) { return filepath.Join(downloads, version), nil }
	unity.setup.packaging = (&installing{run: run, isAtWork: func(string) bool { return installer.isAtWork }}).packaging()
	unity.offer("6000.3.5f10", wantedVersion)
	return unity, installer
}

func TestInstallHasUnitysInstallerDoTheWorkOnWindows(t *testing.T) {
	// Verifies the whole way on Windows: the installer for Windows is downloaded and told to ask nothing and to install to
	// the folder of the Hub, whose name is never quoted. The reader learns that Windows can ask for permission, and nothing
	// but the Editor stays.
	unity, installer := newFakeWindows(t)

	version, err := unity.install(context.Background(), wantedVersion)

	if err != nil || version != wantedVersion {
		t.Fatalf("got %q, %v", version, err)
	}
	unity.assertInstalled(t, wantedVersion)
	if want := []string{"/S /D=" + filepath.Join(unity.setup.folder, wantedVersion)}; !slices.Equal(installer.starts, want) || installer.asAdministrator {
		t.Fatalf("started with %q, as administrator: %t", installer.starts, installer.asAdministrator)
	}
	if !strings.Contains(unity.queries[0], "platform=WINDOWS") {
		t.Fatalf("asked for %q", unity.queries[0])
	}
	if text := strings.Join(unity.reports, "\n"); !strings.Contains(text, "Confirm the dialog") {
		t.Fatalf("the reports are %s", text)
	}
	for _, line := range unity.reports {
		// Why it matters: a terminal draws the line again and again, and one that wraps would fill the screen.
		if len(line) >= 80 {
			t.Errorf("too long for one line: %q", line)
		}
	}
	if exists(unity.stagingFolder()) {
		t.Fatalf("left %q", namesIn(t, unity.stagingFolder()))
	}
}

func TestInstallOnWindowsFailsWithoutACompleteEditor(t *testing.T) {
	// Verifies for each way the installer can end too early what the caller learns, that the download stays, and that the
	// note about an incomplete Editor stays exactly when there is one. The next call then installs the Editor over it
	// without another download.
	half := []string{"Unity.exe"}
	cases := map[string]struct {
		installed []string
		err       error
		want      string
		wantNote  bool
	}{
		"dialog declined":            {err: errNotConfirmed, want: "did not let"},
		"not started":                {err: errors.New("broken"), want: "ended without"},
		"failed before it wrote":     {err: installerExitError{code: 2}, want: "ended without"},
		"failed halfway":             {installed: half, err: installerExitError{code: 2}, want: "ended without", wantNote: true},
		"success that is not so":     {want: "ended without"},
		"success without some files": {installed: half, want: "ended without", wantNote: true},
	}
	for name, testCase := range cases {
		t.Run(name, func(t *testing.T) {
			unity, installer := newFakeWindows(t)
			whole := installer.installed
			installer.installed, installer.err = testCase.installed, testCase.err

			_, err := unity.install(context.Background(), wantedVersion)

			failure := asCLIError(t, err)
			if failure.ErrorCode != "UNITY_EDITOR_INSTALL_FAILED" || !strings.Contains(failure.Message, testCase.want) || failure.Retryable {
				t.Fatalf("got %+v, want something about %q", failure, testCase.want)
			}
			if failure.Details["DownloadFolder"] != unity.stagingFolder() || !exists(filepath.Join(unity.stagingFolder(), windowsPackageName)) {
				t.Fatalf("the download is of use, and the reader has to know that it stays: %+v", failure)
			}
			if hasNote := exists(filepath.Join(unity.stagingFolder(), "installer-started")); hasNote != testCase.wantNote {
				t.Fatalf("there is a note: %t, want %t", hasNote, testCase.wantNote)
			}

			installer.installed, installer.err = whole, nil
			if _, err := unity.install(context.Background(), wantedVersion); err != nil {
				t.Fatal(err)
			}
			unity.assertInstalled(t, wantedVersion)
			if len(unity.ranges) != 1 || len(installer.starts) != 2 {
				t.Fatalf("downloaded %d times and installed %d times", len(unity.ranges), len(installer.starts))
			}
		})
	}
}

func TestInstallOnWindowsKeepsTheNoteWhenTheDownloadIsGone(t *testing.T) {
	// Verifies that an incomplete Editor does not begin to look installed because somebody deleted the download and the
	// next attempt could not get it again.
	unity, installer := newFakeWindows(t)
	installer.installed, installer.err = []string{"Unity.exe"}, installerExitError{code: 2}
	if _, err := unity.install(context.Background(), wantedVersion); err == nil {
		t.Fatal("no error")
	}
	if err := os.Remove(filepath.Join(unity.stagingFolder(), windowsPackageName)); err != nil {
		t.Fatal(err)
	}
	unity.setup.freeBytes = func(string) (int64, error) { return 0, nil }

	_, err := unity.install(context.Background(), wantedVersion)

	if err == nil || !exists(filepath.Join(unity.stagingFolder(), "installer-started")) {
		t.Fatalf("got %v and %q", err, namesIn(t, unity.stagingFolder()))
	}
}

func TestInstallCannotStopUnitysInstaller(t *testing.T) {
	// Verifies what happens when the caller stops during the installation: the error says that the installer goes on, the
	// next call does not disturb it, and once it is done the Editor counts as installed and the download goes away.
	unity, installer := newFakeWindows(t)
	ctx, cancel := context.WithCancel(context.Background())
	defer cancel()
	installer.installed, installer.err = []string{"Unity.exe"}, errInstallerGoesOn
	installer.whileRunning = func(string) { cancel() }

	_, err := unity.install(ctx, wantedVersion)

	failure := asCLIError(t, err)
	if failure.ErrorCode != "INTERRUPTED" || !failure.SafeToRetry || !strings.Contains(failure.Message, "goes on without it") {
		t.Fatalf("got %+v", failure)
	}
	if _, isNamed := failure.Details["DownloadFolder"]; isNamed {
		t.Fatalf("nobody needs the download any more: %+v", failure)
	}

	installer.isAtWork = true
	unity.setup.deleteLeftovers(wantedVersion)
	_, err = unity.install(context.Background(), wantedVersion)
	if failure := asCLIError(t, err); !strings.Contains(failure.Message, "still installing") || !failure.Retryable || len(installer.starts) != 1 {
		t.Fatalf("got %+v after %d starts", failure, len(installer.starts))
	}

	installer.isAtWork = false
	if err := writeFile(filepath.Join(unity.setup.folder, wantedVersion, "Editor", "Uninstall.exe"), nil); err != nil {
		t.Fatal(err)
	}
	if version, err := unity.install(context.Background(), wantedVersion); err != nil || version != wantedVersion || len(installer.starts) != 1 {
		t.Fatalf("got %q, %v after %d starts", version, err, len(installer.starts))
	}
	if exists(unity.stagingFolder()) {
		t.Fatalf("left %q", namesIn(t, unity.stagingFolder()))
	}
}

func TestInstallOnWindowsReportsAnInterruptionBeforeTheInstallerAsOne(t *testing.T) {
	// Verifies that a caller who stops while the dialog of Windows is open, and declines it, gets the usual interruption.
	unity, installer := newFakeWindows(t)
	ctx, cancel := context.WithCancel(context.Background())
	defer cancel()
	installer.installed, installer.err = nil, errNotConfirmed
	installer.whileRunning = func(string) { cancel() }

	_, err := unity.install(ctx, wantedVersion)

	failure := asCLIError(t, err)
	if failure.ErrorCode != "INTERRUPTED" || strings.Contains(failure.Message, "goes on") || failure.Details["DownloadFolder"] != unity.stagingFolder() {
		t.Fatalf("got %+v", failure)
	}
}

func TestInstallOnWindowsWorksInAFolderOfTheAdministrator(t *testing.T) {
	// Verifies that the installer gets administrator rights when the user may not write to the folder of the Editors, and
	// that it is no failure when the list of modules cannot be written there afterwards, which the reader learns.
	skipWithoutPermissions(t)
	unity, installer := newFakeWindows(t)
	parent := filepath.Dir(unity.setup.folder)
	if err := os.MkdirAll(parent, 0o555); err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() { _ = os.Chmod(parent, 0o755) })
	installer.whileRunning = func(target string) {
		// The installer of this test has no more rights than the test itself.
		if err := errors.Join(
			os.Chmod(parent, 0o755),
			writeFile(filepath.Join(target, "Editor", "Unity.exe"), nil),
			writeFile(filepath.Join(target, "Editor", "Uninstall.exe"), nil),
			os.Chmod(target, 0o555),
		); err != nil {
			t.Error(err)
		}
		t.Cleanup(func() { _ = os.Chmod(target, 0o755) })
	}
	installer.installed = nil

	_, err := unity.install(context.Background(), wantedVersion)

	if err != nil || !installer.asAdministrator {
		t.Fatalf("got %v, as administrator: %t", err, installer.asAdministrator)
	}
	if last := unity.reports[len(unity.reports)-1]; !strings.Contains(last, "cannot add modules") {
		t.Fatalf("the last report is %q", last)
	}
}

func TestInstallLooksAtBothDisksOnWindows(t *testing.T) {
	// Verifies that a download on one disk and an Editor on another are each compared with the space of their own disk.
	if runtime.GOOS != "windows" {
		t.Skip("only Windows has a letter for each disk")
	}
	for name, fullDisk := range map[string]string{"disk of the download": "Y:", "disk of the Editors": "Z:"} {
		t.Run(name, func(t *testing.T) {
			unity, _ := newFakeWindows(t)
			unity.setup.folder = `Z:\Editors`
			place := place{version: wantedVersion, staging: `Y:\downloads`, packaging: unity.setup.packaging}
			unity.setup.freeBytes = func(folder string) (int64, error) {
				if strings.HasPrefix(folder, fullDisk) {
					return 0, nil
				}
				return plentyOfSpace, nil
			}

			err := unity.setup.checkSpace(place, release{version: wantedVersion, downloadBytes: 10, installedBytes: 20})

			if err == nil || !strings.Contains(err.Error(), fullDisk) {
				t.Fatalf("got %v", err)
			}
		})
	}
}

// useOwnFolders gives the test a home folder of its own, in which the user has chosen another folder for the Editors in
// Unity Hub. It returns that folder, and a function that returns the folder for the download of a version.
func useOwnFolders(t *testing.T) (string, func(version string) string) {
	t.Helper()
	home, editors := t.TempDir(), t.TempDir()
	for _, name := range []string{"HOME", "USERPROFILE", "APPDATA", "LOCALAPPDATA", "XDG_CONFIG_HOME", nativepath.CacheDirEnvName} {
		t.Setenv(name, home)
	}
	configRoot, err := nativepath.UserConfigRoot(runtime.GOOS, nativepath.DefaultEnvironment())
	if err != nil {
		t.Fatal(err)
	}
	chosenFolder, err := json.Marshal(editors)
	if err != nil {
		t.Fatal(err)
	}
	if err := writeFile(filepath.Join(configRoot, "UnityHub", "secondaryInstallPath.json"), chosenFolder); err != nil {
		t.Fatal(err)
	}
	return editors, func(version string) string {
		folder, err := editorinstall.FolderForDownload(version)
		// Why checked: whatever goes wrong here, a test must not write to the folder of the real Editors.
		if err != nil || !strings.HasPrefix(folder, editors) && !strings.HasPrefix(folder, home) {
			t.Fatalf("got the folder %s, %v", folder, err)
		}
		return folder
	}
}

func TestFindTidiesUpAfterAnInstallation(t *testing.T) {
	// Verifies with the real places of this system that an Editor in the folder chosen in Unity Hub is found, and that a
	// download which was left for it goes away, while one for a version that is not installed stays.
	const version, missingVersion = "2022.3.987f1", "2022.3.988f1"
	editors, folderForDownload := useOwnFolders(t)
	executable := map[string]string{
		"darwin": macExecutable, "windows": windowsExecutable, "linux": filepath.Join("Editor", "Unity"),
	}[runtime.GOOS]
	want := filepath.Join(editors, version, executable)
	// Why the one of macOS as well: on Linux nothing is installed, and the package goes on as on macOS there.
	files := map[string]string{want: "", filepath.Join(editors, version, macExecutable): ""}
	packageName := macPackageName
	if runtime.GOOS == "windows" {
		packageName = windowsPackageName
	}
	for _, leftVersion := range []string{version, missingVersion} {
		files[filepath.Join(folderForDownload(leftVersion), packageName)] = "part"
	}
	for path, content := range files {
		if err := writeFile(path, []byte(content)); err != nil {
			t.Fatal(err)
		}
	}

	found, err := Find(version)
	_, missingErr := Find(missingVersion)

	if err != nil || found != want || missingErr == nil {
		t.Fatalf("found %q, %v, and for the missing one %v", found, err, missingErr)
	}
	for leftVersion, wantStays := range map[string]bool{version: false, missingVersion: true} {
		if stays := exists(folderForDownload(leftVersion)); stays != wantStays {
			t.Errorf("the download for %s is there: %t, want %t", leftVersion, stays, wantStays)
		}
	}
}

func TestDeleteLeftovers(t *testing.T) {
	// Verifies that what an installation needed goes away once the Editor is complete, and only then: a download that
	// waits for the next attempt stays, and so does everything for a version that is no version.
	cases := map[string]struct {
		editor   []string
		wantLeft bool
	}{
		"complete":      {editor: []string{"Unity.exe", "Uninstall.exe"}},
		"incomplete":    {editor: []string{"Unity.exe"}, wantLeft: true},
		"not installed": {wantLeft: true},
	}
	for name, testCase := range cases {
		t.Run(name, func(t *testing.T) {
			unity, _ := newFakeWindows(t)
			for _, name := range []string{windowsPackageName, "installer-started"} {
				if err := writeFile(filepath.Join(unity.stagingFolder(), name), []byte("left")); err != nil {
					t.Fatal(err)
				}
			}
			for _, name := range testCase.editor {
				if err := writeFile(filepath.Join(unity.setup.folder, wantedVersion, "Editor", name), nil); err != nil {
					t.Fatal(err)
				}
			}

			unity.setup.deleteLeftovers(wantedVersion)

			hasDownload := exists(filepath.Join(unity.stagingFolder(), windowsPackageName))
			hasNote := exists(filepath.Join(unity.stagingFolder(), "installer-started"))
			if hasDownload != testCase.wantLeft || hasNote != testCase.wantLeft || !testCase.wantLeft && exists(unity.stagingFolder()) {
				t.Fatalf("left %q", namesIn(t, unity.stagingFolder()))
			}
		})
	}
}

func TestDeleteLeftoversMakesNoFolder(t *testing.T) {
	// Verifies that nothing is written on a machine where nothing was left, which is the case at nearly every launch, and
	// that a name which leads out of the folder is not followed.
	unity, _ := newFakeWindows(t)
	outside := filepath.Join(filepath.Dir(unity.stagingFolder()), "..", "outside")
	if err := writeFile(filepath.Join(outside, windowsPackageName), nil); err != nil {
		t.Fatal(err)
	}

	unity.setup.deleteLeftovers(wantedVersion)
	unity.setup.deleteLeftovers(filepath.Join("..", "outside"))

	if exists(unity.stagingFolder()) || !exists(filepath.Join(outside, windowsPackageName)) {
		t.Fatalf("there is %q, and outside %q", namesIn(t, filepath.Dir(unity.stagingFolder())), namesIn(t, outside))
	}
}

func TestWindowsSignerError(t *testing.T) {
	// Verifies that only an installer Unity signed is accepted, going by what Windows says about it, and that it is
	// nobody's fault when Windows gets to no answer.
	cases := map[string]struct {
		texts  []string
		isFine bool
		// isUnknown is true when Windows did not get to an answer.
		isUnknown bool
	}{
		"Unity":              {texts: []string{"Valid", "Unity Technologies SF", "Signature verified."}, isFine: true},
		"Unity, before 2024": {texts: []string{"Valid", "Unity Technologies ApS", "Signature verified."}, isFine: true},
		"somebody else":      {texts: []string{"Valid", "Somebody Else", "Signature verified."}},
		"name inside":        {texts: []string{"Valid", "Not Unity Technologies SF", "Signature verified."}},
		"longer name":        {texts: []string{"Valid", "Unity TechnologiesX", "Signature verified."}},
		"no signature":       {texts: []string{"NotSigned", "", "署名がありません"}},
		"changed file":       {texts: []string{"HashMismatch", "Unity Technologies SF", "The contents were changed."}},
		"self-made":          {texts: []string{"NotTrusted", "Unity Technologies SF", "Not trusted."}},
		"no certificates":    {texts: []string{"UnknownError", "Unity Technologies SF", "A chain could not be built."}, isUnknown: true},
		"half an answer":     {texts: []string{"Valid"}, isUnknown: true},
	}
	for name, testCase := range cases {
		t.Run(name, func(t *testing.T) {
			encoded := []string{}
			for _, text := range testCase.texts {
				encoded = append(encoded, base64.StdEncoding.EncodeToString([]byte(text)))
			}

			err := windowsSignerError(strings.Join(encoded, "|") + "\r\n")

			if (err == nil) != testCase.isFine || errors.Is(err, errNotSignedByUnity) == (testCase.isFine || testCase.isUnknown) {
				t.Fatalf("got %v", err)
			}
		})
	}
	if err := windowsSignerError("not base64"); err == nil || errors.Is(err, errNotSignedByUnity) {
		t.Errorf("a text nobody expected: %v", err)
	}
}
