package unityprocess

import (
	"strconv"
	"strings"
)

func parseLsappinfoFrontASN(output string) string {
	return parseLsappinfoASN(firstTrimmedLine(output))
}

func parseLsappinfoFindASN(output string) string {
	return parseLsappinfoASN(firstTrimmedLine(output))
}

// parseLsappinfoPID reads the pid from `lsappinfo info -only pid`. macOS prints either the one line `"pid"=123`, or,
// as macOS 27.2 does, the long listing with `pid = 123` followed by other fields.
func parseLsappinfoPID(output string) int {
	for _, line := range trimmedLines(output) {
		value, found := strings.CutPrefix(line, `"pid"=`)
		if !found {
			value, found = strings.CutPrefix(line, "pid = ")
			value, _, _ = strings.Cut(value, " ")
		}
		if !found {
			continue
		}
		pid, err := strconv.Atoi(strings.TrimSpace(value))
		if err != nil {
			return 0
		}
		return pid
	}
	return 0
}

// parseLsappinfoBundlePath reads the path from `lsappinfo info -only LSBundlePath`, in the same two forms: the one
// line `"LSBundlePath"="/path"`, or the long listing with `bundle path="/path"`.
func parseLsappinfoBundlePath(output string) string {
	for _, line := range trimmedLines(output) {
		value, found := strings.CutPrefix(line, `"LSBundlePath"="`)
		if !found {
			value, found = strings.CutPrefix(line, `bundle path="`)
		}
		if !found {
			continue
		}
		path, closed := strings.CutSuffix(value, `"`)
		if !closed {
			return ""
		}
		return path
	}
	return ""
}

func countLsappinfoBundlePath(listOutput string, bundlePath string) int {
	// Exact match after TrimSpace: a prefix check would count Unity.app.bak as Unity.app.
	target := `bundle path="` + bundlePath + `"`
	count := 0
	for _, line := range trimmedLines(listOutput) {
		if line == target {
			count++
		}
	}
	return count
}

func parseLsappinfoASN(line string) string {
	if !strings.HasPrefix(line, "ASN:") || !strings.HasSuffix(line, ":") {
		return ""
	}
	asn := strings.TrimSuffix(line, ":")
	if asn == "ASN" || !strings.HasPrefix(asn, "ASN:") {
		return ""
	}
	return asn
}

func firstTrimmedLine(output string) string {
	return trimmedLines(output)[0]
}

// trimmedLines splits output at LF, CRLF, or CR and trims each line; empty output gives one empty line.
func trimmedLines(output string) []string {
	normalized := strings.ReplaceAll(output, "\r\n", "\n")
	normalized = strings.ReplaceAll(normalized, "\r", "\n")
	lines := strings.Split(normalized, "\n")
	for index, line := range lines {
		lines[index] = strings.TrimSpace(line)
	}
	return lines
}
