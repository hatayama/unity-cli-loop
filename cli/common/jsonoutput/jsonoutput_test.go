package jsonoutput

import (
	"bytes"
	"os"
	"testing"
)

const indentedSample = "{\n  \"Success\": true,\n  \"Items\": [\n    1,\n    2\n  ]\n}"

// Verifies that terminal output is indented with two spaces.
func TestFormatIndentsForTerminal(t *testing.T) {
	got := string(Format([]byte(`{"Success":true,"Items":[1,2]}`), true))

	if got != indentedSample {
		t.Fatalf("Format(raw, true) = %q, want %q", got, indentedSample)
	}
}

// Verifies that non-terminal output is one line with no newlines or insignificant spaces.
func TestFormatCompactsForNonTerminal(t *testing.T) {
	got := string(Format([]byte(indentedSample), false))

	want := `{"Success":true,"Items":[1,2]}`
	if got != want {
		t.Fatalf("Format(raw, false) = %q, want %q", got, want)
	}
}

// Verifies that invalid JSON is returned unchanged instead of being dropped.
func TestFormatReturnsInvalidJSONUnchanged(t *testing.T) {
	got := string(Format([]byte("not json"), false))

	if got != "not json" {
		t.Fatalf("Format(invalid, false) = %q, want the input unchanged", got)
	}
}

// Verifies that an in-memory buffer is not a terminal while the null device, a character device, is.
func TestIsTerminalWriterDistinguishesBufferFromCharacterDevice(t *testing.T) {
	if IsTerminalWriter(&bytes.Buffer{}) {
		t.Fatal("IsTerminalWriter(bytes.Buffer) = true, want false")
	}

	devNull, err := os.Open(os.DevNull)
	if err != nil {
		t.Fatalf("open %s: %v", os.DevNull, err)
	}
	defer func() { _ = devNull.Close() }()

	if !IsTerminalWriter(devNull) {
		t.Fatalf("IsTerminalWriter(%s) = false, want true", os.DevNull)
	}
}

// Verifies that compacting keeps integers above float64 precision digit for digit.
func TestFormatKeepsLargeIntegers(t *testing.T) {
	raw := "{\n  \"id\": 568105584918850478\n}"

	got := string(Format([]byte(raw), false))

	want := `{"id":568105584918850478}`
	if got != want {
		t.Fatalf("Format(large integer) = %q, want %q", got, want)
	}
}
