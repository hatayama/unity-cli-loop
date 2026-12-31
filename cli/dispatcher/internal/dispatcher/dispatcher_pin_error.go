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
	details := map[string]any{"Cause": cause.Error()}
	if lacksUloopPackage(projectRoot) {
		return clierrors.CLIError{
			ErrorCode:   errorCodeUloopPackageNotInstalled,
			Phase:       clierrors.ErrorPhaseProjectResolve,
			Message:     "This Unity project does not contain the uloop package.",
			SafeToRetry: true,
			ProjectRoot: projectRoot,
			NextActions: []string{
				"In " + projectRoot + ", run `uloop package install` to add the package.",
				"Then run `uloop launch` there, which opens the project, or brings Unity to the front so that it loads the package.",
			},
			Details: details,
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
		Details: details,
	}
}

// lacksUloopPackage reports whether the project certainly does not have the uloop package: its manifest can be read and
// does not name it, and it is not one of the packages that lie in the project itself, which no manifest names.
func lacksUloopPackage(projectRoot string) bool {
	content, err := os.ReadFile(filepath.Join(projectRoot, filepath.FromSlash(dispatcherPackagesManifestRelativePath)))
	if err != nil {
		return false
	}
	status, err := inspectPackageManifestStatus(content)
	return err == nil && !status.dependencyInstalled && !embedsUloopPackage(projectRoot)
}

func embedsUloopPackage(projectRoot string) bool {
	packagesFolder := filepath.Join(projectRoot, dispatcherPackagesRelativePath)
	entries, _ := os.ReadDir(packagesFolder)
	for _, entry := range entries {
		info, err := readDispatcherPackageInfo(filepath.Join(packagesFolder, entry.Name(), dispatcherPackageJSONFileName))
		if err == nil && info.Name == dispatcherUnityPackageName {
			return true
		}
	}
	return false
}
