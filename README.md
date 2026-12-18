# Node TypeScript Toolchain

Executes the certified Node and TypeScript web build recipes declared by this provider in C-Sweet managed sandboxes.

## Contract

- Package ID: `com.csweet.toolchain.node-typescript`
- Version: `1.3.0`
- Provides: `toolchain.node-typescript.execute.v1`
- Activation: manual
- Requested platform capabilities: read targeted builds, claim an assigned build, renew its lease, and report validated outputs. Broker-derived identities and certified Office environments govern execution.
- Event subscriptions: none
- Network access: none

## Project builds

All three recipes restore the checked-in npm lockfile offline, run the project's `npm run build`
and package `dist/index.html` and its assets. The team chooses the implementation and checks.
Each recipe declares an empty `projectRequirements` list. Only provider certification runs
the web game fixtures' lint, unit tests and Playwright smoke captures. A successful project
build makes no claim about those checks or independent QA.

## Develop

```powershell
dotnet test
dotnet run --project src/CSweet.Plugins.Toolchain.NodeTypeScript -- --self-test
```

The tests run entirely in memory and require no C-Sweet instance or credentials.

## Install

Keep `csweet-plugin.json` at the repository root. Import a reviewed GitHub commit in C-Sweet, or
clone this repository as an immediate child of C-Sweet's configured local agent catalog. Review
the exact manifest, grants, activation mode, and source before approving installation.

Built with `CSweet.Agent.SDK` 5.62.0.

Use Headquarters with the updated package broker before installing 1.3.0.
Only HTTP 403 with `X-CSweet-Package-Approval: required` identifies an unapproved
lockfile entry. A generic denial or HTTP 409 produces `build-authorization-interrupted`
and keeps the project's existing package permissions intact.

When a project restore reports `ENOTCACHED`, the provider requests missing tarballs over the existing Office build broker. The broker accepts only content pinned by the exact private source lockfile and approved for this project. The guest verifies SHA-512 again, seeds the temporary npm cache without install scripts, and repeats the offline install once. The source, lockfile, certification fixtures and network policy remain unchanged. Use Project Delivery to review new dependencies. This requires Headquarters with `npm-pinned-v1` support and certification of the updated provider.

Published releases include a Linux x64 `.cspb` and SHA-256 checksum. Import that published bundle through Settings > Plugins, review its four targeted build grants, then certify the adapter on an eligible Office image. Installation alone does not certify build capacity.

Office 0.14.0 prepares the required Node 24 runtime, exact offline fixture cache and Chromium. Certification requires that new image digest; older generic development images are insufficient. Runtime provenance records observed versions, and deterministic fixture captures wait for a rendered frame.
