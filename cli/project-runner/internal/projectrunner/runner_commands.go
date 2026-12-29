package projectrunner

import (
	"context"
	"io"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	"github.com/hatayama/unity-cli-loop/common/project"
	"github.com/hatayama/unity-cli-loop/common/tooldocs"
	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

func runResolvedProjectCommand(
	ctx context.Context,
	connection unityipc.Connection,
	command string,
	commandArgs []string,
	startPath string,
	stdout io.Writer,
	stderr io.Writer,
) int {
	if isNativeCommandDisabled(connection, command) {
		clierrors.WriteErrorEnvelope(stderr, nativeToolDisabledError(connection.ProjectRoot, command))
		return 1
	}
	switch command {
	case "list":
		return runList(ctx, connection, commandArgs, stdout, stderr)
	case "sync":
		return runSync(ctx, connection, stdout, stderr)
	case "focus-window":
		return clicore.RunFocusWindow(ctx, connection.ProjectRoot, stdout, stderr)
	case clicore.PausePointAwaitCommandName:
		return runWaitForPausePointCommand(ctx, connection, commandArgs, startPath, stdout, stderr)
	case clicore.PausePointStatusUserCommandName:
		return runPausePointStatusCommand(ctx, connection, commandArgs, stdout, stderr)
	case clicore.SetCodeOptimizationCommandName:
		return runSetCodeOptimizationCommand(ctx, connection, commandArgs, stdout, stderr)
	case clicore.StatusCommandName:
		return runStatusCommand(ctx, connection, commandArgs, stdout, stderr)
	case clicore.CancelCommandName:
		return runCancelCommand(ctx, connection, commandArgs, stdout, stderr)
	case clicore.GetDialogsCommandName:
		return runGetDialogsCommand(ctx, connection, commandArgs, stdout, stderr)
	case clicore.PressDialogButtonCommandName:
		return runPressDialogButtonCommand(ctx, connection, commandArgs, stdout, stderr)
	case pausePointEnableCommandName:
		return runEnablePausePointCommand(ctx, connection, commandArgs, startPath, stdout, stderr)
	default:
		return runSchemaToolCommand(ctx, connection, command, commandArgs, startPath, stdout, stderr)
	}
}

// runSchemaToolCommand runs a tool the Unity schema describes. record-video, profile and screenshot first take
// out their CLI-only flags, which drive what happens around the plain tool call.
func runSchemaToolCommand(
	ctx context.Context,
	connection unityipc.Connection,
	command string,
	commandArgs []string,
	startPath string,
	stdout io.Writer,
	stderr io.Writer,
) int {
	switch command {
	case tooldocs.RecordVideoCommandName:
		return runRecordVideoCommand(ctx, connection, commandArgs, startPath, stdout, stderr)
	case tooldocs.ProfileCommandName:
		return runProfileCommand(ctx, connection, commandArgs, startPath, stdout, stderr)
	case tooldocs.ScreenshotCommandName:
		return runScreenshotCommand(ctx, connection, commandArgs, startPath, stdout, stderr)
	default:
		return runDynamicProjectTool(ctx, connection, command, commandArgs, startPath, stdout, stderr)
	}
}

// isNativeCommandDisabled reports whether command is a native command whose tool the project's
// tool settings turn off.
func isNativeCommandDisabled(connection unityipc.Connection, command string) bool {
	settingsToolName, isSettingsManaged := settingsToolNameForNativeCommand(command)
	return isSettingsManaged &&
		clicore.IsToolDisabledByToolSettings(settingsToolName, clicore.LoadDisabledTools(connection.ProjectRoot))
}

func runDynamicProjectTool(
	ctx context.Context,
	connection unityipc.Connection,
	command string,
	commandArgs []string,
	startPath string,
	stdout io.Writer,
	stderr io.Writer,
) int {
	if command == clicore.RunTestsCommandName {
		return runTestsWithImplicitCompile(ctx, connection, commandArgs, startPath, stdout, stderr)
	}
	return runDynamicProjectToolWithCompileNote(ctx, connection, command, commandArgs, startPath, stdout, stderr, "")
}

// runDynamicProjectToolWithCompileNote runs a tool of the Unity schema, and adds compileNote to its answer unless that
// is empty.
func runDynamicProjectToolWithCompileNote(
	ctx context.Context,
	connection unityipc.Connection,
	command string,
	commandArgs []string,
	startPath string,
	stdout io.Writer,
	stderr io.Writer,
	compileNote string,
) int {
	params, ok := resolveDynamicToolParams(connection, command, commandArgs, startPath, stderr)
	if !ok {
		return 1
	}
	if compileNote == "" {
		return runTool(ctx, connection, command, params, stdout, stderr)
	}

	result := runToolExecution(ctx, connection, command, params, stderr)
	if len(result.result) == 0 {
		return result.exitCode
	}
	withCompileNote, err := injectRunTestsCompileNote(result.result, compileNote)
	if err != nil {
		writeRunTestsCompileNoteError(stderr, connection, err)
		return 1
	}
	clicore.WriteJSON(stdout, withCompileNote)
	return result.exitCode
}

// resolveDynamicToolParams finds the schema-driven tool for command and builds the params Unity
// receives, writing any failure to stderr in the envelope a plain tool call reports.
func resolveDynamicToolParams(
	connection unityipc.Connection,
	command string,
	commandArgs []string,
	startPath string,
	stderr io.Writer,
) (map[string]any, bool) {
	tool, cache, ok, err := clicore.FindToolForCommand(connection.ProjectRoot, command)
	if err != nil {
		clierrors.WriteClassifiedError(stderr, err, clierrors.ErrorContext{ProjectRoot: connection.ProjectRoot, Command: command})
		return nil, false
	}
	if !ok {
		clierrors.WriteErrorEnvelope(stderr, clicore.UnknownCommandError(command, cache, clierrors.ErrorContext{
			ProjectRoot: connection.ProjectRoot,
			Command:     command,
		}))
		return nil, false
	}

	params, nestedProjectPath, ok := prepareDynamicToolParams(
		command,
		commandArgs,
		tool,
		connection,
		startPath,
		stderr,
	)
	if !ok {
		return nil, false
	}
	if nestedProjectPath != "" && nestedProjectPath != connection.ProjectRoot {
		clierrors.WriteErrorEnvelope(stderr, (&clierrors.ArgumentError{
			Message:      "--project-path must target the same Unity project for this command",
			Option:       "--project-path",
			ExpectedType: "path",
			Command:      command,
			NextActions:  []string{"Use one `--project-path <path>` value for the target Unity project."},
		}).ToCLIError(clierrors.ErrorContext{ProjectRoot: connection.ProjectRoot, Command: command}))
		return nil, false
	}
	return params, true
}

func prepareDynamicToolParams(
	command string,
	commandArgs []string,
	tool clicore.ToolDefinition,
	connection unityipc.Connection,
	startPath string,
	stderr io.Writer,
) (map[string]any, string, bool) {
	commandArgs, dynamicCodeFilePath, err := extractDynamicCodeFileFlag(command, commandArgs)
	if err != nil {
		clierrors.WriteClassifiedError(stderr, err, clierrors.ErrorContext{
			ProjectRoot: connection.ProjectRoot,
			Command:     command,
		})
		return nil, "", false
	}
	commandArgs, pausePointClearID, err := extractPausePointClearFileLineFlags(command, commandArgs)
	if err != nil {
		clierrors.WriteClassifiedError(stderr, err, clierrors.ErrorContext{
			ProjectRoot: connection.ProjectRoot,
			Command:     command,
		})
		return nil, "", false
	}

	params, nestedProjectPath, err := buildToolParams(commandArgs, tool)
	if err != nil {
		clierrors.WriteClassifiedError(stderr, err, clierrors.ErrorContext{
			ProjectRoot: connection.ProjectRoot,
			Command:     command,
		})
		return nil, "", false
	}
	if err := applyDynamicCodeFileParam(params, dynamicCodeFilePath); err != nil {
		clierrors.WriteClassifiedError(stderr, err, clierrors.ErrorContext{
			ProjectRoot: connection.ProjectRoot,
			Command:     command,
		})
		return nil, "", false
	}
	if err := applyPausePointClearFileLineID(params, pausePointClearID); err != nil {
		clierrors.WriteClassifiedError(stderr, err, clierrors.ErrorContext{
			ProjectRoot: connection.ProjectRoot,
			Command:     command,
		})
		return nil, "", false
	}
	if nestedProjectPath == "" {
		return params, "", true
	}
	nestedConnection, err := project.ResolveConnection(startPath, nestedProjectPath)
	if err != nil {
		clierrors.WriteClassifiedError(stderr, err, clierrors.ErrorContext{
			ProjectRoot: connection.ProjectRoot,
			Command:     command,
		})
		return nil, "", false
	}
	return params, nestedConnection.ProjectRoot, true
}
