package clierrors

import "fmt"

// editorStateCompileOperationName is the running-tool name the Editor-state guard reports for a
// script compile, as opposed to the compile tool, which reports "compile".
const editorStateCompileOperationName = "unity-compile"

// heldCompileBusyNextActions replaces the default wait-and-retry pair, which would never succeed:
// the compile it waits for does not run until Play Mode ends.
var heldCompileBusyNextActions = []string{
	"Unity holds a script compile until Play Mode ends, because Script Changes While Playing is set to Recompile After Finished Playing, so this busy state does not clear on its own.",
	"Run `uloop control-play-mode --action Stop` to leave Play Mode; the compile and the domain reload then run.",
	"Run the command once more after the compile finishes.",
}

// isCompileHeldUntilPlayModeEnds reports an Editor-state compile busy whose compile Unity holds until
// Play Mode ends. Why the running-tool name too: an asset-update busy carries the same flag when a
// held compile coexists with an import, and its own guidance still applies there.
func isCompileHeldUntilPlayModeEnds(data serverBusyErrorData) bool {
	return data.RunningToolName == editorStateCompileOperationName &&
		optionalTrueBool(data.IsCompileHeldUntilPlayModeEnds)
}

func heldCompileBusyMessage(requestedToolName string) string {
	return fmt.Sprintf(
		"'%s' was not executed because Unity holds a script compile until Play Mode ends (Script Changes While Playing is set to Recompile After Finished Playing), so waiting does not help. Leave Play Mode with `uloop control-play-mode --action Stop`, then run the command once more.",
		requestedToolName)
}
