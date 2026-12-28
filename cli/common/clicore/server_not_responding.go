package clicore

import (
	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/common/project"
	"github.com/hatayama/unity-cli-loop/common/unityprocess"
)

// NewUnityServerNotRespondingError describes a project whose Editor runs as process while its server does not answer.
func NewUnityServerNotRespondingError(
	projectRoot string,
	endpoint string,
	cause error,
	process unityprocess.UnityProcess,
) clierrors.UnityServerNotRespondingError {
	err := clierrors.UnityServerNotRespondingError{ProjectRoot: projectRoot, Endpoint: endpoint, Cause: cause}
	if process.ForeignBatch {
		err.ForeignBatchPid = process.Pid
	}
	return err
}

func resolveProjectEndpointAddress(projectRoot string) string {
	connection, err := project.ResolveConnection(projectRoot, projectRoot)
	if err != nil {
		return ""
	}
	return connection.Endpoint.Address
}
