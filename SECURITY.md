# Security & Code Signing Policy

## Supported Versions

| Version | Supported |
| ------- | --------- |
| `4.x` (Latest Release) | ✅ Yes |
| `< 4.0` | ❌ No — please upgrade to the latest release |

## Reporting a Vulnerability

If you discover a security issue or unexpected behavior in **iBOGY (`iBogy.exe`)** or **iBOGY Assist (`iBogyAssist.exe`)**, please report it responsibly:

- **GitHub Security Advisories:** Open a private advisory via the **Security** tab of `https://github.com/mostafasalem423/iBogy`.
- **Email:** `mostafasalem423@yahoo.com`

Please include the affected version, Windows build, steps to reproduce, and any relevant lines from `Logs\iBogy_*.log` (with personal paths removed).

---

## Code Signing Policy

Free code signing provided by [SignPath.io](https://signpath.io/), certificate by [SignPath Foundation](https://signpath.org/).

### Project Roles
- **Committers, Reviewers, and Approvers:** Mostafa Salem (`@mostafasalem423`) — project author and sole maintainer.

### Build Provenance & Integrity
- **License:** 100% free and open-source under the **GNU General Public License v3.0 (`GPL-3.0`)** — zero commercial dual-licensing and zero proprietary components (Windows system libraries excepted).
- **Source & Build Script:** Compiled directly from the public C# WinForms source in `iBogy_App/src/` and `iBogy_App/assist_src/` via `iBogy_App/Build_iBogy.bat` using Microsoft's built-in `.NET Framework 4.x` compiler (`csc.exe`).
- **Transparency:** Zero obfuscation, zero packers, zero Base64 encoded commands, and zero hidden update scripts. Every GitHub Release publishes exact **SHA-256** checksums for all distributed executables.
- **No Unsolicited Bundling:** Official upstream software and drivers are fetched directly from their vendors or designated user-supplied local/cloud folders (`Installers\` / `Drivers\`). No license keys, cracks, or adware are ever bundled with `iBogy.exe` or `iBogyAssist.exe`.

### Privacy Policy
This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it.

- **iBOGY** performs **zero silent telemetry** and never uploads personal files, browsing history, or documents.
- Diagnostics logs are saved locally in `Logs\iBogy_YYYYMMDD_HHmmss.log`.
- The optional anonymous error report upload (controlled explicitly by the user via preview & send consent) automatically strips Windows profile directories (`\Users\[USER]`), usernames (`[USER]`), email addresses (`[EMAIL]`), computer hostnames (`[PC]`), and private LAN IP addresses (`[IP]`) before submission.
