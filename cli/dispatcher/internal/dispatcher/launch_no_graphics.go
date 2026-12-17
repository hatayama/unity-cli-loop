package dispatcher

import "strings"

// launchNoGraphicsNote tells the caller of a batch launch without an X display what the Editor cannot do and how to
// get it back, because the tools that need a graphics device fail only later, one by one.
const launchNoGraphicsNote = "There is no X display (DISPLAY is not set), so the Editor runs with -nographics: " +
	"rendering screenshots and record-video cannot draw, and every other tool works. To use them, set DISPLAY to an " +
	"X display (a virtual one such as Xvfb works) and run uloop launch --restart --batch."

// launchLacksXDisplay reports whether a Unity Editor started on goos would find no X display.
// Why only Linux: the Linux Editor opens the X display at startup even in batch mode and exits when there is none,
// unless it runs with -nographics. macOS and Windows never read DISPLAY.
func launchLacksXDisplay(goos string, display string) bool {
	return goos == "linux" && strings.TrimSpace(display) == ""
}
