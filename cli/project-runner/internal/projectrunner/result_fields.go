package projectrunner

import (
	"bytes"
	"encoding/json"
	"slices"
)

// resultField is one top-level field of a JSON result, with its value as it was written.
type resultField struct {
	name  string
	value json.RawMessage
}

// addResultFields puts the given fields into the top level of a result: one it already has is replaced
// where it stands, new ones follow at the end in the order of their names. A result that is not a JSON
// object is returned unchanged, so the command still reports what Unity answered.
func addResultFields(result json.RawMessage, added map[string]any) json.RawMessage {
	fields, isObject := readResultFields(result)
	if !isObject {
		return result
	}
	names := make([]string, 0, len(added))
	for name := range added {
		names = append(names, name)
	}
	slices.Sort(names)
	for _, name := range names {
		value, err := encodeResultValue(added[name])
		if err != nil {
			return result
		}
		index := slices.IndexFunc(fields, func(field resultField) bool { return field.name == name })
		if index < 0 {
			fields = append(fields, resultField{name: name, value: value})
			continue
		}
		fields[index].value = value
	}
	return writeResultFields(fields)
}

// removeResultField takes a field out of the top level of a result. A result that is not a JSON object,
// or has no such field, is returned as it came.
func removeResultField(result json.RawMessage, name string) json.RawMessage {
	fields, isObject := readResultFields(result)
	if !isObject {
		return result
	}
	return writeResultFields(slices.DeleteFunc(fields, func(field resultField) bool { return field.name == name }))
}

// readResultFields lists the top-level fields of a JSON object in the order they were written. It
// reports false for anything else.
func readResultFields(result json.RawMessage) ([]resultField, bool) {
	if !json.Valid(result) {
		return nil, false
	}
	decoder := json.NewDecoder(bytes.NewReader(result))
	opening, err := decoder.Token()
	if err != nil || opening != json.Delim('{') {
		return nil, false
	}
	fields := []resultField{}
	for decoder.More() {
		name, err := decoder.Token()
		if err != nil {
			return nil, false
		}
		var value json.RawMessage
		if decoder.Decode(&value) != nil {
			return nil, false
		}
		fields = append(fields, resultField{name: name.(string), value: value})
	}
	return fields, true
}

// writeResultFields is the reverse of readResultFields.
func writeResultFields(fields []resultField) json.RawMessage {
	var object bytes.Buffer
	object.WriteByte('{')
	for index, field := range fields {
		if index > 0 {
			object.WriteByte(',')
		}
		// A field name is a string, which always encodes.
		name, _ := json.Marshal(field.name)
		object.Write(name)
		object.WriteByte(':')
		object.Write(field.value)
	}
	object.WriteByte('}')
	return object.Bytes()
}

// encodeResultValue encodes a value the way Unity writes its answers. Why not json.Marshal: it turns
// < > & into \u003c escapes, so a message such as "List<int>" would read differently here.
func encodeResultValue(value any) (json.RawMessage, error) {
	var encoded bytes.Buffer
	encoder := json.NewEncoder(&encoded)
	encoder.SetEscapeHTML(false)
	if err := encoder.Encode(value); err != nil {
		return nil, err
	}
	return bytes.TrimRight(encoded.Bytes(), "\n"), nil
}
