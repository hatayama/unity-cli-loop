package clicore

import "testing"

// Verifies the compile errors note names the count with the right plural and the compile next step.
func TestCompileErrorsNote(t *testing.T) {
	if got := CompileErrorsNote(1); got != "The project has 1 compile error; run uloop compile to list them." {
		t.Fatalf("one = %q", got)
	}
	if got := CompileErrorsNote(3); got != "The project has 3 compile errors; run uloop compile to list them." {
		t.Fatalf("three = %q", got)
	}
}
