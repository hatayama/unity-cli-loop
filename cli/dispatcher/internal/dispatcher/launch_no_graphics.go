package dispatcher

import (
	"io"
	"strings"

	"github.com/hatayama/unity-cli-loop/common/clicore"
)

// launchNoGraphicsNote tells the caller of a batch launch without an X display what the Editor cannot do and how to
// get it back, because the tools that need a graphics device fail only later, one by one.
const launchNoGraphicsNote = "There is no X display (DISPLAY is not set), so the Editor runs with -nographics: " +
	"rendering screenshots and record-video cannot draw, and every other tool works. " + launchNoGraphicsRemedy

// launchReusedNoGraphicsNote tells the caller that the running Editor launch reused has no graphics. Why not the
// fresh-launch note: DISPLAY may be set by now, and only a restart gives the Editor graphics.
const launchReusedNoGraphicsNote = "This Editor was started with -nographics: rendering screenshots and record-video " +
	"cannot draw in it, and every other tool works. " + launchNoGraphicsRemedy

const launchNoGraphicsRemedy = "To use them, set DISPLAY to an X display (a virtual one such as Xvfb works) and run " +
	"uloop launch --restart --batch."

// launchLacksXDisplay reports whether a Unity Editor started on goos would find no X display.
// Why only Linux: the Linux Editor opens the X display at startup even in batch mode and exits when there is none,
// unless it runs with -nographics. macOS and Windows never read DISPLAY.
func launchLacksXDisplay(goos string, display string) bool {
	return goos == "linux" && strings.TrimSpace(display) == ""
}

// launchNeedsNoGraphics reports whether launch must start the Editor with -nographics: only a batch launch can run
// without graphics, and only when an Editor with graphics would find no X display and exit.
func launchNeedsNoGraphics(options launchOptions, deps launchDeps) bool {
	return options.batch && deps.lacksXDisplay()
}

// writeLaunchEditorMode prints how the Editor about to start runs, so the caller sees a missing window or missing
// graphics before the wait.
func writeLaunchEditorMode(stdout io.Writer, options launchOptions) {
	if options.noGraphics {
		clicore.WriteLine(stdout, "Editor mode: batch (no window, no graphics: there is no X display)")
		return
	}
	if options.batch {
		clicore.WriteLine(stdout, "Editor mode: batch (no window)")
	}
}
