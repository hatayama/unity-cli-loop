package editorsetup

import (
	"bytes"
	"compress/zlib"
	"context"
	"crypto/ecdsa"
	"crypto/elliptic"
	"crypto/rand"
	"crypto/x509"
	"crypto/x509/pkix"
	"encoding/base64"
	"encoding/binary"
	"errors"
	"math/big"
	"os"
	"os/exec"
	"path/filepath"
	"runtime"
	"strings"
	"testing"
	"time"
)

// newCertificate returns a certificate that no issuer knows about.
func newCertificate(t *testing.T, name string) *x509.Certificate {
	t.Helper()
	key, err := ecdsa.GenerateKey(elliptic.P256(), rand.Reader)
	if err != nil {
		t.Fatal(err)
	}
	template := &x509.Certificate{
		SerialNumber: big.NewInt(1), Subject: pkix.Name{CommonName: name},
		NotBefore: time.Now().AddDate(-2, 0, 0), NotAfter: time.Now().AddDate(-1, 0, 0),
	}
	raw, err := x509.CreateCertificate(rand.Reader, template, template, &key.PublicKey, key)
	if err != nil {
		t.Fatal(err)
	}
	certificate, err := x509.ParseCertificate(raw)
	if err != nil {
		t.Fatal(err)
	}
	return certificate
}

// signatureText is a signature in the table of contents of a package, in the form macOS writes.
func signatureText(element string, certificates ...*x509.Certificate) string {
	text := "<" + element + ` style="RSA"><KeyInfo xmlns="http://www.w3.org/2000/09/xmldsig#"><X509Data>`
	for _, certificate := range certificates {
		encoded := base64.StdEncoding.EncodeToString(certificate.Raw)
		text += "<X509Certificate>" + encoded[:72] + "\n" + encoded[72:] + "\n</X509Certificate>"
	}
	return text + "</X509Data></KeyInfo></" + element + ">"
}

// packageWith returns the path of a package that is nothing but its table of contents.
func packageWith(t *testing.T, contents string) string {
	t.Helper()
	var compressed bytes.Buffer
	writer := zlib.NewWriter(&compressed)
	if _, err := writer.Write([]byte(`<?xml version="1.0" encoding="UTF-8"?><xar><toc>` + contents + "</toc></xar>")); err != nil {
		t.Fatal(err)
	}
	if err := writer.Close(); err != nil {
		t.Fatal(err)
	}
	// The header of a package has more than what is read of it.
	content := binary.BigEndian.AppendUint32(nil, xarMagic)
	content = binary.BigEndian.AppendUint16(content, 28)
	content = binary.BigEndian.AppendUint16(content, 1)
	content = binary.BigEndian.AppendUint64(content, uint64(compressed.Len()))
	content = append(content, make([]byte, 12)...)
	path := filepath.Join(t.TempDir(), "Unity.pkg")
	if err := os.WriteFile(path, append(append(content, compressed.Bytes()...), "the files"...), 0o644); err != nil {
		t.Fatal(err)
	}
	return path
}

func TestPackageCertificates(t *testing.T) {
	// Verifies that the certificates of both signatures of a package are found, the signer's first, and that a package
	// without any is an error: nobody could be asked about them.
	signer, issuer := newCertificate(t, "signer"), newCertificate(t, "issuer")

	chains, err := packageCertificates(packageWith(t, "<file><name>Bom</name></file>"+
		signatureText("signature", signer, issuer)+signatureText("x-signature", issuer)))

	if err != nil || len(chains) != 2 || len(chains[0]) != 2 || len(chains[1]) != 1 ||
		!chains[0][0].Equal(signer) || !chains[0][1].Equal(issuer) || !chains[1][0].Equal(issuer) {
		t.Fatalf("got %d chains, %v", len(chains), err)
	}
	foreign := filepath.Join(t.TempDir(), "foreign")
	if err := writeFile(foreign, []byte("something else, and long enough for a header")); err != nil {
		t.Fatal(err)
	}
	for name, path := range map[string]string{
		"no signature": packageWith(t, ""), "no certificate": packageWith(t, signatureText("signature", signer)+signatureText("x-signature")),
		"broken certificate": packageWith(t, "<signature><KeyInfo><X509Data><X509Certificate>AAAA</X509Certificate></X509Data></KeyInfo></signature>"),
		"no package":         foreign, "no file": foreign + "2",
	} {
		if chains, err := packageCertificates(path); err == nil {
			t.Errorf("%s: got %d chains and no error", name, len(chains))
		}
	}
}

func TestMacRevocationError(t *testing.T) {
	// Verifies that only a clear answer counts: each other one leaves open whether the certificate was revoked.
	refusal := exec.Command(os.Args[0], "-no-such-flag").Run()
	cases := map[string]struct {
		output string
		runErr error
		want   error
	}{
		"not revoked": {output: "...certificate verification successful."},
		"revoked":     {output: "Cert Verify Result: CSSMERR_TP_CERT_REVOKED", runErr: refusal, want: errRevoked},
		"no answer":   {output: "Cert Verify Result: revocation check not successful for each cert", runErr: refusal, want: errRevocationUnknown},
		"not asked":   {runErr: errors.New("operation not permitted"), want: errRevocationUnknown},
	}
	for name, testCase := range cases {
		err := macRevocationError(testCase.output, testCase.runErr)
		if !errors.Is(err, testCase.want) || testCase.want == nil && err != nil || errors.Is(err, errRevoked) != (testCase.want == errRevoked) {
			t.Errorf("%s: got %v, want %v", name, err, testCase.want)
		}
	}
}

func TestThisMachineDoesNotTrustACertificateNobodyAnswersFor(t *testing.T) {
	// Verifies with the program of macOS, and without it on other systems, that no answer is not taken for a good one. The
	// certificate names nobody who could be asked, so that the test needs no network.
	err := askForRevocation(context.Background(), []*x509.Certificate{newCertificate(t, "signer")})

	if !errors.Is(err, errRevocationUnknown) || strings.Contains(err.Error(), "Cert Verify Result") != (runtime.GOOS == "darwin") {
		t.Fatalf("got %v", err)
	}
}
