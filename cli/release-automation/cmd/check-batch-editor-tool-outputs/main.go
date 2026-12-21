// check-batch-editor-tool-outputs judges what scripts/capture-batch-editor-tool-outputs.sh saved from a batch
// Editor run: every command must have reported the expected state or refused as a batch Editor should, every
// regression harness must have passed, and every capture must show the check scene's marks at the expected size. It
// prints a Markdown report and exits 1 when any step failed.
package main

import (
	"flag"
	"os"
	"runtime"

	"github.com/hatayama/unity-cli-loop/tools/release-automation/internal/automation"
)

func main() {
	outputDir := flag.String("dir", "", "directory the capture script wrote")
	summaryPath := flag.String("summary", "", "file to append the Markdown report to, such as $GITHUB_STEP_SUMMARY")
	platform := flag.String("platform", runtime.GOOS, "operating system the capture ran on, as Go names it")
	flag.Parse()

	os.Exit(automation.RunBatchEditorToolOutputsCheck(os.Stdout, os.Stderr, automation.BatchEditorToolOutputsOptions{
		OutputDir:   *outputDir,
		SummaryPath: *summaryPath,
		Platform:    *platform,
	}))
}
