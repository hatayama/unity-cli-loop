package unityprocess

import "context"

// restoreUnlessFocusMoved returns a restore that does nothing once another app has taken the front from the Editor.
// Why: the user moved there after the Editor came forward, and activating the earlier app would take the screen away
// from them a second time.
func restoreUnlessFocusMoved(isEditorInFront func(context.Context) bool, restore RestoreFocusFunc) RestoreFocusFunc {
	return func(ctx context.Context) error {
		if !isEditorInFront(ctx) {
			return nil
		}
		return restore(ctx)
	}
}
