package automation

import (
	"io"
	"os"
	"path/filepath"
	"strings"
	"testing"

	"github.com/hatayama/unity-cli-loop/dispatcher/attestation"
)

// The bundle in testdata/runner-attestation is the one published for
// uloop-project-runner-darwin-arm64.tar.gz of uloop-project-runner-v3.16.0, and these are the
// SHA-256 digest of that asset and the commit of that tag.
const (
	publishedRunnerAssetDigest = "c67a55d6827a670152615c07fc4d899c3fdd4f79b78629d8bdec9846095b8dc9"
	publishedRunnerTagCommit   = "e5bc7e97433639a50c354f02d9cfed42cfc9dac2"
)

func readAttestationFixture(t *testing.T, elements ...string) string {
	t.Helper()
	content, err := os.ReadFile(filepath.Join(elements...))
	if err != nil {
		t.Fatalf("read the attestation fixture: %v", err)
	}
	return strings.TrimSpace(string(content))
}

// Verifies the runner attestation verification of the plan's readiness check accepts a published
// project runner asset without being given a repository name, and refuses that asset's bundle for
// another commit or another asset, and a genuine bundle that the dispatcher workflow signed.
func TestRunnerAttestationVerificationOfPublishedReleases(t *testing.T) {
	runnerBundle := readAttestationFixture(t, "testdata", "runner-attestation", "bundle.json")
	dispatcherFixtures := filepath.Join("..", "..", "..", "dispatcher", "attestation", "testdata")
	dispatcherBundle := readAttestationFixture(t, dispatcherFixtures, "happy_bundle.json")
	dispatcherDigest := readAttestationFixture(t, dispatcherFixtures, "happy_asset_digest.txt")
	dispatcherCommit := readAttestationFixture(t, dispatcherFixtures, "happy_commit_sha.txt")

	// The dispatcher bundle must be valid for its own workflow, or its refusal below would not show
	// that the workflow is what the verification refuses.
	trustedMaterial, err := attestation.LoadEmbeddedTrustedMaterial()
	if err != nil {
		t.Fatalf("load the trusted root: %v", err)
	}
	if err := attestation.Verify(trustedMaterial, attestation.VerifyOptions{
		AssetDigest:       dispatcherDigest,
		BundleData:        []byte(dispatcherBundle),
		ExpectedCommitSHA: dispatcherCommit,
		Identity:          attestation.DispatcherPublishIdentity(),
	}); err != nil {
		t.Fatalf("the dispatcher fixture is not valid for the dispatcher workflow: %v", err)
	}

	tests := []struct {
		name      string
		digest    string
		bundle    string
		commit    string
		wantValid bool
	}{
		{name: "published runner asset", digest: publishedRunnerAssetDigest, bundle: runnerBundle, commit: publishedRunnerTagCommit, wantValid: true},
		{name: "another commit", digest: publishedRunnerAssetDigest, bundle: runnerBundle, commit: dispatcherCommit},
		{name: "another asset", digest: dispatcherDigest, bundle: runnerBundle, commit: publishedRunnerTagCommit},
		{name: "asset signed by the dispatcher workflow", digest: dispatcherDigest, bundle: dispatcherBundle, commit: dispatcherCommit},
	}

	deps := newUnityPackageReleaseReadinessDeps(t.TempDir(), io.Discard)
	for _, test := range tests {
		t.Run(test.name, func(t *testing.T) {
			err := deps.verifyRunnerAttestation(test.digest, []byte(test.bundle), test.commit)
			if (err == nil) != test.wantValid {
				t.Fatalf("err = %v, want valid = %t", err, test.wantValid)
			}
		})
	}
}
