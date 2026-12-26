package clicore

import "fmt"

// CompileErrorsNote says how many C# compile errors the Editor reported and how to list them. launch and
// status both print it, so a caller reads the same next step from either.
func CompileErrorsNote(count int) string {
	noun := "errors"
	if count == 1 {
		noun = "error"
	}
	return fmt.Sprintf("The project has %d compile %s; run uloop compile to list them.", count, noun)
}
