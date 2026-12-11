package automation

import (
	"context"
	"crypto/sha256"
	"encoding/hex"
	"fmt"
	"os"
	"path/filepath"
	"strings"

	"github.com/hatayama/unity-cli-loop/dispatcher/attestation"
)

const runnerReleaseRecoveryRunbook = "docs/release-recovery-runbook.md"

// verifyRunnerReleaseAttestations requires every asset of the project runner release to carry an
// attestation of the native CLI publish workflow made at the commit of the release tag. The
// dispatcher refuses to download a release whose attestations name another commit, and a published
// release cannot be repaired, so a mismatch fails the check and points at the recovery runbook
// instead of being waited out.
func verifyRunnerReleaseAttestations(ctx context.Context, deps unityPackageReleaseReadinessDeps, input unityPackageReleaseReadinessInput, tag string) error {
	tagCommit, err := deps.runOutput(ctx, "gh", "api", "repos/"+input.Repository+"/commits/"+tag, "--jq", ".sha")
	if err != nil {
		return err
	}
	tagCommit = strings.TrimSpace(strings.ReplaceAll(tagCommit, "\r", ""))
	if tagCommit == "" {
		return invalidRunnerAttestation(tag)
	}
	assets, err := deps.requiredAssets(ctx, input.RepoRoot, projectRunnerReleaseAssetsScript, tag)
	if err != nil || len(assets) == 0 {
		return invalidRunnerAttestation(tag)
	}

	directory, err := os.MkdirTemp("", "runner-release-attestations-")
	if err != nil {
		return err
	}
	defer func() { _ = os.RemoveAll(directory) }()
	for _, asset := range assets {
		if err := verifyRunnerAssetAttestation(ctx, deps, input.Repository, tag, tagCommit, filepath.Join(directory, asset), asset); err != nil {
			return err
		}
	}
	return nil
}

func verifyRunnerAssetAttestation(ctx context.Context, deps unityPackageReleaseReadinessDeps, repository string, tag string, tagCommit string, directory string, asset string) error {
	if err := os.Mkdir(directory, 0o700); err != nil {
		return err
	}
	bundle := asset + ".sigstore.json"
	if _, err := deps.runOutput(ctx, "gh", "release", "download", tag, "--repo", repository, "--pattern", asset, "--pattern", bundle, "--dir", directory); err != nil {
		return err
	}
	assetPath := filepath.Join(directory, asset)
	bundlePath := filepath.Join(directory, bundle)
	assetData, err := os.ReadFile(assetPath)
	if err != nil || len(assetData) == 0 {
		return invalidRunnerAttestation(asset)
	}
	bundleData, err := os.ReadFile(bundlePath)
	if err != nil || len(bundleData) == 0 {
		return invalidRunnerAttestation(asset)
	}

	digest := sha256.Sum256(assetData)
	if err := deps.verifyRunnerAttestation(hex.EncodeToString(digest[:]), bundleData, tagCommit); err != nil {
		return fmt.Errorf("%w: %w", invalidRunnerAttestation(asset), err)
	}
	return nil
}

// verifyRunnerAttestationByRepositoryID returns an error unless the project runner publish workflow
// of this repository signed the asset of the digest at the commit. The repository is matched by its
// numeric ID, not its name: a certificate keeps the name the repository had when it was signed, and
// a package can still pin a runner release that was signed before a rename.
func verifyRunnerAttestationByRepositoryID(assetDigest string, bundleData []byte, commitSHA string) error {
	trustedMaterial, err := attestation.LoadEmbeddedTrustedMaterial()
	if err != nil {
		return fmt.Errorf("load the attestation trusted root: %w", err)
	}
	return attestation.Verify(trustedMaterial, attestation.VerifyOptions{
		AssetDigest:       assetDigest,
		BundleData:        bundleData,
		ExpectedCommitSHA: commitSHA,
		Identity:          attestation.ProjectRunnerPublishIdentity(),
	})
}

func invalidRunnerAttestation(subject string) error {
	return fmt.Errorf("project runner release attestation is invalid for %s; see %s for recovery steps", subject, runnerReleaseRecoveryRunbook)
}
