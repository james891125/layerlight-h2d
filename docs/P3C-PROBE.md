# P3C LAN MQTT compatibility probe

Experimental **read-only diagnostic**, on branch **p3c-probe**. The original H2D application on main remains unchanged.

The objective is to determine whether a Bambu Lab P3C accepts the project's **verified LAN MQTT/TLS** connection and which MQTT status fields it reports. No P3C-specific tool mappings are assumed.

## Run on 64-bit Windows

Requirements: .NET Framework 4.8, PowerShell 7, and an official Bambu Studio installed at the default location. Build checks the reviewed SHA-256 for the bundled printer CA. If it differs, the build stops rather than skipping certificate verification.

1. Check out branch p3c-probe (or download that branch as ZIP).
2. Start PowerShell 7 in the project directory.
3. Run: ./build-p3c-probe.ps1
4. Run: ./P3C-Probe/LayerLight-P3C-Probe.exe
5. Enter the P3C's **local IPv4** and **LAN Access Code** in your console. The access code is masked and is not stored.
6. Keep the probe open while P3C is idle, and optionally during an ordinary print or automatic tool change, to discover additional fields. Press Enter to stop.

The probe uses the original src/PrinterLink.cs without changes: verified printer TLS, username bblp, authenticated MQTT subscription, and a pushing.pushall status request. It does **not** send print, motion, heating, light, or other control commands.

It does not enable LAN Only or Developer Mode or change printer settings. If P3C firmware rejects LAN MQTT, the probe reports a connection error.

## What to share

- FIELD lines: field names and data types, no values.
- METRIC lines: small allowlist of numeric progress, layer, temperature, and similar fields. No job titles, tool identifiers, device serials, or credentials.
- CONNECTION lines: text status, no printer IP, serial number or access code.

Review the output before sharing. **Never share LAN Access Code, passwords, Bambu Cloud tokens, full printer serial, raw MQTT packets, or configuration files.**

## Interpretation

- CONNECTION TLS ...: printer certificate identity verified, not yet a guarantee data is received.
- CONNECTION 等待機器資料: MQTT subscription accepted.
- FIELD print...: at least one MQTT report parsed.
- Status and tool-related fields can appear in different partial reports; capture idle and normal printing states.

The unknown P3C tool mapping will require a second step with locally verified, narrowly scoped values. Field names alone do not demonstrate correct tool IDs.

This fork inherited upstream's lack of explicit software license; don't assume public source code grants redistribution rights.
