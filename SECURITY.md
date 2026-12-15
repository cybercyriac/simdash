# Security

simdash runs a small web server on your home network that can press keys on your PC, so security bugs matter.

## Reporting a vulnerability

Please **do not open a public issue** for a security problem. Report it privately through GitHub:
**Security → Report a vulnerability** on <https://github.com/cybercyriac/simdash/security/advisories/new>.

Include what you found, how to reproduce it (steps, requests or a small script) and which simdash version you tested.
You will get an answer as soon as possible; once a fix is released the advisory is published with credit, if you want it.

## Supported versions

Only the latest release gets security fixes. Update to it before reporting.

## What simdash is designed for

simdash is meant for a **private home network**. Anyone who can reach its ports (8080/8443) on your network can open the
phone page and see the telemetry, by design. Acting on the PC (pressing keys, music, OBS, themes, the screen mirror) needs a
**paired** device: the PC shows a single-use 6-digit code, the phone gets a long random token, and the PC only stores its
hash (see the README, [Pairing and security](README.md#pairing-and-security)). The PC's own browser (`localhost`) does not
need pairing. The WebSocket and the API check `Origin` and `Host`, so another website cannot drive simdash, including
through DNS rebinding.

Keep the firewall rule on private networks only (see the
[Windows setup guide](docs/windows-setup.md#3-firewall-private-network-only)). Things that break that model, such as an
unpaired device pressing keys or seeing the mirror, guessing or bypassing the pairing code, being reachable from a public
network, another website in your browser pressing keys, or reading files from the PC, are vulnerabilities and worth
reporting. With `"emparejamiento": false` in `simdash.json` pairing is off and anyone on the network can press keys again:
that is the user's choice, not a vulnerability.
