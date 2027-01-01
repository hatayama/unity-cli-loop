package editorsetup

import (
	"bytes"
	"context"
	"crypto/md5" //nolint:gosec // The hash Unity publishes.
	"encoding/base64"
	"encoding/json"
	"errors"
	"fmt"
	"net/http"
	"net/http/httptest"
	"os"
	"path/filepath"
	"runtime"
	"slices"
	"strings"
	"testing"
	"time"

	clierrors "github.com/hatayama/unity-cli-loop/common/errors"
	"github.com/hatayama/unity-cli-loop/dispatcher/internal/filelock"
)

const (
	wantedVersion  = "6000.3.5f1"
	plentyOfSpace  = int64(1) << 50
	macPackageName = "Unity.pkg"
)

// fakeUnity stands in for Unity's servers and for the machine an Editor is installed on.
type fakeUnity struct {
	setup     setup
	unpacking *unpacking
	// packageContent is the package of every version.
	packageContent []byte
	offered        []map[string]any
	// queries are the questions the release service got, and ranges what the download server was asked for.
	queries []string
	ranges  []string
	// serve answers a request for the package.
	serve http.HandlerFunc
	// reports are the lines the caller got, and remark is what it learned about the Editor at the end.
	reports []string
	remark  string
}

func newFakeUnity(t *testing.T) *fakeUnity {
	t.Helper()
	unity := &fakeUnity{}
	// Why no part of it is like another: a piece at the wrong place has to show.
	for line := range 100_000 {
		unity.packageContent = fmt.Appendf(unity.packageContent, "%09d\n", line)
	}
	unity.serve = func(writer http.ResponseWriter, request *http.Request) {
		http.ServeContent(writer, request, "", time.Time{}, bytes.NewReader(unity.packageContent))
	}
	mux := http.NewServeMux()
	mux.HandleFunc("/releases", func(writer http.ResponseWriter, request *http.Request) {
		unity.queries = append(unity.queries, request.URL.RawQuery)
		// The real service has these kinds of packages.
		packageType := map[string]string{"MAC_OS": "PKG", "WINDOWS": "EXE"}[request.URL.Query().Get("platform")]
		for _, offered := range unity.offered {
			for _, download := range offered["downloads"].([]any) {
				download.(map[string]any)["type"] = packageType
			}
		}
		if err := json.NewEncoder(writer).Encode(map[string]any{"results": unity.offered}); err != nil {
			t.Error(err)
		}
	})
	mux.HandleFunc("/Unity.pkg", func(writer http.ResponseWriter, request *http.Request) {
		unity.ranges = append(unity.ranges, request.Header.Get("Range"))
		unity.serve(writer, request)
	})
	server := httptest.NewTLSServer(mux)
	t.Cleanup(server.Close)
	// Why the brackets: they mean something in a search pattern, and the user is free to choose such a folder.
	folder := filepath.Join(t.TempDir(), "Hub [1]", "Editor")
	unity.unpacking = &unpacking{unpack: func(_ context.Context, packagePath string, folder string) error {
		content, err := os.ReadFile(packagePath)
		if err != nil {
			return err
		}
		return writeFile(filepath.Join(folder, "Unity.pkg.tmp", "Payload", "Unity", macExecutable), content)
	}}
	unity.setup = setup{
		folder:            folder,
		folderForDownload: func(version string) (string, error) { return filepath.Join(folder, ".uloop-install-"+version), nil },
		packaging:         unity.unpacking.packaging(),
		architecture:      "ARM64",
		releaseServiceURL: server.URL + "/releases",
		client:            server.Client(),
		silenceLimit:      10 * time.Second,
		diskOf:            oneDiskWith(plentyOfSpace),
		checkSigner:       func(context.Context, string) error { return nil },
	}
	unity.offer("6000.3.5f10", wantedVersion)
	return unity
}

