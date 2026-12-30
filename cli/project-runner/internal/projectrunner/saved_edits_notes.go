package projectrunner

import (
	"context"
	"encoding/json"
	"slices"
)

// savedEditsField is where an answer of Unity says what became of the script edits that hot reload brings live by
// itself when they are saved.
const savedEditsField = "SavedEdits"

// savedEditsReport is the value of that field.
type savedEditsReport struct {
	Applied      []string           `json:"Applied,omitempty"`
	AppliedTotal int                `json:"AppliedTotal,omitempty"`
	NotLive      []savedEditNotLive `json:"NotLive,omitempty"`
	NotLiveTotal int                `json:"NotLiveTotal,omitempty"`
	Warnings     []string           `json:"Warnings,omitempty"`
	Message      string             `json:"Message,omitempty"`
}

type savedEditNotLive struct {
	File   string `json:"File"`
	Reason string `json:"Reason"`
}

func (report savedEditsReport) isNotLive(file string) bool {
	return slices.ContainsFunc(report.NotLive, func(entry savedEditNotLive) bool { return entry.File == file })
}

// savedEditsNotes collects the field from every answer a command gets, for a command that sends several requests and
// prints one answer. Unity says only once what went live, so an answer that is not printed would take it along.
type savedEditsNotes struct {
	report savedEditsReport
	// unlistedApplied is how many applied files Unity counted without naming them.
	unlistedApplied int
}

type savedEditsNotesKey struct{}

// withSavedEditsNotes returns notes for one command, and the context under which its requests can report to them.
func withSavedEditsNotes(ctx context.Context) (context.Context, *savedEditsNotes) {
	notes := &savedEditsNotes{}
	return context.WithValue(ctx, savedEditsNotesKey{}, notes), notes
}

// noteSavedEdits adds an answer that its sender decodes and drops to the notes of the command, if it keeps any.
func noteSavedEdits(ctx context.Context, answer json.RawMessage) {
	if notes, hasNotes := ctx.Value(savedEditsNotesKey{}).(*savedEditsNotes); hasNotes {
		notes.add(answer)
	}
}

// add takes over what the next answer says. Call it for every answer in the order they came, also for one without the
// field: it says that no saved script is waiting any more.
func (notes *savedEditsNotes) add(answer json.RawMessage) {
	view := struct {
		SavedEdits savedEditsReport `json:"SavedEdits"`
	}{}
	if json.Unmarshal(answer, &view) != nil {
		return
	}
	said := view.SavedEdits
	notes.unlistedApplied += max(said.AppliedTotal-len(said.Applied), 0)
	applied := appendAsLatest(notes.report.Applied, said.Applied)
	notes.report = savedEditsReport{
		// Why without those not live now: a script would otherwise be named as live and as not live at once.
		Applied:      slices.DeleteFunc(applied, said.isNotLive),
		NotLive:      said.NotLive,
		NotLiveTotal: said.NotLiveTotal,
		Warnings:     appendAsLatest(notes.report.Warnings, said.Warnings),
		Message:      said.Message,
	}
}

// writeTo puts what all answers said into the one that is printed: the last one of Unity, or one the CLI made itself.
func (notes *savedEditsNotes) writeTo(answer json.RawMessage) json.RawMessage {
	report, hasReport := notes.sumUp()
	if !hasReport {
		return answer
	}
	return addResultFields(answer, map[string]any{savedEditsField: report})
}

// complete adds the last answer of Unity and returns it with what all answers said.
func (notes *savedEditsNotes) complete(lastAnswer json.RawMessage) json.RawMessage {
	notes.add(lastAnswer)
	return notes.writeTo(lastAnswer)
}

// writeToDetails puts what all answers said into the details of an error.
func (notes *savedEditsNotes) writeToDetails(details map[string]any) {
	if report, hasReport := notes.sumUp(); hasReport {
		details[savedEditsField] = report
	}
}

func (notes *savedEditsNotes) sumUp() (savedEditsReport, bool) {
	report := notes.report
	if notes.unlistedApplied > 0 {
		report.AppliedTotal = len(report.Applied) + notes.unlistedApplied
	}
	hasReport := len(report.Applied) > 0 || len(report.NotLive) > 0 || len(report.Warnings) > 0 || report.Message != ""
	return report, hasReport
}

// appendAsLatest returns the entries with the added ones at the end, each entry once.
func appendAsLatest(entries []string, added []string) []string {
	kept := slices.DeleteFunc(slices.Clone(entries), func(entry string) bool { return slices.Contains(added, entry) })
	return append(kept, added...)
}
