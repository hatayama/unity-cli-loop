package projectrunner

import (
	"bytes"
	"encoding/json"
)

// addResultFields puts the given fields into the top level of a result, replacing fields of the same
// name. A result that is not a JSON object is returned unchanged, so the command still reports what
// Unity answered.
func addResultFields(result json.RawMessage, added map[string]any) json.RawMessage {
	fields := map[string]json.RawMessage{}
	if json.Unmarshal(result, &fields) != nil || fields == nil {
		return result
	}
	for name, value := range added {
		encodedValue, err := json.Marshal(value)
		if err != nil {
			return result
		}
		fields[name] = encodedValue
	}
	// Why not json.Marshal: it escapes < > & inside the raw values too, and compiler messages such as
	// "List<int>" would then reach the reader as \u003c escapes on the rewritten paths only.
	var buffer bytes.Buffer
	encoder := json.NewEncoder(&buffer)
	encoder.SetEscapeHTML(false)
	if encoder.Encode(fields) != nil {
		return result
	}
	return json.RawMessage(bytes.TrimRight(buffer.Bytes(), "\n"))
}