// offer sets the versions the release service answers with.
func (unity *fakeUnity) offer(versions ...string) {
	address := strings.TrimSuffix(unity.setup.releaseServiceURL, "releases") + "Unity.pkg"
	sum := md5.Sum(unity.packageContent) //nolint:gosec // The hash Unity publishes.
	unity.offered = nil
	for _, version := range versions {
		download := func(architecture string, address string) map[string]any {
			return map[string]any{
				"url": address, "architecture": architecture,
				"integrity":     "md5-" + base64.StdEncoding.EncodeToString(sum[:]),
				"downloadSize":  map[string]any{"value": len(unity.packageContent)},
				"installedSize": map[string]any{"value": 5_000_000},
				"modules":       []any{map[string]any{"id": "ios", "name": "iOS Build Support"}},
			}
		}
		unity.offered = append(unity.offered, map[string]any{
			"version":   version,
			"downloads": []any{download("X86_64", "https://example.invalid/other"), download("ARM64", address)},
		})
	}
}

func (unity *fakeUnity) install(ctx context.Context, version string) (string, error) {
	installed, err := unity.setup.install(ctx, version, func(line string) { unity.reports = append(unity.reports, line) })
	unity.remark = installed.Remark
	return installed.Version, err
}

// oneDiskWith is setup.diskOf for a machine that has a single disk.
func oneDiskWith(freeBytes int64) func(string) (disk, error) {
	return func(string) (disk, error) { return disk{freeBytes: freeBytes}, nil }
}

func (unity *fakeUnity) stagingFolder() string {
	folder, _ := unity.setup.folderForDownload(wantedVersion)
	return folder
}

func writeFile(path string, content []byte) error {
	if err := os.MkdirAll(filepath.Dir(path), 0o755); err != nil {
		return err
	}
	return os.WriteFile(path, content, 0o755)
}

// namesIn returns the names in a folder, and none when it does not exist.
func namesIn(t *testing.T, folder string) []string {
	t.Helper()
	entries, err := os.ReadDir(folder)
	if err != nil && !os.IsNotExist(err) {
		t.Fatal(err)
	}
	names := []string{}
	for _, entry := range entries {
		names = append(names, entry.Name())
	}
	return names
}

func (unity *fakeUnity) assertInstalled(t *testing.T, version string) {
	t.Helper()
	if names := namesIn(t, unity.setup.folder); !slices.Equal(names, []string{version}) {
		t.Fatalf("the folder of the Editors has %q, want only %s", names, version)
	}
	content, err := os.ReadFile(filepath.Join(unity.setup.folder, version, unity.setup.packaging.executable))
	if err != nil || !bytes.Equal(content, unity.packageContent) {
		t.Fatalf("the Editor is not what Unity sent (%d bytes, %v)", len(content), err)
	}
	modules, err := os.ReadFile(filepath.Join(unity.setup.folder, version, "modules.json"))
	if err != nil || !strings.Contains(string(modules), "iOS Build Support") {
		t.Fatalf("Unity Hub could add no modules: %q, %v", modules, err)
	}
}

func TestInstallPutsTheEditorWhereTheHubKeepsIt(t *testing.T) {
	// Verifies the whole way: exactly the version asked for is installed for this architecture, into a folder that does
	// not exist yet, nothing else is left there, and the caller can follow the download without being flooded.
	unity := newFakeUnity(t)

	version, err := unity.install(context.Background(), wantedVersion)

	if err != nil || version != wantedVersion {
		t.Fatalf("got %q, %v", version, err)
	}
	unity.assertInstalled(t, wantedVersion)
	if query := unity.queries[0]; !strings.Contains(query, "version="+wantedVersion) || !strings.Contains(query, "architecture=ARM64") || !strings.Contains(query, "platform=MAC_OS") {
		t.Fatalf("asked for %q", query)
	}
	if text := strings.Join(unity.reports, "\n"); !strings.Contains(text, "50% of 0.0 GB") || len(unity.reports) > progressSteps+5 {
		t.Fatalf("%d reports:\n%s", len(unity.reports), text)
	}
}

func TestInstallTakesTheNewestLongTermVersionWhenNoneIsNamed(t *testing.T) {
	// Verifies that the highest version wins, not the one released last: older lines get fixes after a newer one is out.
	unity := newFakeUnity(t)
	unity.offer("6000.3.31f1", "6000.7.1f1", "6000.7.0f1")

	version, err := unity.install(context.Background(), "")

	if err != nil || version != "6000.7.1f1" {
		t.Fatalf("got %q, %v", version, err)
	}
	unity.assertInstalled(t, "6000.7.1f1")
	if !strings.Contains(unity.queries[0], "stream=LTS") || strings.Contains(unity.queries[0], "version=") {
		t.Fatalf("asked for %q", unity.queries[0])
	}
}

