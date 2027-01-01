//go:build windows

package editorsetup

import (
	"context"
	"errors"
	"os"
	"path/filepath"
	"strconv"
	"strings"
	"syscall"
	"testing"
	"time"

	"golang.org/x/sys/windows"
)

const (
	// testProgramVariable makes this test program behave like an installer: it names the file for its command line.
	testProgramVariable = "ULOOP_TEST_PROGRAM"
	// testExitCodeVariable is the exit code it ends with, after the file named in testStopVariable is there.
	testExitCodeVariable = "ULOOP_TEST_EXIT_CODE"
	testStopVariable     = "ULOOP_TEST_STOP"
)

func TestMain(m *testing.M) {
	if path := os.Getenv(testProgramVariable); path != "" {
		os.Exit(runAsTestProgram(path))
	}
	os.Exit(m.Run())
}

func runAsTestProgram(path string) int {
	commandLine := windows.UTF16PtrToString(syscall.GetCommandLine())
	if err := os.WriteFile(path, []byte(commandLine), 0o644); err != nil {
		return 99
	}
	for deadline := time.Now().Add(30 * time.Second); !exists(os.Getenv(testStopVariable)) && time.Now().Before(deadline); {
		time.Sleep(10 * time.Millisecond)
	}
	code, _ := strconv.Atoi(os.Getenv(testExitCodeVariable))
	return code
}

// testProgram is a program that writes down its command line and runs until it is told to stop.
type testProgram struct {
	path        string
	commandLine string
	stopFile    string
}

func newTestProgram(t *testing.T, exitCode int) testProgram {
	t.Helper()
	folder := filepath.Join(t.TempDir(), "with space")
	program := testProgram{
		path: filepath.Join(folder, "program.exe"), commandLine: filepath.Join(folder, "command line"), stopFile: filepath.Join(folder, "stop"),
	}
	content, err := os.ReadFile(os.Args[0])
	if err != nil {
		t.Fatal(err)
	}
	if err := writeFile(program.path, content); err != nil {
		t.Fatal(err)
	}
	t.Setenv(testProgramVariable, program.commandLine)
	t.Setenv(testExitCodeVariable, strconv.Itoa(exitCode))
	t.Setenv(testStopVariable, program.stopFile)
	return program
}

func (program testProgram) stop(t *testing.T) {
	t.Helper()
	if err := os.WriteFile(program.stopFile, nil, 0o644); err != nil {
		t.Fatal(err)
	}
}

func TestRunInstallerPassesTheArgumentsOnAndWaits(t *testing.T) {
	// Verifies with a real program that it gets the arguments as they are, without quotes around the spaces, and that its
	// exit code decides about success.
	const arguments = `/S /D=C:\Program Files\Unity\Hub\Editor\6000.3.5f1`
	for name, exitCode := range map[string]int{"success": 0, "failure": 2} {
		t.Run(name, func(t *testing.T) {
			program := newTestProgram(t, exitCode)
			program.stop(t)

			err := runInstaller(context.Background(), program.path, arguments, false)

			var exit installerExitError
			if exitCode == 0 && err != nil || exitCode != 0 && (!errors.As(err, &exit) || exit.code != uint32(exitCode)) {
				t.Fatalf("got %v, want exit code %d", err, exitCode)
			}
			if commandLine, err := os.ReadFile(program.commandLine); err != nil || !strings.HasSuffix(string(commandLine), `" `+arguments) {
				t.Fatalf("the program got %q, %v", commandLine, err)
			}
		})
	}
}

func TestRunInstallerLeavesAnInstallerAloneWhenItIsInterrupted(t *testing.T) {
	// Verifies with a real program that an interruption ends only the wait, that the program is known to be running until
	// it ends, and that its file can be deleted then.
	program := newTestProgram(t, 0)
	ctx, cancel := context.WithCancel(context.Background())
	defer cancel()
	go func() {
		for !exists(program.commandLine) {
			time.Sleep(10 * time.Millisecond)
		}
		cancel()
	}()

	err := runInstaller(ctx, program.path, "/S", false)

	if !errors.Is(err, errInstallerGoesOn) || !isRunning(program.path) {
		t.Fatalf("got %v, running: %t", err, isRunning(program.path))
	}
	program.stop(t)
	for deadline := time.Now().Add(20 * time.Second); isRunning(program.path); time.Sleep(20 * time.Millisecond) {
		if time.Now().After(deadline) {
			t.Fatal("the program seems to run for ever")
		}
	}
	if err := os.Remove(program.path); err != nil {
		t.Fatal(err)
	}
}

