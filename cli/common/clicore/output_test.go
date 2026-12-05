package clicore

import (
	"bytes"
	"strings"
	"testing"
)

// Tests that WriteJSON keeps integers above float64 precision intact instead of
// rewriting them in scientific notation.
func TestWriteJSONPreservesLargeIntegerPrecision(t *testing.T) {
	var stdout bytes.Buffer

	WriteJSON(&stdout, []byte(`{"id":9007199254740993,"timestamp":1751443200000123456}`))

	output := stdout.String()
	for _, expected := range []string{"9007199254740993", "1751443200000123456"} {
		if !strings.Contains(output, expected) {
			t.Fatalf("WriteJSON corrupted large integer %q:\n%s", expected, output)
		}
	}
}

// Tests that WriteJSON prints indented JSON on one line when stdout is not a terminal.
func TestWriteJSONCompactsForNonTerminal(t *testing.T) {
	var stdout bytes.Buffer

	WriteJSON(&stdout, []byte("{\n  \"result\": {\n    \"success\": true\n  }\n}"))

	if stdout.String() != "{\"result\":{\"success\":true}}\n" {
		t.Fatalf("WriteJSON did not compact JSON for a non-terminal writer:\n%q", stdout.String())
	}
}

// Tests that WriteJSON falls back to raw output when the payload is not valid JSON.
func TestWriteJSONFallsBackToRawOutputForInvalidJSON(t *testing.T) {
	var stdout bytes.Buffer

	WriteJSON(&stdout, []byte("not-json"))

	if stdout.String() != "not-json\n" {
		t.Fatalf("WriteJSON fallback mismatch: %q", stdout.String())
	}
}

// Verifies that WriteFormat writes the formatted text without adding a newline.
func TestWriteFormatWritesFormattedText(t *testing.T) {
	var output bytes.Buffer

	WriteFormat(&output, "%s=%d", "count", 3)

	if output.String() != "count=3" {
		t.Fatalf("unexpected output: %q", output.String())
	}
}