func TestInstallSaysWhenThereIsNoNewestVersion(t *testing.T) {
	// Verifies that the error reads well when no version was named and none is offered.
	unity := newFakeUnity(t)
	unity.offer()

	_, err := unity.install(context.Background(), "")

	if failure := asCLIError(t, err); !strings.Contains(failure.Message, "no download of the newest Unity") {
		t.Fatalf("got %+v", failure)
	}
}

func TestInstallStopsBeforeItAsksWhenItIsInterrupted(t *testing.T) {
	// Verifies the entry of this package with the folder of this machine: a caller who has stopped already gets an
	// interruption, and neither a download nor an error about the network.
	ctx, cancel := context.WithCancel(context.Background())
	cancel()

	_, err := Install(ctx, wantedVersion, func(string) {})

	if failure := asCLIError(t, err); failure.ErrorCode != "INTERRUPTED" || !errors.Is(err, context.Canceled) {
		t.Fatalf("got %+v", failure)
	}
}

func TestInstallBeginsAnewWhenADownloadIsTooLong(t *testing.T) {
	// Verifies that a file which is longer than the package is not taken for a part of it.
	unity := newFakeUnity(t)
	tooLong := append([]byte("something else"), unity.packageContent...)
	if err := writeFile(filepath.Join(unity.stagingFolder(), macPackageName), tooLong); err != nil {
		t.Fatal(err)
	}

	if _, err := unity.install(context.Background(), wantedVersion); err != nil {
		t.Fatal(err)
	}

	unity.assertInstalled(t, wantedVersion)
	if !slices.Equal(unity.ranges, []string{""}) {
		t.Fatalf("asked for %q", unity.ranges)
	}
}

func TestInstallGoesOnAfterALostConnection(t *testing.T) {
	// Verifies that a connection that breaks or falls silent is made again, that only the missing part is asked for, and
	// that a server which always sends everything is fine too.
	half := 500_000
	cases := map[string]struct {
		firstAnswer func(unity *fakeUnity, writer http.ResponseWriter, request *http.Request)
		ignoreRange bool
	}{
		"broken": {firstAnswer: func(*fakeUnity, http.ResponseWriter, *http.Request) { panic(http.ErrAbortHandler) }},
		"silent": {firstAnswer: func(_ *fakeUnity, _ http.ResponseWriter, request *http.Request) { <-request.Context().Done() }},
		"broken, server without ranges": {
			firstAnswer: func(*fakeUnity, http.ResponseWriter, *http.Request) { panic(http.ErrAbortHandler) }, ignoreRange: true,
		},
	}
	for name, testCase := range cases {
		t.Run(name, func(t *testing.T) {
			unity := newFakeUnity(t)
			unity.setup.silenceLimit = 500 * time.Millisecond
			whole := unity.serve
			unity.serve = func(writer http.ResponseWriter, request *http.Request) {
				if len(unity.ranges) > 1 {
					if testCase.ignoreRange {
						request.Header.Del("Range")
					}
					whole(writer, request)
					return
				}
				writer.Header().Set("Content-Length", fmt.Sprint(len(unity.packageContent)))
				_, _ = writer.Write(unity.packageContent[:half])
				_ = http.NewResponseController(writer).Flush()
				testCase.firstAnswer(unity, writer, request)
			}

			if _, err := unity.install(context.Background(), wantedVersion); err != nil {
				t.Fatal(err)
			}

			unity.assertInstalled(t, wantedVersion)
			if want := []string{"", fmt.Sprintf("bytes=%d-", half)}; !slices.Equal(unity.ranges, want) {
				t.Fatalf("asked for %q, want %q", unity.ranges, want)
			}
		})
	}
}