func TestAnInstallerCanStartWhileNobodyCanChangeIt(t *testing.T) {
	// Verifies that the file which was checked is the one that is started: while it is open it can be read and started, but
	// neither written to, nor renamed, nor deleted.
	program := newTestProgram(t, 0)
	program.stop(t)
	file, err := openUnchangeable(program.path)
	if err != nil {
		t.Fatal(err)
	}
	defer func() { _ = file.Close() }()

	if err := os.WriteFile(program.path, nil, 0o644); err == nil {
		t.Error("the file could be changed")
	}
	if err := os.Rename(program.path, program.path+".old"); err == nil {
		t.Error("the file could be renamed")
	}
	if err := os.Remove(program.path); err == nil {
		t.Error("the file could be deleted")
	}
	if err := checkWindowsSigner(context.Background(), program.path); !errors.Is(err, errNotSignedByUnity) {
		t.Errorf("the signature: %v", err)
	}
	if err := runInstaller(context.Background(), program.path, "/S", false); err != nil {
		t.Errorf("start: %v", err)
	}
	if err := file.Close(); err != nil {
		t.Fatal(err)
	}
	if err := os.Remove(program.path); err != nil {
		t.Errorf("the file stays locked: %v", err)
	}
}

func TestInstallLetsNobodyChangeTheInstallerAfterItsCheck(t *testing.T) {
	// Verifies for the whole installation that the file cannot be written to from the check of its signature until the
	// installer runs: it can get administrator rights, and has to be the file that was checked.
	unity, installer := newFakeWindows(t)
	packagePath := filepath.Join(unity.stagingFolder(), windowsPackageName)
	moments := []string{}
	assertProtected := func(moment string) {
		moments = append(moments, moment)
		if file, err := os.OpenFile(packagePath, os.O_WRONLY, 0); !errors.Is(err, windows.ERROR_SHARING_VIOLATION) {
			t.Errorf("%s: the file could be changed (%v)", moment, errors.Join(err, file.Close()))
		}
	}
	unity.setup.checkSigner = func(context.Context, string) error {
		assertProtected("check")
		return nil
	}
	installer.whileRunning = func(string) { assertProtected("installation") }

	if _, err := unity.install(context.Background(), wantedVersion); err != nil {
		t.Fatal(err)
	}

	if len(moments) != 2 {
		t.Fatalf("looked only at %q", moments)
	}
}

func TestIsRunningIsNotFooledByAReader(t *testing.T) {
	// Verifies that a file which another program only reads, as a virus scanner does, is not taken for a running program.
	path := filepath.Join(t.TempDir(), "ReadByAnother.exe")
	if err := os.WriteFile(path, nil, 0o644); err != nil {
		t.Fatal(err)
	}
	reader, err := openUnchangeable(path)
	if err != nil {
		t.Fatal(err)
	}
	defer func() { _ = reader.Close() }()

	if isRunning(path) {
		t.Fatal("the file seems to run")
	}
}

func TestShellExecuteInfoAsksForAdministratorRightsOnlyWhenTheyAreNeeded(t *testing.T) {
	// Verifies what Windows is asked to do without doing it: with administrator rights it would show its dialog.
	for asAdministrator, want := range map[bool]string{true: "runas", false: ""} {
		info, err := newShellExecuteInfo(`C:\setup.exe`, "/S", asAdministrator)
		if err != nil {
			t.Fatal(err)
		}
		verb := ""
		if info.verb != nil {
			verb = windows.UTF16PtrToString(info.verb)
		}
		if verb != want {
			t.Errorf("as administrator %t: got the verb %q, want %q", asAdministrator, verb, want)
		}
	}
}

