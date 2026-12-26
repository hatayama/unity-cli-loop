package projectrunner

import (
	"slices"
	"strings"
	"testing"

	"github.com/hatayama/unity-cli-loop/common/clicore"
)

// Verifies a ready Editor with compile errors reports the count and the compile next action, and a clean or
// still-starting Editor reports neither.
func TestStatusReportsCompileErrors(t *testing.T) {
	withErrors := reportFromEditorResponse(editorStatusResponse{HasEditorState: true, CompileErrorCount: 2})
	if withErrors.CompileErrorCount == nil || *withErrors.CompileErrorCount != 2 ||
		!slices.Contains(withErrors.NextActions, clicore.CompileErrorsNote(2)) {
		t.Fatalf("report = %+v", withErrors)
	}

	for name, response := range map[string]editorStatusResponse{
		"clean":    {HasEditorState: true},
		"starting": {HasEditorState: false, CompileErrorCount: 2},
	} {
		report := reportFromEditorResponse(response)
		if report.CompileErrorCount != nil || strings.Contains(strings.Join(report.NextActions, " "), "uloop compile to list") {
			t.Fatalf("%s: report = %+v", name, report)
		}
	}
}