func TestInstallGoesOnFromAnInterruptedDownload(t *testing.T) {
	// Verifies that a download stopped by the caller stays, that the error says where, and that the next call asks only
	// for the rest and leaves nothing behind.
	unity := newFakeUnity(t)
	ctx, cancel := context.WithCancel(context.Background())
	defer cancel()
	half := 500_000
	whole := unity.serve
	unity.serve = func(writer http.ResponseWriter, request *http.Request) {
		writer.Header().Set("Content-Length", fmt.Sprint(len(unity.packageContent)))
		_, _ = writer.Write(unity.packageContent[:half])
		_ = http.NewResponseController(writer).Flush()
		for request.Context().Err() == nil && fileSize(filepath.Join(unity.stagingFolder(), macPackageName)) < int64(half) {
			time.Sleep(time.Millisecond)
		}
		cancel()
		<-request.Context().Done()
	}

	_, err := unity.install(ctx, wantedVersion)

	failure := asCLIError(t, err)
	if failure.ErrorCode != "INTERRUPTED" || !failure.SafeToRetry || failure.Details["Download"] != filepath.Join(unity.stagingFolder(), macPackageName) {
		t.Fatalf("got %+v", failure)
	}
	if names := namesIn(t, unity.setup.folder); !slices.Equal(names, []string{filepath.Base(unity.stagingFolder())}) {
		t.Fatalf("the folder of the Editors has %q", names)
	}

	unity.serve = whole
	unity.reports = nil
	if _, err := unity.install(context.Background(), wantedVersion); err != nil {
		t.Fatal(err)
	}
	unity.assertInstalled(t, wantedVersion)
	if last := unity.ranges[len(unity.ranges)-1]; len(unity.ranges) != 2 || last != fmt.Sprintf("bytes=%d-", half) {
		t.Fatalf("asked for %q", unity.ranges)
	}
	if !strings.Contains(strings.Join(unity.reports, "\n"), "Going on with the download of Unity "+wantedVersion+": 50%") {
		t.Fatalf("the reader does not learn that the download goes on: %q", unity.reports)
	}
}

func TestInstallKeepsADownloadThatWasNotCheckedToTheEnd(t *testing.T) {
	// Verifies that an interruption while the hash is counted does not make the package a damaged one.
	unity := newFakeUnity(t)
	ctx, cancel := context.WithCancel(context.Background())
	defer cancel()

	_, err := unity.setup.install(ctx, wantedVersion, func(line string) {
		if strings.HasPrefix(line, "Checking") {
			cancel()
		}
	})

	failure := asCLIError(t, err)
	if failure.ErrorCode != "INTERRUPTED" {
		t.Fatalf("got %+v", failure)
	}
	unity.assertLeft(t, failure, true)
}

func TestInstallEndsWhenItIsInterruptedWhileUnpacking(t *testing.T) {
	// Verifies that an interruption during the last long step is reported as one, that the unpacked files are deleted and
	// the finished download is not asked for again.
	unity := newFakeUnity(t)
	ctx, cancel := context.WithCancel(context.Background())
	defer cancel()
	unpack := unity.unpacking.unpack
	unity.unpacking.unpack = func(ctx context.Context, packagePath string, folder string) error {
		cancel()
		return errors.Join(unpack(ctx, packagePath, folder), errors.New("signal: killed"))
	}

	_, err := unity.install(ctx, wantedVersion)

	if failure := asCLIError(t, err); failure.ErrorCode != "INTERRUPTED" {
		t.Fatalf("got %+v", failure)
	}
	if names := namesIn(t, unity.stagingFolder()); !slices.Equal(names, []string{macPackageName, lockFileName}) {
		t.Fatalf("left %q", names)
	}
	unity.unpacking.unpack = unpack
	if _, err := unity.install(context.Background(), wantedVersion); err != nil {
		t.Fatal(err)
	}
	unity.assertInstalled(t, wantedVersion)
	if len(unity.ranges) != 1 {
		t.Fatalf("downloaded again: %q", unity.ranges)
	}
}

func asCLIError(t *testing.T, err error) clierrors.CLIError {
	t.Helper()
	if err == nil {
		t.Fatal("no error")
	}
	return clierrors.ClassifyError(err, clierrors.ErrorContext{Command: "launch", ProjectRoot: "<PROJECT_ROOT>"})
}