func TestDiskOfKnowsTheDiskOfAFolderThatDoesNotExist(t *testing.T) {
	// Verifies that a folder is known to be on the same disk before and after somebody makes it, and which disk that is.
	folder := t.TempDir()

	found, err := diskOf(folder)
	missing, missingErr := diskOf(filepath.Join(folder, "missing", "Editor"))

	if err != nil || missingErr != nil || found.name != missing.name || !strings.HasPrefix(strings.ToLower(folder), found.name) ||
		!strings.HasPrefix(found.name, strings.ToLower(filepath.VolumeName(folder))) {
		t.Fatalf("got %+v, %v and %+v, %v", found, err, missing, missingErr)
	}
}

func TestCheckWindowsSignerKnowsSomebodyElsesSignature(t *testing.T) {
	// Verifies with a program of Windows that a good signature of somebody else is refused, and that the reader learns
	// whose it is. PSModulePath is as a newer PowerShell leaves it, with modules Windows PowerShell cannot load.
	t.Setenv("PSModulePath", filepath.Join(t.TempDir(), "PowerShell", "7", "Modules"))
	path := filepath.Join(os.Getenv("SystemRoot"), "System32", "WindowsPowerShell", "v1.0", "powershell.exe")

	err := checkWindowsSigner(context.Background(), path)

	if !errors.Is(err, errNotSignedByUnity) || !strings.Contains(err.Error(), "Microsoft") {
		t.Fatalf("got %v", err)
	}
}

func TestSignatureScriptAsksWhetherTheCertificateWasRevoked(t *testing.T) {
	// Verifies in Windows PowerShell that a good signature is not enough when the issuer says that the certificate was
	// revoked, or says nothing, that an expired certificate is, and that the issuer is asked at all.
	cases := map[string]struct {
		signature string
		problems  string
		want      error
	}{
		"nothing to say":          {signature: "Valid"},
		"revoked":                 {signature: "Valid", problems: "'Revoked'", want: errRevoked},
		"expired":                 {signature: "Valid", problems: "'NotTimeValid'"},
		"expired and revoked":     {signature: "Valid", problems: "'NotTimeValid', 'Revoked'", want: errRevoked},
		"issuer does not answer":  {signature: "Valid", problems: "'RevocationStatusUnknown', 'OfflineRevocation'", want: errRevocationUnknown},
		"issuer has no answer":    {signature: "Valid", problems: "'NotTimeValid', 'RevocationStatusUnknown'", want: errRevocationUnknown},
		"revoked and unknown":     {signature: "Valid", problems: "'RevocationStatusUnknown', 'Revoked', 'OfflineRevocation'", want: errRevoked},
		"changed file, not asked": {signature: "HashMismatch", problems: "'Revoked'", want: errNotSignedByUnity},
	}
	for name, testCase := range cases {
		t.Run(name, func(t *testing.T) {
			// Functions come before the commands of the same name.
			standIns := `
$certificate = [pscustomobject]@{}
$certificate | Add-Member ScriptMethod GetNameInfo { 'Unity Technologies SF' }
function Get-AuthenticodeSignature { [pscustomobject]@{ Status = '` + testCase.signature + `'; StatusMessage = 'text'; SignerCertificate = $certificate } }
function New-Object {
  $chain = [pscustomobject]@{ ChainPolicy = [pscustomobject]@{ RevocationMode = ''; RevocationFlag = '' }; ChainStatus = @() }
  $chain | Add-Member ScriptMethod Build {
    if ($this.ChainPolicy.RevocationMode -ne 'Online') { throw 'the issuer is not asked' }
    $this.ChainStatus = @(@(` + testCase.problems + `) | ForEach-Object { [pscustomobject]@{
      Status = [System.Security.Cryptography.X509Certificates.X509ChainStatusFlags]$_; StatusInformation = "about $_" } })
    $false
  }
  $chain
}
`
			answer, err := runSignatureScript(context.Background(), standIns+signatureScript, `C:\setup.exe`)
			if err != nil {
				t.Fatal(err)
			}
			if err := windowsSignerError(answer); !errors.Is(err, testCase.want) || testCase.want == nil && err != nil {
				t.Fatalf("got %v, want %v", err, testCase.want)
			}
		})
	}
}
