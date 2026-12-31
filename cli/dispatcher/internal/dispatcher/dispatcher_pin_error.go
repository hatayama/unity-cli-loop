package dispatcher

import (
	"os"
	"path/filepath"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/common/product"
)

const errorCodeUloopPackageNotInstalled = "ULOOP_PACKAGE_NOT_INSTALLED"

// dispatcherPinResolutionError explains why it is not known which project runner the project needs. The package tells
// it, so either the project does not have the package, or Unity has not downloaded it yet.
func dispatcherPinResolutionError(projectRoot string, cause error) clierrors.CLIError {
	if manifestLacksUloopPackage(projectRoot) {
		return clierrors.CLIError{
			ErrorCode:   errorCodeUloopPackageNotInstalled,
			Phase:       clierrors.ErrorPhaseProjectResolve,
			Message:     "This Unity project does not contain the uloop package.",
			SafeToRetry: true,
			ProjectRoot: projectRoot,
			NextActions: []string{
				"Run `uloop package install` to add the package to the project.",
				"Then run `uloop launch`, which opens the project, or brings Unity to the front so that it loads the package.",
			},
		}
	}
	return clierrors.CLIError{
		ErrorCode:   clierrors.ErrorCodeInternalError,
		Phase:       clierrors.ErrorPhaseProjectResolve,
		Message:     "Could not resolve the required uloop project runner for this Unity project.",
		Retryable:   true,
		SafeToRetry: true,
		ProjectRoot: projectRoot,
		NextActions: []string{
			"Run `uloop launch` to open the Unity project once, so that " + product.DisplayName + " can write `.uloop/project-runner-pin.json`.",
			"Run the CLI setup from " + product.DisplayName + " Settings if the pin file is still missing.",
		},
		Details: map[string]any{
			"Cause": cause.Error(),
		},
	}
}

// manifestLacksUloopPackage reports whether the project's manifest can be read and does not name the uloop package.
func manifestLacksUloopPackage(projectRoot string) bool {
	content, err := os.ReadFile(filepath.Join(projectRoot, filepath.FromSlash(dispatcherPackagesManifestRelativePath)))
	if err != nil {
		return false
	}
	status, err := inspectPackageManifestStatus(content)
	return err == nil && !status.dependencyInstalled
}
