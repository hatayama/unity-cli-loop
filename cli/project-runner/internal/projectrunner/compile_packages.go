package projectrunner

import (
	"encoding/json"
	"strings"
)

const (
	// Unity ended the request with the domain reload that loading edited packages caused, before the
	// request compiled anything.
	compileInterruptedByPackageLoadErrorCode = "COMPILE_INTERRUPTED_BY_PACKAGE_LOAD"
	// Starts the last sentence of a compile's Message when Unity loaded edited packages for it.
	loadedPackagesSentencePrefix = "Packages loaded before this compile: "
)

func isCompileInterruptedByPackageLoad(raw []byte) bool {
	return compileResultErrorCode(raw) == compileInterruptedByPackageLoadErrorCode
}

// extractCompileNoteDetails returns what run-tests repeats from the compile it ran first: its Warning
// and which packages Unity loaded for it. The rest of the compile's Message is about the compile alone.
func extractCompileNoteDetails(raw json.RawMessage) string {
	warning := extractCompileStringField(raw, "Warning")
	message := extractCompileStringField(raw, "Message")
	start := strings.Index(message, loadedPackagesSentencePrefix)
	if start < 0 {
		return warning
	}
	return strings.TrimSpace(warning + " " + message[start:])
}
