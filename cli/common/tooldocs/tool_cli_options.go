package tooldocs

// ToolCLIOnlyOptions returns the flags of toolName that the project runner parses itself, and nil for a tool without
// any. The flags with a table of their own, such as those of enable-pause-point, are not among them.
func ToolCLIOnlyOptions(toolName string) []PausePointCLIOnlyOption {
	switch toolName {
	case RecordVideoCommandName:
		return RecordVideoCLIOnlyOptions()
	case ProfileCommandName:
		return ProfileCLIOnlyOptions()
	case ScreenshotCommandName:
		return ScreenshotCLIOnlyOptions()
	case runTestsCommandName:
		return RunTestsCLIOnlyOptions()
	default:
		return nil
	}
}
