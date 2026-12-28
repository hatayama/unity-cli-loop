package tooldocs

// profile accepts flags that exist only in the CLI: the project runner parses them out of the argv and drives start,
// the trigger, the wait and stop itself. The Unity-side ProfileSchema never describes them.
const (
	ProfileCommandName     = "profile"
	ProfileSecondsFlagName = "seconds"
	ProfileTriggerFlagName = "trigger"
)

// ProfileCLIOnlyOptions returns profile's CLI-only flags. A fresh slice is built per call so a caller that sorts or
// appends cannot mutate the shared table.
func ProfileCLIOnlyOptions() []PausePointCLIOnlyOption {
	return []PausePointCLIOnlyOption{
		{
			FlagName: ProfileSecondsFlagName,
			Type:     "integer",
			Description: "Seconds to measure, counted from the return of --trigger when there is one. 1 to 60, default 5. " +
				"Not with --action.",
		},
		{
			FlagName: ProfileTriggerFlagName,
			Type:     "string",
			Description: "A uloop command to run right after the measurement starts, for example " +
				"\"simulate-mouse-input --action Click --x 400 --y 300\". Not with --action.",
		},
	}
}
