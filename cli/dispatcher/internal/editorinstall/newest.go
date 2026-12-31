package editorinstall

import (
	"errors"
	"regexp"
	"slices"
	"strconv"
)

// Editor is an installed Unity Editor.
type Editor struct {
	Version        string
	ExecutablePath string
}

// installFolderPattern matches the folders Unity Hub installs Editors to: the version, and on a Mac with both builds of
// one version also the architecture.
var installFolderPattern = regexp.MustCompile(`^(\d+\.\d+\.\d+[a-z]\d+(?:[a-z]\d+)?)(?:-arm64|-x86_64)?$`)

// versionPartsPattern takes a version apart: three numbers, the letter of the release stage and the number within it,
// and the number after the letter that marks a build for one region.
var versionPartsPattern = regexp.MustCompile(`^(\d+)\.(\d+)\.(\d+)([a-z])(\d+)(?:[a-z](\d+))?`)

// FindNewest returns the installed Editor with the highest version, from the places Find looks in. An alpha or a beta
// counts only when no released version is installed. The error is a NotFoundError when there is no Editor at all. It names
// a version only when there is one that is not complete.
func FindNewest() (Editor, error) {
	return thisMachine().findNewest()
}

func (m machine) findNewest() (Editor, error) {
	unfinished := NotFoundError{}
	versions := m.installedVersions()
	slices.SortFunc(versions, func(left string, right string) int { return CompareVersions(right, left) })
	for _, version := range versions {
		// Why ask again: a folder can be left without its Editor, and the version alone does not say which place has it.
		executablePath, err := m.find(version)
		if err == nil {
			return Editor{Version: version, ExecutablePath: executablePath}, nil
		}
		var notFound NotFoundError
		if errors.As(err, &notFound) && notFound.IsUnfinished && !unfinished.IsUnfinished {
			unfinished = notFound
		}
	}
	return Editor{}, unfinished
}

// installedVersions returns the versions that seem to be installed, in no order, some of them more than once.
func (m machine) installedVersions() []string {
	versions := []string{}
	for _, folder := range append(m.defaultFolders(), m.chosenFolder()) {
		if folder == "" {
			continue
		}
		for _, name := range m.list(folder) {
			if match := installFolderPattern.FindStringSubmatch(name); match != nil {
				versions = append(versions, match[1])
			}
		}
	}
	for _, editor := range m.handAddedEditors() {
		versions = append(versions, editor.Version)
	}
	return versions
}

// CompareVersions orders two Unity versions, the older one first, as the functions of the package cmp do. Every alpha and beta comes before every released
// version.
func CompareVersions(left string, right string) int {
	return slices.Compare(versionOrder(left), versionOrder(right))
}

// versionOrder returns numbers that order versions when they are compared one after the other. A text that is not a
// version has none, which puts it before all others.
func versionOrder(version string) []int {
	parts := versionPartsPattern.FindStringSubmatch(version)
	if parts == nil {
		return nil
	}
	// The letters are in the order of the stages: a, b, f and p.
	stage := int(parts[4][0])
	released := 0
	if stage > int('b') {
		released = 1
	}
	order := []int{released}
	for _, number := range []string{parts[1], parts[2], parts[3]} {
		order = append(order, atoiOrZero(number))
	}
	return append(order, stage, atoiOrZero(parts[5]), atoiOrZero(parts[6]))
}

func atoiOrZero(digits string) int {
	number, err := strconv.Atoi(digits)
	if err != nil {
		return 0
	}
	return number
}
