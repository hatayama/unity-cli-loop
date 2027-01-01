package clicore

import (
	"context"
	"os"
	"path/filepath"
	"time"

	"github.com/hatayama/unity-cli-loop/common/tools"
)

// executeDynamicCodeAvailability answers whether the Editor takes execute-dynamic-code: the project's tool catalog
// lists it, and the project's settings do not turn it off. It reads the catalog again only when the project's
// tools.json changes, and the settings, a small file, every time.
// Why: the readiness wait asks on every poll, and reading the catalog scans every package's skill
// directories, which keeps a share of a core busy for the whole wait on a project with many packages.
// tools.json is what Unity rewrites when its tools change, so an unchanged file means the same answer.
type executeDynamicCodeAvailability struct {
	projectRoot string
	read        func(projectRoot string) bool
	known       bool
	stamp       toolCatalogStamp
	available   bool
}

// toolCatalogStamp is what tells one state of tools.json from another without reading it.
type toolCatalogStamp struct {
	exists  bool
	modTime time.Time
	size    int64
}

func newExecuteDynamicCodeAvailability(projectRoot string, read func(projectRoot string) bool) *executeDynamicCodeAvailability {
	return &executeDynamicCodeAvailability{projectRoot: projectRoot, read: read}
}

func (availability *executeDynamicCodeAvailability) get() bool {
	return !isExecuteDynamicCodeTurnedOff(availability.projectRoot) && availability.isListed()
}

func (availability *executeDynamicCodeAvailability) isListed() bool {
	stamp := readToolCatalogStamp(availability.projectRoot)
	if availability.known && stamp.same(availability.stamp) {
		return availability.available
	}
	availability.available = availability.read(availability.projectRoot)
	availability.stamp = stamp
	availability.known = true
	return availability.available
}

func readToolCatalogStamp(projectRoot string) toolCatalogStamp {
	info, err := os.Stat(filepath.Join(projectRoot, tools.CacheDirectoryName, tools.CacheFileName))
	if err != nil {
		return toolCatalogStamp{}
	}
	return toolCatalogStamp{exists: true, modTime: info.ModTime(), size: info.Size()}
}

func (stamp toolCatalogStamp) same(other toolCatalogStamp) bool {
	return stamp.exists == other.exists && stamp.size == other.size && stamp.modTime.Equal(other.modTime)
}

// newCatalogCachingReadinessProbe returns a probe sequence for one readiness wait on projectRoot that
// reads the tool catalog only when it changes. Where it cannot send C#, it also waits for a running compile or import. Why
// only here: a single look has no second chance, and an Editor that compiles runs all the same.
func newCatalogCachingReadinessProbe(projectRoot string) func(ctx context.Context, projectRoot string) error {
	availability := newExecuteDynamicCodeAvailability(projectRoot, isExecuteDynamicCodeListed)
	return func(ctx context.Context, root string) error {
		runsCode := availability.get()
		if err := probeToolReadinessSequenceWith(ctx, root, runsCode); err != nil || runsCode {
			return err
		}
		return probeEditorHasSettled(ctx, root)
	}
}