func TestInstallFailsWithoutAnEditorInPlace(t *testing.T) {
	// Verifies for each thing that can go wrong that the error names it and says what to do, that no Editor seems to be
	// installed, and that only a download the next attempt can use stays.
	broken := errors.New("broken")
	cases := map[string]struct {
		change       func(*testing.T, *fakeUnity)
		want         string
		wantPassing  bool
		wantDownload bool
	}{
		"version Unity does not have": {
			change: func(_ *testing.T, unity *fakeUnity) { unity.offer("6000.3.5f10") }, want: "offers no download",
		},
		"nothing for this architecture": {
			change: func(_ *testing.T, unity *fakeUnity) { unity.setup.architecture = "RISC_V" }, want: "offers no download",
		},
		"release service in trouble": {
			change: func(_ *testing.T, unity *fakeUnity) { unity.setup.releaseServiceURL += "/none" }, want: "release service", wantPassing: true,
		},
		"release service out of reach": {
			change: func(_ *testing.T, unity *fakeUnity) { unity.setup.releaseServiceURL = "https://127.0.0.1:1/releases" },
			want:   "release service", wantPassing: true,
		},
		"answer that is not about releases": {
			change: func(_ *testing.T, unity *fakeUnity) {
				unity.setup.releaseServiceURL = strings.Replace(unity.setup.releaseServiceURL, "/releases", "/Unity.pkg", 1)
			},
			want: "release service", wantPassing: true,
		},
		"address without encryption": {
			change: func(_ *testing.T, unity *fakeUnity) {
				download := unity.offered[1]["downloads"].([]any)[1].(map[string]any)
				download["url"] = "http://example.invalid/Unity.pkg"
			},
			want: "release service", wantPassing: true,
		},
		"package that is gone": {
			change: func(_ *testing.T, unity *fakeUnity) { unity.serve = http.NotFound }, want: "download of Unity " + wantedVersion + " failed",
		},
		"download server in trouble": {
			change: func(_ *testing.T, unity *fakeUnity) {
				unity.serve = func(writer http.ResponseWriter, _ *http.Request) { writer.WriteHeader(http.StatusBadGateway) }
			},
			want: "download of Unity " + wantedVersion + " failed", wantPassing: true,
		},
		"connection that keeps breaking": {
			change: func(_ *testing.T, unity *fakeUnity) {
				unity.serve = func(writer http.ResponseWriter, request *http.Request) {
					if len(unity.ranges) == 1 {
						writer.Header().Set("Content-Length", fmt.Sprint(len(unity.packageContent)))
						_, _ = writer.Write(unity.packageContent[:1000])
						_ = http.NewResponseController(writer).Flush()
					}
					panic(http.ErrAbortHandler)
				}
			},
			want: "download of Unity " + wantedVersion + " failed", wantPassing: true, wantDownload: true,
		},
		"damaged package": {
			change: func(_ *testing.T, unity *fakeUnity) { unity.packageContent[7]++ }, want: "damaged", wantPassing: true,
		},
		"package of somebody else": {
			change: func(_ *testing.T, unity *fakeUnity) {
				unity.setup.checkSigner = func(context.Context, string) error { return errNotSignedByUnity }
			},
			want: "not signed by Unity",
		},
		"package with a revoked certificate": {
			change: func(_ *testing.T, unity *fakeUnity) {
				unity.setup.checkSigner = func(context.Context, string) error { return fmt.Errorf("%w: since yesterday", errRevoked) }
			},
			want: "certificate was revoked",
		},
		"package with a certificate that may be revoked": {
			change: func(_ *testing.T, unity *fakeUnity) {
				unity.setup.checkSigner = func(context.Context, string) error { return fmt.Errorf("%w: no answer", errRevocationUnknown) }
			},
			want: "nobody answered", wantPassing: true, wantDownload: true,
		},
		"signature that cannot be checked": {
			change: func(_ *testing.T, unity *fakeUnity) {
				unity.setup.checkSigner = func(context.Context, string) error { return broken }
			},
			want: "was not installed", wantDownload: true,
		},
		"server that begins anew and never ends": {
			change: func(_ *testing.T, unity *fakeUnity) {
				whole := unity.serve
				unity.serve = func(writer http.ResponseWriter, request *http.Request) {
					request.Header.Del("Range")
					if len(unity.ranges) > 20 {
						whole(writer, request)
						return
					}
					writer.Header().Set("Content-Length", fmt.Sprint(len(unity.packageContent)))
					_, _ = writer.Write(unity.packageContent[:1000*(1+len(unity.ranges)%2)])
					_ = http.NewResponseController(writer).Flush()
					panic(http.ErrAbortHandler)
				}
			},
			want: "download of Unity " + wantedVersion + " failed", wantPassing: true, wantDownload: true,
		},
		"unknown size of the Editor": {
			change: func(_ *testing.T, unity *fakeUnity) {
				delete(unity.offered[1]["downloads"].([]any)[1].(map[string]any), "installedSize")
			},
			want: "release service", wantPassing: true,
		},
		"package that cannot be unpacked": {
			change: func(_ *testing.T, unity *fakeUnity) {
				unpack := unity.unpacking.unpack
				unity.unpacking.unpack = func(ctx context.Context, packagePath string, folder string) error {
					return errors.Join(unpack(ctx, packagePath, folder), broken)
				}
			},
			want: "was not installed", wantDownload: true,
		},
		"package without an Editor": {
			change: func(_ *testing.T, unity *fakeUnity) {
				unity.unpacking.unpack = func(_ context.Context, _ string, folder string) error {
					return writeFile(filepath.Join(folder, "Unity.pkg.tmp", "Payload", "readme"), nil)
				}
			},
			want: "not laid out as expected", wantDownload: true,
		},
		"full disk": {
			change: func(_ *testing.T, unity *fakeUnity) {
				needed := int64(len(unity.packageContent)) + 5_000_000 + spareBytes
				unity.setup.diskOf = oneDiskWith(needed - 1)
			},
			want: "not enough space",
		},
		"full disk and a download that had not begun": {
			change: func(t *testing.T, unity *fakeUnity) {
				if err := writeFile(filepath.Join(unity.stagingFolder(), macPackageName), nil); err != nil {
					t.Fatal(err)
				}
				unity.setup.diskOf = oneDiskWith(0)
			},
			want: "not enough space",
		},
	}
	for name, testCase := range cases {
		t.Run(name, func(t *testing.T) {
			unity := newFakeUnity(t)
			testCase.change(t, unity)

			_, err := unity.install(context.Background(), wantedVersion)

			failure := asCLIError(t, err)
			if failure.ErrorCode != "UNITY_EDITOR_INSTALL_FAILED" || !strings.Contains(failure.Message, testCase.want) || failure.Command != "launch" {
				t.Fatalf("got %+v, want something about %q", failure, testCase.want)
			}
			if failure.Retryable != testCase.wantPassing || len(failure.NextActions) == 0 {
				t.Fatalf("got %+v, want retryable %t and something to do", failure, testCase.wantPassing)
			}
			if !failure.Retryable && strings.Contains(failure.NextActions[0], "network") {
				t.Fatalf("waiting for the network does not help here: %+v", failure)
			}
			unity.assertLeft(t, failure, testCase.wantDownload)
			if _, err := os.Stat(filepath.Join(unity.setup.folder, wantedVersion)); !os.IsNotExist(err) {
				t.Fatalf("an Editor seems to be installed: %v", err)
			}
		})
	}
}

