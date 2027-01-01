# GitHub Actions security policy

Remote GitHub Actions must be pinned to full commit SHAs. Version tags such as
`actions/checkout@v6` are not allowed in workflow files because tag movement can
change CI behavior without a repository diff.

When updating a pinned action:

1. Resolve the intended upstream tag to a commit SHA.
2. Replace the workflow `uses:` ref with the full 40-character SHA.
3. Run `go test ./internal/architecture -run 'TestWorkflowActions|TestPullRequestWorkflow' -count=1` from `cli/release-automation`.

For nested action paths such as `github/codeql-action/upload-sarif`, resolve the
tag against the action repository, not the nested action path.

A folded `run:` block (`run: >`) must contain no comment. YAML folds the whole
block into one command line, so a `#` there comments out every argument written
after it and the step keeps passing with those arguments silently dropped. Put
the explanation in a YAML comment above the step instead, or use a literal block
(`run: |`) where each line keeps its own newline.

Pull request workflows must not restore Go module caches through `setup-go`.
Use `cache: false` for `actions/setup-go` in workflows triggered by
`pull_request` or `pull_request_target`.

Do not add workflows triggered by `pull_request_target`. GitHub blocks that event in
public repositories unless an administrator allows it, and a blocked workflow ends as a
startup failure before any job runs, so nothing reports that its check is missing. Put the
check into a `pull_request` workflow and let it fail there.

Unity `actions/cache` steps in pull request workflows must stay behind the Unity
license secret guard so forked pull requests cannot use those cache entries.

`actions/checkout` steps in workflows triggered by `pull_request` or
`pull_request_target` must set `persist-credentials: false`. By default checkout
writes `GITHUB_TOKEN` into the local Git config, so any repository script or test
that the workflow runs from the pull request branch can read it. Release
workflows that genuinely push back to the repository are the only place where
credential persistence is appropriate.
