package tooldocs

// screenshot accepts flags that exist only in the CLI: the project runner parses them out of the argv,
// runs the trigger and waits the delay itself, and then sends the plain screenshot request. The
// Unity-side ScreenshotSchema never describes them.
const (
	ScreenshotCommandName          = "screenshot"
	ScreenshotTriggerFlagName      = "trigger"
	ScreenshotDelaySecondsFlagName = "delay-seconds"
)

// ScreenshotCLIOnlyOptions returns screenshot's CLI-only flags. A fresh slice is built per call so a
// caller that sorts or appends cannot mutate the shared table.
func ScreenshotCLIOnlyOptions() []PausePointCLIOnlyOption {
	return []PausePointCLIOnlyOption{
		{
			FlagName: ScreenshotTriggerFlagName,
			Type:     "string",
			Description: "A uloop command to run before the capture, for example " +
				"\"simulate-keyboard --action Press --key Space\". The capture waits until it returns " +
				"(and --delay-seconds after that); a failed trigger takes no screenshot.",
		},
		{
			FlagName: ScreenshotDelaySecondsFlagName,
			Type:     "number",
			Description: "Seconds to wait after --trigger returns, or before the capture when there is no trigger. " +
				"0 to 60; fractions allowed.",
		},
	}
}

// ToolCLIOnlyOptions returns the CLI-only flags of toolName that the one-shot style runners parse, and nil
// for a tool without any.
func ToolCLIOnlyOptions(toolName string) []PausePointCLIOnlyOption {
	switch toolName {
	case RecordVideoCommandName:
		return RecordVideoCLIOnlyOptions()
	case ProfileCommandName:
		return ProfileCLIOnlyOptions()
	case ScreenshotCommandName:
		return ScreenshotCLIOnlyOptions()
	default:
		return nil
	}
}
