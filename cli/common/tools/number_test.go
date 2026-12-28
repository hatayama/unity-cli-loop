package tools

import (
	"encoding/json"
	"testing"
)

// Verifies a number goes to JSON with its value unchanged, however it was typed.
func TestParseNumberKeepsTheValue(t *testing.T) {
	for text, want := range map[string]string{
		"3":                     "3",
		"+5":                    "5",
		".5":                    "0.5",
		"1e3":                   "1000",
		"9007199254740992":      "9007199254740992",
		"9007199254740993":      "9007199254740993",
		"-9223372036854775808":  "-9223372036854775808",
		"123456789012345678901": "123456789012345678901",
	} {
		number, err := ParseNumber(text)
		if err != nil {
			t.Fatalf("ParseNumber(%q) failed: %v", text, err)
		}
		written, err := json.Marshal(number)
		if err != nil {
			t.Fatalf("marshal failed: %v", err)
		}
		if string(written) != want {
			t.Errorf("ParseNumber(%q) is written as %s, want %s", text, written, want)
		}
	}
}

// Verifies text is refused when JSON has no number for it.
func TestParseNumberRefusesWhatJSONCannotCarry(t *testing.T) {
	for _, text := range []string{"", "three", "1,5", "Infinity", "-inf", "NaN", "1e999"} {
		if number, err := ParseNumber(text); err == nil {
			t.Errorf("ParseNumber(%q) = %v, want an error", text, number)
		}
	}
}
