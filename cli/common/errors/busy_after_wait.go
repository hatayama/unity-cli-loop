package clierrors

import "fmt"

// BusyAfterWaitError adds to a busy answer how long the command already waited for the running one.
func BusyAfterWaitError(busy CLIError, waitedSeconds int64) CLIError {
	busy.Message = fmt.Sprintf("%s This command already waited %ds for it.", busy.Message, waitedSeconds)
	return busy
}
