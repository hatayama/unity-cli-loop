package affectedtests

import (
	"strings"
	"testing"
	"time"
)

func scannedWords(source string) string {
	words := []string{}
	for _, scanned := range scanTokens(source) {
		if scanned.kind == tokenWord {
			words = append(words, scanned.text)
		}
	}
	return strings.Join(words, " ")
}

// Verifies which parts of a C# source count as code: comments and the text of literals do not, and the
// expressions inside interpolated strings do.
func TestScanTokensReadsWordsOnlyFromCode(t *testing.T) {
	cases := []struct {
		name   string
		source string
		want   string
	}{
		{"line comment", "a // b\nc", "a c"},
		{"block comment", "a /* b\n * c */ d", "a d"},
		{"comment marks in a string", `a = "http://b"; c`, "a c"},
		{"escaped quote", `a = "\"b"; c`, "a c"},
		{"escaped backslash before the closing quote", `a = "\\"; c`, "a c"},
		{"verbatim string", `a = @"b\"; c`, "a c"},
		{"doubled quote in a verbatim string", `a = @"b""c"; d`, "a d"},
		{"verbatim string that begins with a quote", `a = @"""b"" c"; d`, "a d"},
		{"character literals", `a = '"'; b = '\''; c = '\\'; d`, "a b c d"},
		{"interpolated string", `a = $"b {c} d {e.f:g2} h"; i`, "a c e f i"},
		{"doubled brace in an interpolated string", `a = $"{{b}} {c}"; d`, "a c d"},
		{"string inside an interpolation", `a = $"{b["c }"]} d"; e`, "a b e"},
		{"nested interpolation", `a = $"{(b ? $"{c}" : "d")}"; e`, "a b c e"},
		{"alias qualifier inside an interpolation", `a = $"{global::b.c}"; d`, "a global b c d"},
		{"verbatim interpolated string", `a = $@"b\{c}"; d = @$"{e}"""; f`, "a c d e f"},
		{"raw string", "a = \"\"\"b \"c\" d\"\"\"; e", "a e"},
		{"raw interpolated string", "a = $$\"\"\"{b} {{c}} \"\"\"; d", "a c d"},
		{"escaped identifier", "a @class b", "a class b"},
		{"identifier outside ASCII", "敵 = プレイヤー1;", "敵 プレイヤー1"},
		{"numbers", "a = 0x1F + 1.9f + 9e-5 + 1_000L; b", "a b"},
		{"names after a hexadecimal number that ends like the start of an exponent", "a = 0x1e+b; c = 0X1E-d;", "a b c d"},
		{"range after a number", "a[1..b]", "a b"},
		{"region name", "#region b\na\n#endregion", "a"},
		{"unterminated string ends with its line", "a = \"b\nc", "a c"},
		{"byte order mark", "\ufeffa", "a"},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			if got := scannedWords(testCase.source); got != testCase.want {
				t.Fatalf("words = %q, want %q", got, testCase.want)
			}
		})
	}
}

// Verifies that a scan keeps what tells two versions of a file apart, and drops what does not change them.
func TestScanTokensDiffersOnlyWhenTheCodeDiffers(t *testing.T) {
	cases := []struct {
		name     string
		first    string
		second   string
		wantSame bool
	}{
		{"comment", "a; // b", "a; // c", true},
		{"white space and line ends", "a;\nb;", "a;\r\n\tb;", true},
		{"region name", "#region a\nb;", "#region c\nb;", true},
		{"number", "a = 1;", "a = 2;", false},
		{"string", `a = "b";`, `a = "c";`, false},
		{"text of an interpolated string", `a = $"b{c}";`, `a = $"d{c}";`, false},
		{"format of an interpolation", `a = $"{c:0.0}";`, `a = $"{c:0.00}";`, false},
		{"character", "a = 'b';", "a = 'c';", false},
		{"operator", "a + b", "a - b", false},
		{"line ends inside a string", "a = @\"b\nc\";", "a = @\"b\r\nc\";", true},
		{"conditional symbol", "#if A\nb;\n#endif", "#if C\nb;\n#endif", false},
		{"string or word", `a = "b";`, "a = b;", false},
		{"regular or verbatim string", `a = "\n";`, `a = @"\n";`, false},
		{"regular or raw string", `a = "\n";`, `a = """\n""";`, false},
		{"regular or verbatim interpolated string", `a = $"{b}\n";`, `a = $@"{b}\n";`, false},
		{"interpolated string with other braces", `a = $"""{{b}}""";`, `a = $$"""{{b}}""";`, false},
		{"keyword or identifier", "await (a);", "@await (a);", false},
	}
	for _, testCase := range cases {
		t.Run(testCase.name, func(t *testing.T) {
			same := digestTokens(scanTokens(testCase.first)) == digestTokens(scanTokens(testCase.second))
			if same != testCase.wantSame {
				t.Fatalf("same = %v, want %v", same, testCase.wantSame)
			}
		})
	}
}

// Verifies that a long table of numbers, as generated code can have one, is read without going through the rest of the
// file at each number.
func TestScanTokensReadsLongTablesOfNumbers(t *testing.T) {
	const count = 100_000
	source := strings.Repeat("1.5E-3F, ", count)
	start := time.Now()
	scanTokens(source)
	// It takes some milliseconds, and more than a minute when each number costs a look at the rest.
	if elapsed := time.Since(start); elapsed > 10*time.Second {
		t.Fatalf("reading %d numbers took %v", count, elapsed)
	}
}
