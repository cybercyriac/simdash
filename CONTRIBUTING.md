# Contributing to simdash

**English** | [Español](CONTRIBUTING.es.md)

Thanks for helping! Bug reports, ideas, themes, translations and code are all welcome, in English or Spanish. By taking part you agree to the [Code of Conduct](CODE_OF_CONDUCT.md).

**Security problems**: do not open an issue or a PR; follow [SECURITY.md](SECURITY.md).

## No personal data

Issues, PRs and commits are public. Before posting logs, screenshots, Forza dumps or `simdash.json`, remove:

- IP addresses, PC and Wi-Fi names, and paths with your user name (`C:\Users\...`);
- passwords (OBS), tokens, pairing codes and anything in `simdash-datos\` other than the lines of the log you need;
- real names, emails, player names and server chats.

In examples and tests use made-up values, such as `192.168.x.x`. Check the name and email git puts on your commits too: GitHub offers a private `noreply` address.

## Building

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download) and, for the web tests, [Node.js](https://nodejs.org) 22 or later. You do not need the game: demo mode makes up the telemetry, and it also runs on Linux and macOS.

```sh
dotnet build
# Demo with live reload of the web files: http://localhost:8080
dotnet run --project src/SimDash -f net10.0 -- --demo --dev
# The Windows exe
dotnet publish src/SimDash -f net10.0-windows10.0.22621.0 -r win-x64 -c Release -o artifacts/win-x64
```

The [Development](README.md#development-without-windows) section of the README has the other demo options, the screenshots and what is in each folder.

## Tests

```sh
dotnet test
cd tools
npm ci
npm test
```

CI runs the same on Windows for every PR, and it must pass. New logic needs tests. What only works on real Windows or in the game (keys, screen capture, shared memory) cannot be tested there: say in the PR what you tried by hand.

## Style

- Follow the code around you. There is no formatter: 4 spaces in C#, 2 in JavaScript, `Nullable` on, and no new compiler warnings.
- The phone web app is plain HTML/CSS/JS, with no framework and no build step. Pure logic goes in its own file, without the DOM, so Node can test it (like `drift.js`).
- Texts on the phone go in `src/SimDash/web/lang/`, with the same keys in all four languages (a test checks it). If you do not speak one, do your best and say so in the PR.
- Comments explain why, not what. Most C# comments are in Spanish; English is fine too.
- Docs have one file per language: change `README.md` and `README.es.md` together, and the same for the other pairs.
- Avoid new dependencies; if you need one, explain why and add its license to [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
- simdash only reads official telemetry and presses keys. Nothing that touches the game's process or that an anticheat could object to.

## Proposing a PR

1. For anything big, open an issue first so we agree on the idea before you spend time on it.
2. Fork the repo and create a branch from `main`.
3. Keep each PR to one topic, with short commit messages that say what changes.
4. Fill in the template: what, why, how you tested it, and screenshots if the UI changes.
5. Wait for CI and the review. Every change reaches `main` through a reviewed PR.

Your contribution is released under the project's [MIT License](LICENSE).

## Releases (maintainer)

Update `<Version>` in `src/SimDash/SimDash.csproj`, merge, then create the `vX.Y.Z` tag on `main` and push it. The [Release workflow](.github/workflows/release.yml) builds the exe, attests it and publishes the release with its SHA-256. If you already created the release by hand, it keeps your notes but **replaces the exe** with the one it built and updates the hash.
