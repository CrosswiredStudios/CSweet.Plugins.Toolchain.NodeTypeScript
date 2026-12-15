# Node TypeScript Toolchain

Executes the certified Node and TypeScript web build recipes declared by this provider in C-Sweet managed sandboxes.

## Contract

- Package ID: `com.csweet.toolchain.node-typescript`
- Version: `1.2.0`
- Provides: `toolchain.node-typescript.execute.v1`
- Activation: manual
- Requested platform capabilities: read targeted builds, claim an assigned build, renew its lease, and report validated outputs. Broker-derived identities and certified Office environments govern execution.
- Event subscriptions: none
- Network access: none

## Vite static sites

`vite.static.v1` requires a checked-in npm lockfile, a Vite dependency and a standard Vite build
script. Supported scripts run `vite build` directly or after `tsc`, `tsc -b` or `tsc --noEmit`.
Certification and production builds use the prepared offline cache. The provider packages `dist/index.html`
and its site assets. QA must separately verify browser behavior. This recipe runs no development server.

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

When a project restore reports `ENOTCACHED`, the provider requests missing tarballs over the existing Office build broker. The broker accepts only content pinned by the exact private source lockfile and approved for this project. The guest verifies SHA-512 again, seeds the temporary npm cache without install scripts, and repeats the offline install once. The source, lockfile, certification fixtures and network policy remain unchanged. Use Project Delivery to review new dependencies. This requires Headquarters with `npm-pinned-v1` support and certification of the updated provider.

Published releases include a Linux x64 `.cspb` and SHA-256 checksum. Import that published bundle through Settings > Plugins, review its four targeted build grants, then certify the adapter on an eligible Office image. Installation alone does not certify build capacity.

Office 0.14.0 prepares the required Node 24 runtime, exact offline fixture cache and Chromium. Certification requires that new image digest; older generic development images are insufficient. Runtime provenance records observed versions, and deterministic fixture captures wait for a rendered frame.
