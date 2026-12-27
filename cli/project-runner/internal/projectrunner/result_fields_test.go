package projectrunner

import (
	"encoding/json"
	"testing"
)

// Verifies an edited answer still reads in Unity's order: a field it already has is replaced where it
// stands, new ones follow at the end, and the untouched values keep their exact text.
func TestAddResultFieldsKeepsTheOrderOfTheAnswer(t *testing.T) {
	result := json.RawMessage(`{"Success":true,"Outcome":"Cancelled","Message":"","Type":"List<int>","Ticks":638000000000000001}`)

	edited := addResultFields(result, map[string]any{"Stopped": false, "Message": "a < b", "NextActions": []string{"wait"}})

	want := `{"Success":true,"Outcome":"Cancelled","Message":"a < b","Type":"List<int>","Ticks":638000000000000001,` +
		`"NextActions":["wait"],"Stopped":false}`
	if string(edited) != want {
		t.Fatalf("edited answer mismatch:\n got %s\nwant %s", edited, want)
	}
}

// Verifies an answer that is not a JSON object is returned as it came, so the command still reports
// what Unity sent.
func TestAddResultFieldsReturnsOtherResultsUnchanged(t *testing.T) {
	for _, result := range []string{`null`, `[1,2]`, `"text"`, `{"Success":tru`, ``} {
		edited := addResultFields(json.RawMessage(result), map[string]any{"Stopped": true})

		if string(edited) != result {
			t.Errorf("result %q became %q", result, edited)
		}
	}
}
