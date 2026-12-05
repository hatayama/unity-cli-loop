package clicore

import (
	"encoding/json"
	"fmt"
	"io"

	"github.com/hatayama/unity-cli-loop/common/jsonoutput"
)

func WriteLine(writer io.Writer, values ...any) {
	// CLI status output failures are not recoverable after command outcome is decided.
	_, _ = fmt.Fprintln(writer, values...)
}

func WriteFormat(writer io.Writer, format string, values ...any) {
	// CLI status output failures are not recoverable after command outcome is decided.
	_, _ = fmt.Fprintf(writer, format, values...)
}

func WriteJSON(stdout io.Writer, result json.RawMessage) {
	// jsonoutput.Format only re-spaces the raw bytes instead of unmarshalling and re-encoding
	// them, because decoding into any turns integers above float64 precision into corrupted
	// values. It also returns invalid JSON unchanged, so such a result is still printed as is.
	WriteLine(stdout, string(jsonoutput.FormatFor(stdout, result)))
}
