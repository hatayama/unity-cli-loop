package tooldocs

import (
	"strings"
	"testing"

	"github.com/hatayama/unity-cli-loop/common/tools"
)

// Verifies record-video's CLI-only table declares --seconds as an integer, --trigger as a string and --lead-seconds as a number.
func TestRecordVideoCLIOnlyOptionsDeclareSecondsAndTrigger(t *testing.T) {
	options := RecordVideoCLIOnlyOptions()
	if len(options) != 7 {
		t.Fatalf("got %d options, want 7", len(options))
	}
	if options[0].FlagName != RecordVideoSecondsFlagName || options[0].Type != "integer" {
		t.Errorf("first option = %+v, want --seconds integer", options[0])
	}
	if options[1].FlagName != RecordVideoTriggerFlagName || options[1].Type != "string" {
		t.Errorf("second option = %+v, want --trigger string", options[1])
	}
	if options[2].FlagName != RecordVideoLeadFlagName || options[2].Type != "number" {
		t.Errorf("third option = %+v, want --lead-seconds number", options[2])
	}
}

// Verifies record-video's CLI-only table declares the extraction flags, after the one-shot flags, with their types.
func TestRecordVideoCLIOnlyOptionsDeclareExtractionFlags(t *testing.T) {
	want := map[string]string{
		RecordVideoVideoFlagName:     "string",
		RecordVideoFrameAtFlagName:   "number",
		RecordVideoSheetFromFlagName: "number",
		RecordVideoSheetToFlagName:   "number",
	}
	for _, option := range RecordVideoCLIOnlyOptions()[3:] {
		if want[option.FlagName] != option.Type {
			t.Errorf("option %s type = %q, want %q", option.FlagName, option.Type, want[option.FlagName])
		}
		delete(want, option.FlagName)
	}
	if len(want) != 0 {
		t.Errorf("missing extraction flags: %v", want)
	}
}

// Verifies record-video's --help lists the one-shot --seconds and --trigger flags, which are not in
// RecordVideoSchema, so the schema-driven loop cannot produce them.
func TestVisibleOptionHelpEntriesIncludeRecordVideoCLIOnlyOptions(t *testing.T) {
	tool, ok := tools.Find(tools.LoadDefault(), RecordVideoCommandName)
	if !ok {
		t.Fatalf("embedded catalog has no %q tool", RecordVideoCommandName)
	}

	entries := VisibleOptionHelpEntriesForTool(tool)
	for _, option := range RecordVideoCLIOnlyOptions() {
		optionName := "--" + option.FlagName
		entry, found := findOptionHelpEntry(entries, optionName)
		if !found {
			t.Fatalf("record-video --help is missing CLI-only option %s", optionName)
		}
		if !strings.HasSuffix(entry.Usage, " <value>") {
			t.Errorf("valued flag usage = %q, want a value placeholder", entry.Usage)
		}
	}
}

// Verifies the one-shot flags are not added to other tools' --help.
func TestVisibleOptionHelpEntriesOmitRecordVideoCLIOnlyOptionsForOtherTools(t *testing.T) {
	tool, ok := tools.Find(tools.LoadDefault(), "screenshot")
	if !ok {
		t.Fatal("embedded catalog has no screenshot tool")
	}

	if _, found := findOptionHelpEntry(VisibleOptionHelpEntriesForTool(tool), "--"+RecordVideoSecondsFlagName); found {
		t.Fatal("screenshot --help lists record-video's --seconds")
	}
}
