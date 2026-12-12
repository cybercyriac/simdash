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

simdash is meant for a **private home network**. Anyone who can reach its ports (8080/8443) on your network can use the
phone page and press the configured keys, by design. Keep the firewall rule on private networks only (see the
[Windows setup guide](docs/windows-setup.md#3-firewall-private-network-only)). Things that break that model, such as being
reachable from a public network, another website in your browser pressing keys, or reading files from the PC, are
vulnerabilities and worth reporting.