// assertLeft checks that a download stays only when wanted is true, and that the error says so and how to go on with it.
func (unity *fakeUnity) assertLeft(t *testing.T, failure clierrors.CLIError, wanted bool) {
	t.Helper()
	left := []string{}
	if wanted {
		left = []string{macPackageName, lockFileName}
	}
	if names := namesIn(t, unity.stagingFolder()); !slices.Equal(names, left) {
		t.Fatalf("left %q, want %q", names, left)
	}
	_, isNamed := failure.Details["Download"]
	saysHow := strings.Contains(strings.Join(failure.NextActions, " "), "--editor-version "+wantedVersion)
	if isNamed != wanted || saysHow != wanted {
		t.Fatalf("the error does not match what is left: %+v", failure)
	}
}

func TestInstallNeedsLessSpaceForTheRestOfADownload(t *testing.T) {
	// Verifies that what is downloaded already is not counted again as space that has to be free.
	unity := newFakeUnity(t)
	if err := writeFile(filepath.Join(unity.stagingFolder(), macPackageName), unity.packageContent[:900_000]); err != nil {
		t.Fatal(err)
	}
	unity.setup.diskOf = oneDiskWith(100_000 + 5_000_000 + spareBytes)

	if _, err := unity.install(context.Background(), wantedVersion); err != nil {
		t.Fatal(err)
	}

	unity.assertInstalled(t, wantedVersion)
}

