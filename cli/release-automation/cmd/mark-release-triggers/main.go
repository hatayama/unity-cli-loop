// mark-release-triggers stages a marker file in every release that a change to shared release inputs reaches.
package main

import (
	"context"
	"flag"
	"os"

	"github.com/hatayama/unity-cli-loop/tools/release-automation/internal/automation"
)

func main() {
	repositoryRoot := flag.String("repository-root", "", "path to the root of the checkout")
	baseRef := flag.String("base", "", "git ref the branch started from")
	flag.Parse()

	os.Exit(automation.RunReleaseTriggerMarker(
		context.Background(),
		os.Stdout,
		os.Stderr,
		*repositoryRoot,
		*baseRef))
}
