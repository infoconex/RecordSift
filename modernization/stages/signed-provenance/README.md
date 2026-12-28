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

## Observed evidence

The first live run succeeded on source commit `3efd82698968d5aa5e1c60998b8f75ca1f926573`:

- [Push build, attestation and verification run 52193839779](https://github.com/infoconex/RecordSift/actions/runs/52193839779): all three jobs passed.
- [Draft PR build-only run 52193886166](https://github.com/infoconex/RecordSift/actions/runs/52193886166): Windows build passed without signing permissions.
- Signed archive SHA-256: `069bb3cc24532beb2289cfdf094c3b82ea97f39fc265aad22823a7bb543f348d`.
- Observed image: `windows-2022`, image version `20261213.394.1`; MSBuild `17.14.60.43110`; C# compiler `4.14.0-3.26424.7`; NuGet `8.0.1.101`; .NET Framework 4.8 targeting pack present.
- The archive contains all five production DLLs, all five PDBs and all five XML documentation files. Their individual sizes and SHA-256 values are in the retained `manifest.json`.
- The verifier accepted the expected workflow/ref/commit and rejected an archive with one appended byte.
- GitHub retained the evidence artifact until **2027-01-27**. The attestation statement records source repository digest and workflow digest as `3efd82698968d5aa5e1c60998b8f75ca1f926573`.

This is measured evidence that a stage output can be associated with its exact source and workflow and that altered bytes fail verification. It does not establish byte-for-byte repeatability across builds, correctness of source, safety of dependencies or an independent builder.
