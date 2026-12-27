---
name: uloop-get-logs
toolName: get-logs
description: "Read current Unity Console entries from a running Editor. Use during bug investigation after compile, tests, PlayMode, dynamic code, or immediately after `uloop-pause-point`."
---

# uloop get-logs

Retrieve logs from Unity Console.

## Usage

```bash
uloop get-logs [options]
```

## Parameters

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `--log-type` | enum | `All` | Log type filter: `Error` (includes exceptions and asserts), `Warning`, `Log`, `All` |
| `--max-count` | integer | `100` | Maximum number of logs to retrieve, 1 or more |
| `--search-text` | string | - | Text to search within logs |
| `--include-stack-trace` | flag | - | Include stack trace in output |
| `--use-regex` | flag | - | Read `--search-text` as a .NET regular expression |
| `--search-in-stack-trace` | flag | - | Search within stack trace |

## Output

Returns JSON with:

- `TotalCount` (number): Total logs available before max-count clipping
- `DisplayedCount` (number): Logs this response covers, repeats included (≤ `--max-count`)
- Input filters (`LogType`, `MaxCount`, `SearchText`, `IncludeStackTrace`) are echoed back in the response
- `Logs` (array): Newest first; the same log several times in a row is one entry. Each entry has:
  - `Type` (string): `"Error"`, `"Warning"`, or `"Log"`
  - `Message` (string): Log message body
  - `Count` (number): How many times in a row the log came. Omitted when it came once.
  - `StackTrace` (string): Stack trace text. Each one is printed once: `same as Logs[0]` means the entry at that index has it. Empty when `--include-stack-trace` is `false`, and usually for logs from a `run-tests` run, because it turns Unity log stack traces off unless given `--log-stack-traces`.
