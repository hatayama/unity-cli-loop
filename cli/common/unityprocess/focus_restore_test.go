package unityprocess

import (
	"context"
	"errors"
	"testing"
)

// Verifies the previous app gets the front back while the focused Editor still has it, and that a failure is reported.
func TestRestoreUnlessFocusMoved_RestoresWhileTheEditorIsInFront(t *testing.T) {
	refused := errors.New("refused")
	restored := 0
	restore := restoreUnlessFocusMoved(
		func(context.Context) bool { return true },
		func(context.Context) error { restored++; return refused },
	)

	if err := restore(context.Background()); !errors.Is(err, refused) {
		t.Fatalf("restore error = %v, want %v", err, refused)
	}
	if restored != 1 {
		t.Fatalf("restored %d times, want 1", restored)
	}
}

// Verifies nothing is activated when the user has moved to another app since the Editor was focused.
func TestRestoreUnlessFocusMoved_LeavesTheAppTheUserMovedTo(t *testing.T) {
	restore := restoreUnlessFocusMoved(
		func(context.Context) bool { return false },
		func(context.Context) error {
			t.Fatal("the previous app must not be activated")
			return nil
		},
	)

	if err := restore(context.Background()); err != nil {
		t.Fatalf("restore error = %v, want nil", err)
	}
}
