package dispatcher

import (
	"io"
	"path/filepath"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"

	"github.com/hatayama/unity-cli-loop/common/clicore"
	"github.com/hatayama/unity-cli-loop/dispatcher/internal/heldfile"
)

func runV3MigrationSkillInstall(projectRoot string, skills []skillDefinition, options skillCommandOptions, stdout io.Writer, stderr io.Writer) int {
	clicore.WriteLine(stdout, "")
	clicore.WriteFormat(stdout, "Installing V3 CLI invocation migration skill (%s)...\n", skillLocationName(options))
	clicore.WriteLine(stdout, "")
	for _, target := range options.targets {
		result, err := installV3MigrationSkillForTarget(skillsInstallRootFor(projectRoot, options), target, skills, options.global, groupManagedSkillsForOptions(options))
		if err != nil {
			clierrors.WriteClassifiedError(stderr, err, clierrors.ErrorContext{ProjectRoot: projectRoot, Command: clicore.SkillsCommandName})
			return 1
		}
		clicore.WriteFormat(stdout, "%s:\n", target.displayName)
		clicore.WriteFormat(stdout, "  Installed: %d\n", result.installed)
		clicore.WriteFormat(stdout, "  Updated: %d\n", result.updated)
		clicore.WriteFormat(stdout, "  Skipped: %d\n", result.skipped)
		baseDir, err := getSkillsBaseDir(skillsInstallRootFor(projectRoot, options), target, options.global)
		if err != nil {
			clierrors.WriteClassifiedError(stderr, err, clierrors.ErrorContext{ProjectRoot: projectRoot, Command: clicore.SkillsCommandName})
			return 1
		}
		clicore.WriteFormat(stdout, "  Location: %s\n\n", baseDir)
	}
	return 0
}

func runV3MigrationSkillUninstall(projectRoot string, options skillCommandOptions, stdout io.Writer, stderr io.Writer) int {
	clicore.WriteLine(stdout, "")
	clicore.WriteFormat(stdout, "Uninstalling V3 CLI invocation migration skill (%s)...\n", skillLocationName(options))
	clicore.WriteLine(stdout, "")
	for _, target := range options.targets {
		grouped := groupManagedSkillsForOptions(options)
		removed, notFound, err := uninstallV3MigrationSkillForTarget(skillsInstallRootFor(projectRoot, options), target, options.global, grouped)
		if err != nil {
			clierrors.WriteClassifiedError(stderr, err, clierrors.ErrorContext{ProjectRoot: projectRoot, Command: clicore.SkillsCommandName})
			return 1
		}
		clicore.WriteFormat(stdout, "%s:\n", target.displayName)
		clicore.WriteFormat(stdout, "  Removed: %d\n", removed)
		clicore.WriteFormat(stdout, "  Not found: %d\n", notFound)
		baseDir, err := getSkillsBaseDir(skillsInstallRootFor(projectRoot, options), target, options.global)
		if err != nil {
			clierrors.WriteClassifiedError(stderr, err, clierrors.ErrorContext{ProjectRoot: projectRoot, Command: clicore.SkillsCommandName})
			return 1
		}
		clicore.WriteFormat(stdout, "  Location: %s\n\n", baseDir)
	}
	return 0
}

func installV3MigrationSkillForTarget(installRoot string, target skillTarget, skills []skillDefinition, global bool, grouped bool) (skillInstallResult, error) {
	result := skillInstallResult{}
	baseDir, err := getSkillsBaseDir(installRoot, target, global)
	if err != nil {
		return skillInstallResult{}, err
	}
	for _, skill := range skills {
		status, err := getSkillStatus(baseDir, skill, grouped)
		if err != nil {
			return skillInstallResult{}, err
		}
		destinationDir := getPreferredSkillDir(baseDir, skill.name, grouped)
		if status != "installed" {
			if err := syncSkillDirectory(skill.sourceDirectory, destinationDir); err != nil {
				return skillInstallResult{}, err
			}
		}
		alternateDir := getPreferredSkillDir(baseDir, skill.name, !grouped)
		if err := heldfile.RemoveAll(alternateDir); err != nil {
			return skillInstallResult{}, err
		}
		if status == "installed" {
			result.skipped++
			continue
		}
		if status == "outdated" {
			result.updated++
			continue
		}
		result.installed++
	}
	return result, nil
}

func uninstallV3MigrationSkillForTarget(installRoot string, target skillTarget, global bool, grouped bool) (int, int, error) {
	removed := 0
	notFound := 0
	baseDir, err := getSkillsBaseDir(installRoot, target, global)
	if err != nil {
		return removed, notFound, err
	}
	removedAny := false
	for _, layoutGrouped := range []bool{grouped, !grouped} {
		destinationDir := getPreferredSkillDir(baseDir, v3MigrationSkillName, layoutGrouped)
		exists, err := removeDirIfExists(destinationDir)
		if err != nil {
			return removed, notFound, err
		}
		if !exists {
			continue
		}
		removeEmptyMigrationSkillParent(baseDir, layoutGrouped)
		removedAny = true
	}

	if !removedAny {
		notFound++
		return removed, notFound, nil
	}
	removed++
	return removed, notFound, nil
}

func removeEmptyMigrationSkillParent(baseDir string, grouped bool) {
	if !grouped {
		return
	}
	_ = removeEmptyDir(filepath.Join(baseDir, managedSkillsDir))
}
