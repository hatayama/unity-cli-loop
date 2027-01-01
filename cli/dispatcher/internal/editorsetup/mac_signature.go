package editorsetup

import (
	"compress/zlib"
	"context"
	"crypto/x509"
	"encoding/base64"
	"encoding/binary"
	"encoding/pem"
	"encoding/xml"
	"errors"
	"fmt"
	"io"
	"os"
	"os/exec"
	"path/filepath"
	"regexp"
	"strings"
	"time"
)

// unityTeamPattern matches the ids Apple gave Unity as a developer. The second one signed the Editors before 2024, when
// another company of the Unity group published them.
var unityTeamPattern = regexp.MustCompile(`\((?:9QW8UQUTAA|BVPN9UFA9B)\)`)

// checkMacSigner asks macOS who signed the package, and Apple whether the certificates were revoked. Why the second
// question: the answer to the first one does not say whether Apple could be reached.
func checkMacSigner(ctx context.Context, packagePath string) error {
	output, err := runPkgutil(ctx, "--check-signature", packagePath)
	if err := macSignerError(output, err); err != nil {
		return err
	}
	chains, err := packageCertificates(packagePath)
	if err != nil {
		return err
	}
	for _, chain := range chains {
		if err := askForRevocation(ctx, chain); err != nil {
			return err
		}
	}
	return nil
}

// macSignerError returns an error unless output, which is what macOS says about a signed package, names Unity as the signer.
func macSignerError(output string, runErr error) error {
	if runErr != nil && !isRefusal(runErr) {
		return commandError(output, runErr)
	}
	// Why the words as well: whether macOS reports a failure for these two is not documented.
	if strings.Contains(output, "revoked signature") {
		return commandError(output, errors.Join(errRevoked, runErr))
	}
	if runErr != nil || strings.Contains(output, "untrusted") || !unityTeamPattern.MatchString(output) {
		return commandError(output, errors.Join(errNotSignedByUnity, runErr))
	}
	return nil
}

// isRefusal reports whether a program of macOS has run to its end and failed. Otherwise it gave no answer at all.
func isRefusal(runErr error) bool {
	var ended *exec.ExitError
	return errors.As(runErr, &ended) && ended.Exited()
}

// askForRevocation returns nil only when Apple says that no certificate of the chain, whose first one is the signer's, was
// revoked.
func askForRevocation(ctx context.Context, chain []*x509.Certificate) error {
	folder, err := os.MkdirTemp("", "uloop-certificates-")
	if err != nil {
		return err
	}
	defer func() { _ = os.RemoveAll(folder) }()
	// Why not for today: a certificate expires, and what it signed before stays good. Apple answers for it all the same.
	moment := chain[0].NotBefore.Add(time.Hour).UTC().Format("2006-01-02-15:04:05")
	arguments := []string{"verify-cert", "-p", "basic", "-R", "ocsp", "-R", "require", "-d", moment}
	for index, certificate := range chain {
		path := filepath.Join(folder, fmt.Sprintf("%d.pem", index))
		content := pem.EncodeToMemory(&pem.Block{Type: "CERTIFICATE", Bytes: certificate.Raw})
		if err := os.WriteFile(path, content, 0o600); err != nil {
			return err
		}
		arguments = append(arguments, "-c", path)
	}
	command := exec.CommandContext(ctx, "/usr/bin/security", arguments...)
	command.WaitDelay = outputPatience
	output, err := command.CombinedOutput()
	return macRevocationError(string(output), err)
}

// macRevocationError says what the answer of macOS about a certificate means.
func macRevocationError(output string, runErr error) error {
	if runErr == nil {
		return nil
	}
	if isRefusal(runErr) && strings.Contains(output, "CERT_REVOKED") {
		return commandError(output, errRevoked)
	}
	return commandError(output, errors.Join(errRevocationUnknown, runErr))
}

const (
	// xarMagic is how the format of installer packages for macOS begins.
	xarMagic = 0x78617221
	// contentsLimit is far above the size of any table of contents, which holds no more than names and certificates.
	contentsLimit = 64 << 20
)

type xarHeader struct {
	Magic            uint32
	Size             uint16
	Version          uint16
	CompressedLength uint64
}

type xarContents struct {
	// A package has the signature twice, in an older and in a newer form.
	Signatures      []xarSignature `xml:"toc>signature"`
	NewerSignatures []xarSignature `xml:"toc>x-signature"`
}

type xarSignature struct {
	Certificates []string `xml:"KeyInfo>X509Data>X509Certificate"`
}

// packageCertificates returns the certificates of each signature in the package. Why they are read here: the program that
// checks the package does not give them out.
func packageCertificates(packagePath string) ([][]*x509.Certificate, error) {
	file, err := os.Open(packagePath)
	if err != nil {
		return nil, err
	}
	defer func() { _ = file.Close() }()
	var header xarHeader
	if err := binary.Read(file, binary.BigEndian, &header); err != nil || header.Magic != xarMagic {
		return nil, errors.Join(errors.New("the package is not in the format of macOS"), err)
	}
	if _, err := file.Seek(int64(header.Size), io.SeekStart); err != nil {
		return nil, err
	}
	content, err := zlib.NewReader(file)
	if err != nil {
		return nil, err
	}
	var contents xarContents
	if err := xml.NewDecoder(io.LimitReader(content, contentsLimit)).Decode(&contents); err != nil {
		return nil, err
	}
	chains := [][]*x509.Certificate{}
	for _, signature := range append(contents.Signatures, contents.NewerSignatures...) {
		chain, err := signature.chain()
		if err != nil {
			return nil, err
		}
		chains = append(chains, chain)
	}
	if len(chains) == 0 {
		return nil, errors.New("the package names no certificates")
	}
	return chains, nil
}

func (s xarSignature) chain() ([]*x509.Certificate, error) {
	if len(s.Certificates) == 0 {
		return nil, errors.New("a signature of the package names no certificates")
	}
	chain := []*x509.Certificate{}
	for _, encoded := range s.Certificates {
		// Why without white space: the text has line breaks in it.
		raw, err := base64.StdEncoding.DecodeString(strings.Join(strings.Fields(encoded), ""))
		if err != nil {
			return nil, err
		}
		certificate, err := x509.ParseCertificate(raw)
		if err != nil {
			return nil, err
		}
		chain = append(chain, certificate)
	}
	return chain, nil
}
