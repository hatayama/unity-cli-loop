// Package editorlog reads from a Unity Editor log how far that Editor came with opening its project.
package editorlog

import (
	"bufio"
	"bytes"
	"errors"
	"io"
	"os"
	"regexp"
	"slices"
)

var (
	safeModeEnteredPrefix  = []byte("Safe Mode: Only loading a subset of assemblies")
	safeModeLeftReason     = []byte("because: Exiting safe mode")
	projectLoadedPrefix    = []byte("[Project] Loading completed")
	compileRequestedPrefix = []byte("[ScriptCompilation] Requested script compilation")
	compileSucceededPrefix = []byte("*** Tundra build success")
	compileFailedPrefix    = []byte("*** Tundra build failed")
	// The errors with which Unity refuses to begin a compile: assemblies that need each other, or, with any text before
	// its path, a file that defines an assembly and cannot be used.
	assemblyCyclePrefix     = []byte("One or more cyclic dependencies detected between assemblies")
	badAssemblyFileSuffixes = [][]byte{[]byte(".asmdef)"), []byte(".asmref)")}

	// compileErrorPattern matches an error of the C# compiler or of an analyzer, with or without a place in a file.
	compileErrorPattern = regexp.MustCompile(`(?:^|: )error [A-Z]+[0-9]+: `)
	// compileErrorWord is in every line the pattern matches. Why both: a log of a long session has millions of lines, and
	// this search is many times faster than the pattern.
	compileErrorWord = []byte("error ")
)

// Progress is how far the Editor that writes a log came with opening its project.
type Progress struct {
	// ProjectLoaded is true once Unity finished loading the project.
	ProjectLoaded bool
	// InSafeMode is true while Unity is in Safe Mode, where it loads no code of packages or of the project.
	InSafeMode bool
	// Compiling is true while a script compile that Unity asked for has no result yet.
	Compiling bool
	// CompileErrors holds the errors of the last script compile, each once and in the order of the log, or those with
	// which Unity refused to begin it. It is empty when that compile succeeded.
	CompileErrors []string
}

// ReadProgress reads the whole log at path, which may still be growing.
func ReadProgress(path string) (Progress, error) {
	file, err := os.Open(path)
	if err != nil {
		return Progress{}, err
	}
	defer func() { _ = file.Close() }()

	reading := progressReading{}
	reader := bufio.NewReader(file)
	continuesLine := false
	for {
		// Why ReadLine: Unity writes whole command lines into the log, and only their beginning is needed to pass over them.
		line, isPrefix, err := reader.ReadLine()
		if errors.Is(err, io.EOF) {
			return reading.progress, nil
		}
		if err != nil {
			return Progress{}, err
		}
		if !continuesLine {
			reading.add(line)
		}
		continuesLine = isPrefix
	}
}

// progressReading takes the lines of a log in order.
type progressReading struct {
	progress Progress
	// errorsOfRunningCompile are the errors seen since the running compile was asked for.
	errorsOfRunningCompile []string
}

// add does not keep line, which the next read overwrites.
func (reading *progressReading) add(line []byte) {
	switch {
	case bytes.HasPrefix(line, projectLoadedPrefix):
		reading.progress.ProjectLoaded = true
		// Unity compiles on the spot while it opens a project, so a request that has no result by now gets none.
		reading.progress.Compiling = false
	case bytes.HasPrefix(line, safeModeEnteredPrefix):
		reading.progress.InSafeMode = true
	case bytes.HasPrefix(line, compileRequestedPrefix):
		reading.progress.Compiling = true
		if bytes.Contains(line, safeModeLeftReason) {
			reading.progress.InSafeMode = false
		}
		// Why here: after a failed compile Unity writes its errors again, and they would count for the next one.
		reading.errorsOfRunningCompile = nil
	case bytes.HasPrefix(line, compileSucceededPrefix):
		// Unity leaves Safe Mode by itself once everything compiles.
		reading.progress.InSafeMode = false
		reading.endCompile(nil)
	case bytes.HasPrefix(line, compileFailedPrefix):
		reading.endCompile(reading.errorsOfRunningCompile)
	case refusesCompile(line):
		reading.addError(string(line))
		// Why here: no result follows such an error.
		reading.progress.Compiling = false
		reading.progress.CompileErrors = reading.errorsOfRunningCompile
	case bytes.Contains(line, compileErrorWord) && compileErrorPattern.Match(line):
		reading.addError(string(line))
	}
}

// refusesCompile reports whether line is an error with which Unity refuses to begin a compile.
func refusesCompile(line []byte) bool {
	return bytes.HasPrefix(line, assemblyCyclePrefix) ||
		slices.ContainsFunc(badAssemblyFileSuffixes, func(suffix []byte) bool { return bytes.HasSuffix(line, suffix) })
}

func (reading *progressReading) addError(compileError string) {
	if !slices.Contains(reading.errorsOfRunningCompile, compileError) {
		reading.errorsOfRunningCompile = append(reading.errorsOfRunningCompile, compileError)
	}
}

func (reading *progressReading) endCompile(compileErrors []string) {
	reading.progress.Compiling = false
	reading.progress.CompileErrors = compileErrors
	reading.errorsOfRunningCompile = nil
}
