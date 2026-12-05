// Package jsonoutput formats the JSON that uloop prints: indented for a person at a terminal and
// compacted onto one line for an agent or a pipe, where the indentation only costs tokens.
package jsonoutput

import (
	"bytes"
	"encoding/json"
	"io"
	"os"
)

// IsTerminalWriter reports whether the writer is an OS file attached to a character device (a terminal).
func IsTerminalWriter(writer io.Writer) bool {
	file, ok := writer.(*os.File)
	if !ok {
		return false
	}
	info, err := file.Stat()
	if err != nil {
		return false
	}
	return info.Mode()&os.ModeCharDevice != 0
}

// Format returns raw JSON indented with two spaces when forTerminal is true and compacted onto
// one line otherwise. Invalid JSON is returned unchanged.
func Format(raw []byte, forTerminal bool) []byte {
	// json.Indent and json.Compact rewrite the raw bytes without decoding them, so integers
	// above float64 precision survive; decoding into any and re-encoding would corrupt them.
	var buffer bytes.Buffer
	var err error
	if forTerminal {
		err = json.Indent(&buffer, raw, "", "  ")
	} else {
		err = json.Compact(&buffer, raw)
	}
	if err != nil {
		return raw
	}
	return buffer.Bytes()
}

// FormatFor formats raw JSON for the given writer: indented for a terminal, one line otherwise.
func FormatFor(writer io.Writer, raw []byte) []byte {
	return Format(raw, IsTerminalWriter(writer))
}