func TestInstallCountsNoSpaceThatAKilledAttemptTakes(t *testing.T) {
	// Verifies that files an attempt had unpacked before it was killed are deleted before the free space is looked at:
	// the user should not have to make room for what this command deletes itself.
	unity := newFakeUnity(t)
	left := filepath.Join(unity.stagingFolder(), unpackedFolderName, "half")
	if err := writeFile(left, nil); err != nil {
		t.Fatal(err)
	}
	unity.setup.diskOf = func(string) (disk, error) {
		if exists(left) {
			return disk{}, nil
		}
		return disk{freeBytes: plentyOfSpace}, nil
	}

	if _, err := unity.install(context.Background(), wantedVersion); err != nil {
		t.Fatal(err)
	}

	unity.assertInstalled(t, wantedVersion)
}

func TestInstallDeletesOnlyItsOwnFiles(t *testing.T) {
	// Verifies that a file somebody else has put into the folder of an unfinished download survives, and that nothing of
	// the installation stays beside it.
	unity := newFakeUnity(t)
	if err := writeFile(filepath.Join(unity.stagingFolder(), "notes.txt"), []byte("mine")); err != nil {
		t.Fatal(err)
	}

	if _, err := unity.install(context.Background(), wantedVersion); err != nil {
		t.Fatal(err)
	}

	if names := namesIn(t, unity.stagingFolder()); !slices.Equal(names, []string{"notes.txt"}) {
		t.Fatalf("left %q", names)
	}
}

func TestInstallSaysWhatItCouldNotDelete(t *testing.T) {
	// Verifies what the caller learns when files cannot be deleted: that a package of somebody else is still there, which
	// no later attempt should go on from, and that an Editor is installed although gigabytes stay beside it.
	skipWithoutPermissions(t)
	cases := map[string]struct {
		change func(unity *fakeUnity, protect func() error)
		want   []string
		// wantEditor is true when the Editor has to be in its place all the same.
		wantEditor bool
	}{
		"package of somebody else": {
			change: func(unity *fakeUnity, protect func() error) {
				unity.setup.checkSigner = func(context.Context, string) error { return errors.Join(errNotSignedByUnity, protect()) }
			},
			want: []string{"not signed by Unity", "could not be deleted"},
		},
		"damaged package": {
			change: func(unity *fakeUnity, protect func() error) {
				damaged := slices.Clone(unity.packageContent)
				damaged[7]++
				unity.setup.diskOf = func(string) (disk, error) {
					return disk{freeBytes: plentyOfSpace}, errors.Join(writeFile(filepath.Join(unity.stagingFolder(), macPackageName), damaged), protect())
				}
			},
			want: []string{"damaged", "could not be deleted"},
		},
		"what the installation needed": {
			change: func(unity *fakeUnity, protect func() error) {
				unpack := unity.unpacking.unpack
				unity.unpacking.unpack = func(ctx context.Context, packagePath string, folder string) error {
					return errors.Join(unpack(ctx, packagePath, folder), protect())
				}
			},
			want: []string{"Unity " + wantedVersion + " is installed", "could not be deleted"}, wantEditor: true,
		},
	}
	for name, testCase := range cases {
		t.Run(name, func(t *testing.T) {
			unity := newFakeUnity(t)
			testCase.change(unity, func() error { return os.Chmod(unity.stagingFolder(), 0o555) })
			t.Cleanup(func() { _ = os.Chmod(unity.stagingFolder(), 0o755) })

			_, err := unity.install(context.Background(), wantedVersion)

			failure := asCLIError(t, err)
			for _, want := range testCase.want {
				if !strings.Contains(failure.Message, want) {
					t.Errorf("the message lacks %q: %+v", want, failure)
				}
			}
			if _, isNamed := failure.Details["Download"]; isNamed || !strings.Contains(strings.Join(failure.NextActions, " "), unity.stagingFolder()) {
				t.Errorf("the reader has to delete the folder, not to go on from it: %+v", failure)
			}
			hasEditor := exists(filepath.Join(unity.setup.folder, wantedVersion, macExecutable))
			if failure.Retryable || hasEditor != testCase.wantEditor {
				t.Errorf("the Editor is there: %t, and the same command would fail again: %+v", hasEditor, failure)
			}
		})
	}
}

