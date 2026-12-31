package clicore

import "github.com/hatayama/unity-cli-loop/common/product"

const (
	LaunchCommandName               = "launch"
	CreateProjectCommandName        = "create-project"
	CompileCheckCommandName         = "compile-check"
	VerifyProjectCommandName        = "verify-project"
	InstallCommandName              = "install"
	UpdateCommandName               = "update"
	UninstallCommandName            = "uninstall"
	VersionCommandName              = "version"
	SkillsCommandName               = "skills"
	PackageCommandName              = "package"
	CompileCommandName              = "compile"
	ExecuteDynamicCodeCommandName   = "execute-dynamic-code"
	PausePointAwaitCommandName      = "await-pause-point"
	PausePointStatusUserCommandName = "pause-point-status"
	SetCodeOptimizationCommandName  = "set-code-optimization"
	StatusCommandName               = "status"
	CancelCommandName               = "cancel"
	GetDialogsCommandName           = "get-dialogs"
	PressDialogButtonCommandName    = "press-dialog-button"
	RunTestsCommandName             = "run-tests"
)

type NativeCommandEntry struct {
	Name        string
	Description string
	Owner       CommandOwner
	// Hidden keeps a command routable while leaving it out of help, `list --names`, and completion.
	Hidden bool
}

type CommandOwner string

const (
	DispatcherOwned CommandOwner = "dispatcher"
	RunnerOwned     CommandOwner = "runner"
)

var NativeCommands = []NativeCommandEntry{
	{Name: LaunchCommandName, Description: "Open this Unity project with the matching Editor version", Owner: DispatcherOwned},
	{Name: CreateProjectCommandName, Description: "Create a Unity project that is ready for uloop, and open it", Owner: DispatcherOwned},
	// Why compile-check is hidden: its place beside `uloop compile` is not settled, so it stays
	// runnable for development while nothing user-facing advertises it (ADR 0018, amendment).
	{Name: CompileCheckCommandName, Description: "Compile changed assemblies with the Editor's bundled C# compiler without launching Unity", Owner: DispatcherOwned, Hidden: true},
	// Why verify-project is hidden: Unity's official CLI already covers these project-file checks,
	// so this project does not need to offer its own.
	{Name: VerifyProjectCommandName, Description: "Check .meta files, GUIDs, merge conflict markers, and Packages/manifest.json without Unity", Owner: DispatcherOwned, Hidden: true},
	{Name: "list", Description: "Show Unity tools currently exposed by the Editor", Owner: RunnerOwned},
	{Name: "sync", Description: "Refresh .uloop/tools.json from the running Editor", Owner: RunnerOwned},
	{Name: "focus-window", Description: "Bring the Unity Editor window to the foreground", Owner: RunnerOwned},
	{Name: PausePointAwaitCommandName, Description: "Wait until a named UloopPausePoint.Pause marker pauses Unity", Owner: RunnerOwned},
	{Name: PausePointStatusUserCommandName, Description: "Show one pause point marker's state, or list all registered markers when no target is given", Owner: RunnerOwned},
	{Name: SetCodeOptimizationCommandName, Description: "Switch Unity's Code Optimization to Debug for this session or, with approval, as the machine-wide startup default", Owner: RunnerOwned},
	{Name: StatusCommandName, Description: "Report whether the Unity Editor for this project can take a command now, without changing anything", Owner: RunnerOwned},
	{Name: CancelCommandName, Description: "Cancel the tool the Unity Editor for this project is running now", Owner: RunnerOwned},
	{Name: GetDialogsCommandName, Description: "List the modal dialogs that block the Unity Editor for this project", Owner: RunnerOwned},
	{Name: PressDialogButtonCommandName, Description: "Press a button in the modal dialog that blocks the Unity Editor for this project", Owner: RunnerOwned},
	{Name: SkillsCommandName, Description: "List, install, or uninstall agent skills", Owner: DispatcherOwned},
	{Name: PackageCommandName, Description: "Install or inspect the " + product.DisplayName + " package in a project", Owner: DispatcherOwned},
	{Name: InstallCommandName, Description: "Configure the global uloop dispatcher binary", Owner: DispatcherOwned},
	{Name: UpdateCommandName, Description: "Update the global uloop dispatcher binary", Owner: DispatcherOwned},
	{Name: UninstallCommandName, Description: "Remove the global uloop dispatcher binary", Owner: DispatcherOwned},
	{Name: VersionCommandName, Description: "Show the installed uloop version", Owner: DispatcherOwned},
}

// IsDispatcherOwnedCommandName reports whether a native command belongs to the
// global dispatcher's process. This is the single source of truth for the
// dispatcher/runner command split: the dispatcher handles these in-process, and
// the project runner must reject them instead of executing them.
func IsDispatcherOwnedCommandName(command string) bool {
	owner, ok := NativeCommandOwner(command)
	return ok && owner == DispatcherOwned
}

func IsRunnerOwnedCommandName(command string) bool {
	owner, ok := NativeCommandOwner(command)
	return ok && owner == RunnerOwned
}

func NativeCommandOwner(command string) (CommandOwner, bool) {
	entry, ok := NativeCommand(command)
	if !ok {
		return "", false
	}
	return entry.Owner, true
}

func NativeCommand(command string) (NativeCommandEntry, bool) {
	for _, entry := range NativeCommands {
		if entry.Name == command {
			return entry, true
		}
	}
	return NativeCommandEntry{}, false
}

// VisibleNativeCommands lists the native commands shown to users, in registry order.
func VisibleNativeCommands() []NativeCommandEntry {
	entries := make([]NativeCommandEntry, 0, len(NativeCommands))
	for _, entry := range NativeCommands {
		if entry.Hidden {
			continue
		}
		entries = append(entries, entry)
	}
	return entries
}

func NativeCommandNamesForCompletion() []string {
	visible := VisibleNativeCommands()
	names := make([]string, 0, len(visible))
	for _, command := range visible {
		names = append(names, command.Name)
	}
	return names
}
