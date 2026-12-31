package editorsetup

import (
	"bytes"
	"context"
	"encoding/base64"
	"errors"
	"fmt"
	"os"
	"os/exec"
	"path/filepath"
	"regexp"
	"strings"
)

// windowsExecutable is where an Editor's folder has its executable on Windows.
var windowsExecutable = filepath.Join("Editor", "Unity.exe")

// unitySignerPattern matches the companies of the Unity group, which have changed over the years.
var unitySignerPattern = regexp.MustCompile(`^Unity Technologies( |$)`)

var (
	// errInstallerGoesOn means that the caller stopped waiting for an installer that is still at work.
	errInstallerGoesOn = errors.New("the installer is still at work")
	// errNotConfirmed means that Windows asked whether the installer may make changes, and nobody agreed.
	errNotConfirmed = errors.New("nobody confirmed the dialog of Windows")
)

// installerExitError is the exit code of an installer that says it failed.
type installerExitError struct {
	code uint32
}

func (err installerExitError) Error() string {
	return fmt.Sprintf("the installer ended with exit code %d", err.code)
}

// installing puts an Editor in its place with the installer Unity has for Windows. Why not by unpacking it here: the
// installer also registers the Editor, so that it can be uninstalled like any other program.
type installing struct {
	// run starts a program and waits for it. It returns nil when the program says that it succeeded, errInstallerGoesOn
	// when ctx ended before the program did, and errNotConfirmed when it was not started. Windows itself asks for the
	// rights a program wants; asAdministrator asks for them when the program does not.
	run func(ctx context.Context, programPath string, arguments string, asAdministrator bool) error
	// isAtWork reports whether the program at a path is running.
	isAtWork func(programPath string) bool
}

func (i *installing) packaging() packaging {
	return packaging{
		platform: "WINDOWS", packageType: "EXE", fileName: "UnitySetup.exe", executable: windowsExecutable,
		put: i.put, isAtWork: i.isAtWork,
	}
}

// put has the installer write the Editor to its place. The note is there while the Editor is not complete, also when this
// process ends before the installer does.
func (i *installing) put(ctx context.Context, place place, wanted release, report func(string)) error {
	if err := os.WriteFile(place.note(), nil, 0o644); err != nil {
		return err
	}
	report("Installing Unity " + wanted.version + ", which takes a few minutes. If Windows asks whether Unity's installer may make changes, the user has to confirm it...")
	// Why no quotes: this installer takes everything behind /D= as the folder, spaces and quotes included.
	runErr := i.run(ctx, place.packagePath(), "/S /D="+place.target, !canWriteTo(filepath.Dir(place.target)))
	if errors.Is(runErr, errInstallerGoesOn) {
		return installerGoesOnError(wanted.version, ctx.Err())
	}
	if place.isTaken() {
		writeModules(place, wanted, report)
		return nil
	}
	if !exists(place.target) {
		if err := place.dropNote(); err != nil {
			return err
		}
	}
	if errors.Is(runErr, errNotConfirmed) {
		return notConfirmedError(wanted.version)
	}
	return installerFailedError(wanted.version, runErr)
}

// writeModules writes the list of modules that Unity Hub needs to add some. Why a failure is no error: the folder usually
// belongs to the administrator, and the Editor works without the list.
func writeModules(place place, wanted release, report func(string)) {
	if err := os.WriteFile(filepath.Join(place.target, modulesFileName), wanted.modules, 0o644); err != nil {
		report("Unity Hub cannot add modules to this Editor, because the user may not write to its folder.")
	}
}

// canWriteTo reports whether this process may put something into folder, or make the folder when it does not exist.
func canWriteTo(folder string) bool {
	for !exists(folder) {
		parent := filepath.Dir(folder)
		if parent == folder {
			return false
		}
		folder = parent
	}
	probe, err := os.MkdirTemp(folder, ".uloop-")
	return err == nil && os.Remove(probe) == nil
}

// signatureScript writes what Windows says about the signature of a file: the status, who signed it, and an explanation.
// Why in base64: Windows PowerShell writes other characters than ASCII in the code page of the console.
const signatureScript = `$ErrorActionPreference = 'Stop'
$signature = Get-AuthenticodeSignature -LiteralPath $env:ULOOP_PACKAGE
$signer = ''
if ($null -ne $signature.SignerCertificate) { $signer = $signature.SignerCertificate.GetNameInfo('SimpleName', $false) }
$answers = @([string]$signature.Status, [string]$signer, [string]$signature.StatusMessage)
$encoded = $answers | ForEach-Object { [Convert]::ToBase64String([System.Text.Encoding]::UTF8.GetBytes($_)) }
Write-Output ($encoded -join '|')`

// checkWindowsSigner asks Windows who signed the installer.
func checkWindowsSigner(ctx context.Context, packagePath string) error {
	command := exec.CommandContext(ctx, "powershell", "-NoProfile", "-NonInteractive", "-Command", signatureScript)
	command.Env = []string{"ULOOP_PACKAGE=" + packagePath}
	for _, variable := range os.Environ() {
		// Why without it: in a newer PowerShell it names modules that Windows PowerShell cannot load, and the command for
		// signatures is in one of them.
		if name, _, _ := strings.Cut(variable, "="); !strings.EqualFold(name, "PSModulePath") {
			command.Env = append(command.Env, variable)
		}
	}
	command.WaitDelay = outputPatience
	var problems bytes.Buffer
	command.Stderr = &problems
	answer, err := command.Output()
	if err != nil {
		return commandError(string(answer)+problems.String(), err)
	}
	return windowsSignerError(string(answer))
}

// windowsSignerError returns an error unless answer, which is what signatureScript wrote, names Unity as the signer.
func windowsSignerError(answer string) error {
	texts := []string{}
	for _, encoded := range strings.Split(strings.TrimSpace(answer), "|") {
		text, err := base64.StdEncoding.DecodeString(encoded)
		if err != nil {
			return fmt.Errorf("unexpected answer about the signature: %q", answer)
		}
		texts = append(texts, string(text))
	}
	if len(texts) != 3 {
		return fmt.Errorf("unexpected answer about the signature: %q", answer)
	}
	status, signer, explanation := texts[0], texts[1], texts[2]
	switch status {
	case "Valid":
		if unitySignerPattern.MatchString(signer) {
			return nil
		}
		return fmt.Errorf("%w: it was signed by %q", errNotSignedByUnity, signer)
	case "NotSigned", "HashMismatch", "NotTrusted":
		return fmt.Errorf("%w: %s", errNotSignedByUnity, explanation)
	default:
		// Windows did not get to an answer, for example because it could not load a certificate.
		return fmt.Errorf("the signature could not be checked (%s): %s", status, explanation)
	}
}
