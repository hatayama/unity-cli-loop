package editorsetup

import (
	"context"
	"crypto/md5" //nolint:gosec // Unity publishes this hash. It finds a damaged download; who made the file is what the signature says.
	"crypto/sha256"
	"crypto/sha512"
	"encoding/base64"
	"errors"
	"fmt"
	"hash"
	"io"
	"io/fs"
	"net/http"
	"os"
	"strings"
	"time"

	"github.com/hatayama/unity-cli-loop/dispatcher/internal/heldfile"
)

const (
	// fruitlessAttemptLimit is how many attempts in a row may bring nothing before the download is given up.
	fruitlessAttemptLimit = 3
	// progressSteps is how many reports a whole download makes.
	progressSteps = 20
)

var errSilence = errors.New("the download server stopped sending")

// download brings the package of a release to path. It goes on from what is there already, also after a lost connection.
func (s setup) download(ctx context.Context, wanted release, path string, report func(string)) error {
	progress := newProgress(wanted, report)
	fruitless := 0
	// Why the most ever and not the size before: a server that always begins anew could go up and down for ever.
	most := usableBytes(path, wanted)
	for {
		if fileSize(path) == wanted.downloadBytes {
			return nil
		}
		err := s.downloadRest(ctx, wanted, path, progress)
		if ctx.Err() != nil {
			return ctx.Err()
		}
		if err == nil {
			continue
		}
		if !isWorthRetrying(err) {
			return downloadError(wanted.version, err)
		}
		fruitless++
		if have := usableBytes(path, wanted); have > most {
			most, fruitless = have, 0
		}
		if fruitless == fruitlessAttemptLimit {
			return downloadError(wanted.version, err)
		}
		pause(ctx, s.reconnectPause)
	}
}

// downloadRest asks for what path lacks and adds it. It returns nil only when path is complete.
func (s setup) downloadRest(ctx context.Context, wanted release, path string, progress *progress) error {
	ctx, cancel := context.WithCancelCause(ctx)
	defer cancel(nil)
	silence := time.AfterFunc(s.silenceLimit, func() { cancel(errSilence) })
	defer silence.Stop()

	err := s.appendRest(ctx, wanted, path, progress, func() { silence.Reset(s.silenceLimit) })
	if errors.Is(context.Cause(ctx), errSilence) {
		return errSilence
	}
	return err
}

// appendRest is downloadRest without a limit for its patience. It calls onBytes whenever the server has sent something.
func (s setup) appendRest(ctx context.Context, wanted release, path string, progress *progress, onBytes func()) error {
	have := usableBytes(path, wanted)
	response, err := s.ask(ctx, wanted.address, have)
	if err != nil {
		return err
	}
	defer func() { _ = response.Body.Close() }()
	mode := os.O_CREATE | os.O_WRONLY | os.O_APPEND
	if response.StatusCode == http.StatusOK {
		// The server sends everything, whatever was asked for.
		mode = os.O_CREATE | os.O_WRONLY | os.O_TRUNC
		have = 0
	}
	file, err := os.OpenFile(path, mode, 0o644)
	if err != nil {
		return err
	}
	progress.startAt(have)
	body := readerFunc(func(buffer []byte) (int, error) {
		count, err := response.Body.Read(buffer)
		onBytes()
		progress.add(count)
		return count, err
	})
	_, copyErr := io.Copy(file, io.LimitReader(body, wanted.downloadBytes-have))
	if err := errors.Join(copyErr, file.Close()); err != nil {
		return err
	}
	if fileSize(path) != wanted.downloadBytes {
		return io.ErrUnexpectedEOF
	}
	return nil
}

// ask requests the file at address from the byte have on.
func (s setup) ask(ctx context.Context, address string, have int64) (*http.Response, error) {
	request, err := http.NewRequestWithContext(ctx, http.MethodGet, address, nil)
	if err != nil {
		return nil, err
	}
	// Why: a compressed answer would have other bytes than the ones that are counted here.
	request.Header.Set("Accept-Encoding", "identity")
	if have > 0 {
		request.Header.Set("Range", fmt.Sprintf("bytes=%d-", have))
	}
	response, err := s.client.Do(request)
	if err != nil {
		return nil, err
	}
	isRest := have > 0 && response.StatusCode == http.StatusPartialContent
	if response.StatusCode != http.StatusOK && !isRest {
		_ = response.Body.Close()
		return nil, statusError{code: response.StatusCode}
	}
	return response, nil
}

type readerFunc func([]byte) (int, error)

func (read readerFunc) Read(buffer []byte) (int, error) {
	return read(buffer)
}

// statusError is an answer of the download server that brings no file.
type statusError struct {
	code int
}

func (err statusError) Error() string {
	return fmt.Sprintf("the download server answered %d %s", err.code, http.StatusText(err.code))
}

