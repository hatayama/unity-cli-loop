package clicore

import (
	"context"
	"encoding/json"
	"errors"

	"github.com/hatayama/unity-cli-loop/common/clicontract"
	"github.com/hatayama/unity-cli-loop/common/project"
	"github.com/hatayama/unity-cli-loop/common/unityipc"
)

var errEditorCompilesOrImports = errors.New("the Editor answers, but is compiling scripts or importing assets")

// probeEditorHasSettled fails while the Editor compiles or imports. Why: an Editor refuses C# during that time, but it
// answers its version, so a wait that cannot send C# would end before the script reload it waits for. Why not for a
// compile that Unity holds until Play Mode ends: it does not start by itself.
func probeEditorHasSettled(ctx context.Context, projectRoot string) error {
	probeContext, cancel := context.WithTimeout(ctx, ToolReadinessProbeTimeout)
	defer cancel()

	connection, err := project.ResolveConnection(projectRoot, projectRoot)
	if err != nil {
		return err
	}
	raw, err := unityipc.NewClient(connection, clicontract.ProjectRunnerVersion()).Send(probeContext, "get-editor-status", map[string]any{})
	var refused *unityipc.RPCError
	if errors.As(err, &refused) {
		// A package that predates the command: its version is all it can tell.
		return nil
	}
	if err != nil {
		return err
	}
	var status struct {
		IsCompiling                    bool `json:"IsCompiling"`
		IsCompileHeldUntilPlayModeEnds bool `json:"IsCompileHeldUntilPlayModeEnds"`
		IsUpdating                     bool `json:"IsUpdating"`
	}
	if err := json.Unmarshal(raw, &status); err != nil {
		return err
	}
	if status.IsUpdating || (status.IsCompiling && !status.IsCompileHeldUntilPlayModeEnds) {
		return errEditorCompilesOrImports
	}
	return nil
}
