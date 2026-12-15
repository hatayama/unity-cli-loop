package main

import (
	"context"
	"os"

	"github.com/hatayama/unity-cli-loop/project-runner/internal/projectrunner"
)

func main() {
	ctx, stop := projectrunner.NotifyInterrupt(context.Background())
	defer stop()
	os.Exit(projectrunner.RunProjectLocal(ctx, os.Args[1:], os.Stdout, os.Stderr))
}
