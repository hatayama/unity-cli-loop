package editorsetup

import (
	"context"
	"encoding/base64"
	"errors"
	"fmt"
	"os"
	"path/filepath"
	"slices"
	"strings"
)

// windowsExecutable is where an Editor's folder has its executable on Windows.
var windowsExecutable = filepath.Join("Editor", "Unity.exe")

// unitySigners are the companies of the Unity group that have signed Editors. The second one did so before 2024.
var unitySigners = []string{"Unity Technologies SF", "Unity Technologies ApS"}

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

// put has the installer write the Editor to its place. The note names the Editor while it is not complete, also when this
// process ends before the installer does.
func (i *installing) put(ctx context.Context, place place, wanted release, report func(string)) (string, error) {
	report("Installing Unity " + wanted.version + ". Confirm the dialog if Windows asks...")
	needsAdministrator := !canWriteTo(filepath.Dir(place.target))
	// Why here: from the next step on nobody can stop the installer, and the dialog of Windows would come up for a caller
	// who has stopped already.
	if err := ctx.Err(); err != nil {
		return "", err
	}
	if err := os.WriteFile(place.modulesPath(), wanted.modules, 0o644); err != nil {
		return "", err
	}
	if err := place.note().Add(place.target); err != nil {
		return "", err
	}
	// Why no quotes: this installer takes everything behind /D= as the folder, spaces and quotes included.
	runErr := i.run(ctx, place.packagePath(), "/S /D="+place.target, needsAdministrator)
	switch {
	case errors.Is(runErr, errInstallerGoesOn):
		return "", installerGoesOnError(wanted.version, ctx.Err())
	case place.isTaken() && runErr == nil:
		return "", nil
	case place.isTaken():
		return fmt.Sprintf("Unity's installer reported a problem at its end, although all files are there: %v. "+
			"If this Editor does not work, install it anew with Unity Hub (https://unity.com/download).", runErr), nil
	case errors.Is(runErr, errNotConfirmed):
		return "", errors.Join(notConfirmedError(wanted.version), place.forgetMissing())
	default:
		return "", errors.Join(installerFailedError(wanted.version, runErr), place.forgetMissing())
	}
}

// canWriteTo reports whether this process may put something into folder, or make the folder when it does not exist.
func canWriteTo(folder string) bool {
	probe, err := os.MkdirTemp(existingParent(folder), ".uloop-")
	return err == nil && os.Remove(probe) == nil
}

const packageVariable = "ULOOP_PACKAGE"

// signatureEnvironment is what the program that checks the signature of the package gets as its environment.
func signatureEnvironment(environment []string, packagePath string) []string {
	kept := []string{}
	for _, variable := range environment {
		// Why without the first one: in a newer PowerShell it names modules that Windows PowerShell cannot load, and the
		// command for signatures is in one of them. Why without the second: another file would be checked than is started.
		name, _, _ := strings.Cut(variable, "=")
		if !strings.EqualFold(name, "PSModulePath") && !strings.EqualFold(name, packageVariable) {
			kept = append(kept, variable)
		}
	}
	return append(kept, packageVariable+"="+packagePath)
}

// These are what signatureScript answers when the signature is good and its certificate is not, or may not be. The other
// answers are words of PowerShell.
const (
	revokedStatus           = "Revoked"
	revocationUnknownStatus = "RevocationUnknown"
)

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
		if slices.Contains(unitySigners, signer) {
			return nil
		}
		return fmt.Errorf("%w: it was signed by %q", errNotSignedByUnity, signer)
	case revokedStatus:
		return fmt.Errorf("%w: %s", errRevoked, explanation)
	case revocationUnknownStatus:
		return fmt.Errorf("%w: %s", errRevocationUnknown, explanation)
	case "NotSigned", "HashMismatch", "NotTrusted":
		return fmt.Errorf("%w: %s", errNotSignedByUnity, explanation)
	default:
		// Windows did not get to an answer, for example because it could not load a certificate.
		return fmt.Errorf("the signature could not be checked (%s): %s", status, explanation)
	}
}
