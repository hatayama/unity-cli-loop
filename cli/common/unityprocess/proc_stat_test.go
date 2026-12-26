package unityprocess

import "testing"

// Verifies the state, the kernel flags and the thread count are read past a command name that contains spaces and
// parentheses, and that both questions asked of them are answered.
func TestParseLinuxProcStat(t *testing.T) {
	cases := []struct {
		name         string
		stat         string
		exited       bool
		isForkedCopy bool
	}{
		{"running", "42 (Unity) S 1 42 42 0 -1 4194304 1 2 3 4 5 6 7 8 20 0 31 0 99", false, false},
		{"name with parentheses", "42 (a) Z (b) S 1 42 42 0 -1 4194304 1 2 3 4 5 6 7 8 20 0 31 0 99", false, false},
		{"forked copy", "42 (Unity) S 1 42 42 0 -1 4194368 1 2 3 4 5 6 7 8 20 0 1 0 99", false, true},
		{"zombie", "42 (Unity) Z 1 42 42 0 -1 4227084 1 2 3 4 5 6 7 8 20 0 1 0 99", true, false},
		{"other threads still exiting", "42 (Unity) Z 1 42 42 0 -1 4227084 1 2 3 4 5 6 7 8 20 0 3 0 99", false, false},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			stat, err := parseLinuxProcStat([]byte(testCase.stat))
			if err != nil {
				t.Fatalf("parse failed: %v", err)
			}
			if stat.hasExited() != testCase.exited || stat.isForkedCopy() != testCase.isForkedCopy {
				t.Fatalf("exited = %t, forked copy = %t, want %t and %t",
					stat.hasExited(), stat.isForkedCopy(), testCase.exited, testCase.isForkedCopy)
			}
		})
	}
}

// Verifies text that is not a complete stat line is an error rather than a process in some default state.
func TestParseLinuxProcStatRejectsIncompleteText(t *testing.T) {
	for _, text := range []string{"", "42 (Unity", "42 (Unity) S 1 42", "42 (Unity) S 1 42 42 0 -1 x 1 2 3 4 5 6 7 8 20 0 31 0"} {
		if _, err := parseLinuxProcStat([]byte(text)); err == nil {
			t.Fatalf("parseLinuxProcStat(%q) must fail", text)
		}
	}
}
