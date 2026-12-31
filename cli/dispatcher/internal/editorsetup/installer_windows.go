//go:build windows

package editorsetup

import (
	"bytes"
	"context"
	"errors"
	"fmt"
	"os"
	"os/exec"
	"path/filepath"
	"runtime"
	"strings"
	"time"
	"unsafe"

	"golang.org/x/sys/windows"
)

const (
	// The names are those of the Windows headers.
	seeMaskNoCloseProcess = 0x00000040
	seeMaskNoAsync        = 0x00000100
	seeMaskFlagNoUI       = 0x00000400

	// interruptionPause is how long an interruption can go unnoticed while a program runs.
	interruptionPause = 200 * time.Millisecond
)

var procShellExecuteEx = windows.NewLazySystemDLL("shell32.dll").NewProc("ShellExecuteExW")

// shellExecuteInfo is SHELLEXECUTEINFOW.
type shellExecuteInfo struct {
	size         uint32
	mask         uint32
	window       windows.HWND
	verb         *uint16
	file         *uint16
	parameters   *uint16
	directory    *uint16
	show         int32
	instance     windows.Handle
	idList       uintptr
	class        *uint16
	classKey     windows.Handle
	hotKey       uint32
	icon         windows.Handle
	startProcess windows.Handle
}

// runInstaller is installing.run for real programs.
func runInstaller(ctx context.Context, programPath string, arguments string, asAdministrator bool) error {
	process, err := startProgram(programPath, arguments, asAdministrator)
	if errors.Is(err, windows.ERROR_CANCELLED) {
		return errNotConfirmed
	}
	if err != nil {
		return fmt.Errorf("start the installer: %w", err)
	}
	defer func() { _ = windows.CloseHandle(process) }()
	for {
		event, err := windows.WaitForSingleObject(process, uint32(interruptionPause.Milliseconds()))
		if err != nil {
			return fmt.Errorf("wait for the installer: %w", err)
		}
		if event == windows.WAIT_OBJECT_0 {
			return exitError(process)
		}
		if ctx.Err() != nil {
			// Why it is left alone: this process may not stop one with more rights, and half an Editor would stay.
			return errInstallerGoesOn
		}
	}
}

func exitError(process windows.Handle) error {
	var code uint32
	if err := windows.GetExitCodeProcess(process, &code); err != nil {
		return fmt.Errorf("read how the installer ended: %w", err)
	}
	if code != 0 {
		return installerExitError{code: code}
	}
	return nil
}

// startProgram starts a program the way Explorer does. Why not with os/exec: that cannot start a program that needs
// administrator rights, because only this way Windows asks the user for them.
func startProgram(programPath string, arguments string, asAdministrator bool) (windows.Handle, error) {
	// Why: Windows wants COM on the thread that starts a program this way, and COM belongs to a thread.
	runtime.LockOSThread()
	defer runtime.UnlockOSThread()
	const alreadyInitialized = windows.Errno(windows.S_FALSE)
	if err := windows.CoInitializeEx(0, windows.COINIT_APARTMENTTHREADED|windows.COINIT_DISABLE_OLE1DDE); err == nil || errors.Is(err, alreadyInitialized) {
		defer windows.CoUninitialize()
	}

	// Why the folder of Windows: the program would keep the current one, and also loads libraries from there.
	directory, err := windows.GetSystemDirectory()
	if err != nil {
		return 0, err
	}
	info := shellExecuteInfo{
		mask: seeMaskNoCloseProcess | seeMaskNoAsync | seeMaskFlagNoUI,
		// Why: without the window that the user has in front, the dialog can stay a blinking button in the taskbar.
		window: windows.GetForegroundWindow(),
		show:   windows.SW_SHOWNORMAL,
	}
	info.size = uint32(unsafe.Sizeof(info))
	if info.file, err = windows.UTF16PtrFromString(programPath); err != nil {
		return 0, err
	}
	if info.parameters, err = windows.UTF16PtrFromString(arguments); err != nil {
		return 0, err
	}
	if info.directory, err = windows.UTF16PtrFromString(directory); err != nil {
		return 0, err
	}
	if asAdministrator {
		info.verb = windows.StringToUTF16Ptr("runas")
	}
	if isStarted, _, callErr := procShellExecuteEx.Call(uintptr(unsafe.Pointer(&info))); isStarted == 0 {
		return 0, callErr
	}
	if info.startProcess == 0 {
		return 0, errors.New("windows started the program without saying which process it is")
	}
	return info.startProcess, nil
}

// isRunning reports whether the program at path is running: Windows lets nobody write to the file of such a program.
func isRunning(programPath string) bool {
	file, err := os.OpenFile(programPath, os.O_WRONLY, 0)
	if err == nil {
		_ = file.Close()
	}
	return errors.Is(err, windows.ERROR_SHARING_VIOLATION)
}

// openUnchangeable opens the file at path so that nobody can write to it, rename it or delete it until it is closed.
func openUnchangeable(path string) (*os.File, error) {
	name, err := windows.UTF16PtrFromString(path)
	if err != nil {
		return nil, err
	}
	handle, err := windows.CreateFile(
		name, windows.GENERIC_READ, windows.FILE_SHARE_READ, nil, windows.OPEN_EXISTING, windows.FILE_ATTRIBUTE_NORMAL, 0)
	if err != nil {
		return nil, &os.PathError{Op: "open", Path: path, Err: err}
	}
	return os.NewFile(uintptr(handle), path), nil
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
	directory, err := windows.GetSystemDirectory()
	if err != nil {
		return err
	}
	// Why the full path: this program decides which file gets administrator rights, and PATH could lead to another one.
	program := filepath.Join(directory, "WindowsPowerShell", "v1.0", "powershell.exe")
	command := exec.CommandContext(ctx, program, "-NoProfile", "-NonInteractive", "-Command", signatureScript)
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
