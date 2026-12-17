# Verification · LocalRDP MCP 1.2.0

Test environment: Windows 11 Pro x64, with a remote parent session. These checks cover a single setup. They do not establish compatibility with every Windows edition, application, display topology or reconnect sequence.

| Check | Observed result |
| --- | --- |
| [AI setup guide](install-agent.md) | The fresh-install snippet downloaded the public ZIP, checked its SHA-256 and all five EXEs, and extracted to a temporary directory. The Codex, DSH and Claude Code registration commands ran with isolated config roots. The read-only probe was checked separately against the existing tray. This did not exercise elevation, a new login or an end-to-end AI chat. |
| Stdio | Codex discovered 18 tools. The DSH 0.2.1-rc.2 MCP client plugin discovered 18 and read the connected child status. Claude Code reported Connected. |
| DSH configuration | The CLI and the desktop application's bundled CLI each composed one entry in the web profile. The Electron-only desktop profile and full model conversations were not exercised. |
| Bundle install | In a separate DSH home, the bundled CLI installed a local tarball through `dsh plugin --profile web add`. Both CLIs also composed the bundle in an isolated web profile. A clean second profile also installed the public GitHub tag v1.2.0 and resolved exactly one localrdp entry. No model call was made. |
| Reuse | Three independent clients connected to the same hidden child without starting a new login. |
| MCP versions | 2024-11-05, 2025-03-26, 2025-06-18 and 2025-11-25 each returned the requested version, successful ping, 18 tools and a connected child status. |
| Contention | Three test clients queued in order. A non-owner could not release the active lease. Process exit and idle expiry released control. |
| Accessibility | The test form exposed 13 nodes including its edit field and button. A second query by window ID read a background form without changing the foreground. No clicks or typing were used in this check. |
| Pointer isolation | In a single 1.1 test the child pointer moved 640 pixels while the main pointer, foreground window and last-input timestamp stayed unchanged in 214 samples during and after the move. Version 1.2 retains the off-screen check. The live pointer test was not repeated for this release. |

On a disposable, empty child desktop, run the tests from the installation folder in PowerShell 7. The first two commands perform protocol and connection checks. The third opens two blank child windows that close after 15 seconds when untouched.

```powershell
.\tests\Test-Mcp.ps1
.\tests\Test-Reuse.ps1
.\tests\Test-Mcp.ps1 -Tree
```

To test lease handoff, run `node tests/test-lease.cjs` from a separate built copy with no running tray. The diagnostic broker does not log in or send input. The optional `-PointerOnly` mode moves the child pointer once. `-Live` performs clicks and typing in TestPad. Use these modes only when the person at the computer has agreed to an input test and saved their work.