// isWorthRetrying reports whether err can be gone a moment later: a lost connection or a server in trouble, but neither
// a file the server does not have nor a disk that takes no more.
func isWorthRetrying(err error) bool {
	var status statusError
	if errors.As(err, &status) {
		return status.code >= http.StatusInternalServerError || status.code == http.StatusTooManyRequests
	}
	var file *fs.PathError
	return !errors.As(err, &file)
}

func pause(ctx context.Context, duration time.Duration) {
	select {
	case <-ctx.Done():
	case <-time.After(duration):
	}
}

// usableBytes returns how much of the package is at path. A file that is longer than the package is not a part of it.
func usableBytes(path string, wanted release) int64 {
	if size := fileSize(path); size <= wanted.downloadBytes {
		return size
	}
	return 0
}

func fileSize(path string) int64 {
	info, err := os.Stat(path)
	if err != nil {
		return 0
	}
	return info.Size()
}

// progress reports how far a download is, a limited number of times.
type progress struct {
	version string
	total   int64
	bytes   int64
	step    int64
	started bool
	report  func(string)
}

func newProgress(wanted release, report func(string)) *progress {
	return &progress{version: wanted.version, total: wanted.downloadBytes, report: report}
}

// startAt takes over what is there already. Why it reports only once: a connection that is lost and made again is
// nothing the reader has to know.
func (p *progress) startAt(bytes int64) {
	p.bytes = bytes
	p.step = p.bytes * progressSteps / p.total
	if p.started {
		return
	}
	p.started = true
	if bytes == 0 {
		p.report(fmt.Sprintf("Downloading Unity %s (%s)...", p.version, gigabytes(p.total)))
		return
	}
	p.report(fmt.Sprintf("Going on with the download of Unity %s: %s", p.version, p.share()))
}

func (p *progress) add(count int) {
	p.bytes += int64(count)
	if step := p.bytes * progressSteps / p.total; step > p.step {
		p.step = step
		p.report(fmt.Sprintf("Downloading Unity %s: %s", p.version, p.share()))
	}
}

func (p *progress) share() string {
	return fmt.Sprintf("%d%% of %s", p.bytes*100/p.total, gigabytes(p.total))
}

func gigabytes(bytes int64) string {
	return fmt.Sprintf("%.1f GB", float64(bytes)/1e9)
}

// checkPackage returns an error unless the file at path is what Unity offered.
func (s setup) checkPackage(ctx context.Context, wanted release, path string) error {
	isWhole, err := hasIntegrity(ctx, path, wanted.integrity)
	if err != nil {
		return err
	}
	if !isWhole {
		return damagedError(wanted.version)
	}
	err = s.checkSigner(ctx, path)
	if errors.Is(err, errRevoked) {
		return revokedError(wanted.version, err)
	}
	if errors.Is(err, errRevocationUnknown) {
		return revocationUnknownError(wanted.version, err)
	}
	if errors.Is(err, errNotSignedByUnity) {
		return foreignPackageError(wanted.version, err)
	}
	return err
}

// deleteUseless deletes the package at path if err says that it is of no use, and returns err with what became of it. A
// package that could not be checked stays.
func deleteUseless(path string, err error) error {
	var reason Error
	if !errors.As(err, &reason) || !reason.isPackageUseless {
		return err
	}
	if err := heldfile.RemoveAll(path); err != nil {
		reason.message += fmt.Sprintf(" It could not be deleted: %v", err)
		reason.actions = append([]string{deleteAction(path)}, reason.actions...)
		// The next attempt would find the same file again.
		reason.isPassing = false
		return reason
	}
	reason.message += " It has been deleted."
	return reason
}

// hasIntegrity reports whether the file at path has the hash in integrity. A hash of a kind it does not know counts as
// right: the signature is checked as well, and Unity may come to publish another kind.
func hasIntegrity(ctx context.Context, path string, integrity string) (bool, error) {
	algorithm, want, _ := strings.Cut(integrity, "-")
	hashes := map[string]func() hash.Hash{"md5": md5.New, "sha256": sha256.New, "sha384": sha512.New384, "sha512": sha512.New}
	newHash, isKnown := hashes[algorithm]
	if !isKnown {
		return true, nil
	}
	file, err := os.Open(path)
	if err != nil {
		return false, err
	}
	defer func() { _ = file.Close() }()
	sum := newHash()
	content := readerFunc(func(buffer []byte) (int, error) {
		if ctx.Err() != nil {
			return 0, ctx.Err()
		}
		return file.Read(buffer)
	})
	if _, err := io.Copy(sum, content); err != nil {
		return false, err
	}
	return base64.StdEncoding.EncodeToString(sum.Sum(nil)) == want, nil
}
