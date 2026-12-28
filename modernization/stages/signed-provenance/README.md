# Signed provenance modernization experiment

**Tracking:** [RecordSift #363](https://github.com/infoconex/RecordSift/issues/363).  
**Starting stage:** [modernization/case-study at 68fdee8210f2cde71674250ce56d110b8ffeeac3](https://github.com/infoconex/RecordSift/tree/modernization/case-study).  
**Experiment branch:** modernization/363-signed-provenance. This branch is a temporary, unmerged test.

## What this tests

The Windows job restores the existing NuGet packages, rebuilds the five production projects in Release, and archives each production DLL plus available PDB and XML documentation. A manifest inside the archive records the exact source commit, runner, MSBuild, C# compiler, NuGet and targeting-pack path, plus the SHA-256 of every included file.

A separate job signs the archive with GitHub artifact attestations. A third job checks that the attestation identifies the expected repository, workflow, source branch and exact source commit. It also appends one byte to a copy and confirms the altered file is rejected.

This answers a practical modernization question: can a reviewer later verify which workflow and source commit produced a stage's recorded build output? It does not show that two builds produce identical bytes.

## Limits

The workflow is not an independent builder. It trusts the GitHub-hosted runner, repository workflow and GitHub/Sigstore attestation service. The signature binds the archive digest to the workflow identity and source details; it does not establish that the source is benign, that dependencies are safe, or that the build is reproducible.

The archive is an internal CI artifact only. The workflow does not create a NuGet package, publish anything, create a tag or release, or alter the existing release provenance gate. The result is limited to the tested stage commit and runner environment. Workflow artifacts expire after 30 days; the GitHub attestation is retained according to GitHub's service policy.

## Run and review

Push to the experiment branch to run the Windows build, signing and verification jobs. Opening the draft PR runs the Windows build but does not request signing permissions. Review the exact source commit, manifest, archive digest, verification JSON and tamper-rejection output in the run artifacts.

The experiment branch remains unmerged. A later decision can compare the result with the nuget.config stage and decide whether stage-specific attestations improve the repository's modernization record enough to justify the signing permissions and service dependency.
