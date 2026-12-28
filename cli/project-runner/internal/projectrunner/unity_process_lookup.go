package projectrunner

import (
	"github.com/hatayama/unity-cli-loop/common/clicore"
	"github.com/hatayama/unity-cli-loop/common/unityipc"
	"github.com/hatayama/unity-cli-loop/common/unityprocess"
)

// unityProcessLookup is the lookup every default dependency set uses to find this project's Editor.
// Why a package variable: whole-command tests drive a scripted server through the default
// dependencies, and they must be able to say that an Editor process stands behind it. The tests of
// this package are not parallel. Why the definitive lookup: its callers conclude from a nil result that
// Unity is not running. Why any Editor: they only talk to it, so a batch Editor another tool started counts.
var unityProcessLookup = unityprocess.FindAnyRunningUnityProcessDefinitively

// newUnityExitWatch creates the exit watch for one wait on the connection, using the default Editor
// process lookup and the real clock.
func newUnityExitWatch(connection unityipc.Connection) *clicore.UnityExitWatch {
	return clicore.NewUnityExitWatch(connection.ProjectRoot, connection.Endpoint.Address, unityProcessLookup, nil)
}