func TestInstallLeavesWhatIsInItsPlace(t *testing.T) {
	// Verifies that nothing is downloaded over an Editor that another program has installed, nor over a folder of that
	// name with something else in it, and that both stay as they are. An earlier download is of no use once the Editor is
	// there, and unpacked files never are.
	cases := map[string]struct {
		file      string
		wantError string
		wantLeft  []string
	}{
		"Editor":         {file: macExecutable, wantLeft: []string{}},
		"something else": {file: "notes.txt", wantError: "cannot be found in it", wantLeft: []string{macPackageName, lockFileName}},
	}
	for name, testCase := range cases {
		t.Run(name, func(t *testing.T) {
			unity := newFakeUnity(t)
			path := filepath.Join(unity.setup.folder, wantedVersion, testCase.file)
			if err := errors.Join(
				writeFile(path, []byte("mine")),
				writeFile(filepath.Join(unity.stagingFolder(), macPackageName), unity.packageContent[:1000]),
				writeFile(filepath.Join(unity.stagingFolder(), unpackedFolderName, "half"), nil),
			); err != nil {
				t.Fatal(err)
			}

			_, err := unity.install(context.Background(), wantedVersion)

			if (err == nil) != (testCase.wantError == "") || err != nil && !strings.Contains(err.Error(), testCase.wantError) {
				t.Fatalf("got %v", err)
			}
			if content, err := os.ReadFile(path); err != nil || string(content) != "mine" {
				t.Fatalf("got %q, %v", content, err)
			}
			if left := namesIn(t, unity.stagingFolder()); len(unity.ranges) != 0 || !slices.Equal(left, testCase.wantLeft) {
				t.Fatalf("downloaded %q and left %q", unity.ranges, left)
			}
		})
	}
}

func TestInstallDoesNotDisturbAnotherOne(t *testing.T) {
	// Verifies that a second installation of the same version stops at once and leaves the download of the first alone.
	unity := newFakeUnity(t)
	download := filepath.Join(unity.stagingFolder(), macPackageName)
	if err := writeFile(download, []byte("first")); err != nil {
		t.Fatal(err)
	}
	lock, err := os.Create(filepath.Join(unity.stagingFolder(), lockFileName))
	if err != nil {
		t.Fatal(err)
	}
	defer func() { _ = lock.Close() }()
	if isMine, err := filelock.TryLock(lock); err != nil || !isMine {
		t.Fatal(err)
	}

	_, installErr := unity.install(context.Background(), wantedVersion)

	if failure := asCLIError(t, installErr); !strings.Contains(failure.Message, "Another uloop") || !failure.Retryable {
		t.Fatalf("got %+v", failure)
	}
	if content, err := os.ReadFile(download); err != nil || string(content) != "first" {
		t.Fatalf("got %q, %v", content, err)
	}
}

func TestInstallDoesNotTakeAFolderItCannotReadForAnEditor(t *testing.T) {
	// Verifies that a folder of the version that this user may not look into is an error, and not an Editor that is
	// installed already.
	skipWithoutPermissions(t)
	unity := newFakeUnity(t)
	target := filepath.Join(unity.setup.folder, wantedVersion)
	if err := errors.Join(os.MkdirAll(target, 0o755), os.Chmod(target, 0)); err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() { _ = os.Chmod(target, 0o755) })

	_, err := unity.install(context.Background(), wantedVersion)

	if failure := asCLIError(t, err); !strings.Contains(failure.Message, target) || !strings.Contains(failure.NextActions[0], "may read it") {
		t.Fatalf("got %+v", failure)
	}
}

// skipWithoutPermissions skips a test that needs a folder this user is kept out of.
func skipWithoutPermissions(t *testing.T) {
	t.Helper()
	if runtime.GOOS == "windows" || os.Geteuid() == 0 {
		t.Skip("the permissions of a folder do not stop this user")
	}
}

func TestInstallSaysWhenTheFolderIsNotTheUsers(t *testing.T) {
	// Verifies that a folder only an administrator may write to leads to Unity Hub, which can ask for a password.
	skipWithoutPermissions(t)
	unity := newFakeUnity(t)
	parent := filepath.Dir(unity.setup.folder)
	if err := os.MkdirAll(parent, 0o555); err != nil {
		t.Fatal(err)
	}
	// The Hub's settings can have the folder like this.
	unity.setup.folder += string(filepath.Separator)

	_, err := unity.install(context.Background(), wantedVersion)

	if failure := asCLIError(t, err); !strings.Contains(failure.Message, unity.setup.folder) || !strings.Contains(failure.NextActions[0], "Unity Hub") {
		t.Fatalf("got %+v", failure)
	}
}
