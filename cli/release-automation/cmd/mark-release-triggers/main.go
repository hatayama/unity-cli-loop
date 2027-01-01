// mark-release-triggers stages a marker file in every release that a change to shared release inputs reaches.
package main

import (
	"context"
	"flag"
	"os"

	"github.com/hatayama/unity-cli-loop/tools/release-automation/internal/automation"
)

func main() {
	config := automation.ReleaseTriggerMarkerConfig{}
	flag.StringVar(&config.RepositoryRoot, "repository-root", "", "path to the root of the checkout")
	flag.StringVar(&config.BaseRef, "base", "", "git ref the branch will be merged into")
	flag.BoolVar(&config.CheckOnly, "check", false, "report missing markers instead of staging them")
	flag.Parse()

	os.Exit(automation.RunReleaseTriggerMarker(context.Background(), os.Stdout, os.Stderr, config))
}
