# Pointer - `BROADCAST-RESOURCE`

| | |
| --- | --- |
| **Id** | `BROADCAST-RESOURCE` |
| **Version** | **2026-11-26, FMSWIN-0415 catch-up (slice S7):** every registry row of this product named here is at the catalog's current version. `BROADCAST-RESOURCE` 1.1 - Share Manager row `partial 1.1`: read none (partial at 1.1); item A re-read, conforms (closed port-forward dropped, no path no document, SPCH1 LAN first). Open: joint run with StreamsPlayer and the release run (FMSWIN-0252). Earlier reading (as written before 2026-11-26): 1.1, active (wire `schemaVersion` 1; read on 2026-11-20, ticket 252; earlier reading: 1.0 on 2026-10-20). Owner: FMS Companion and StreamsPlayer |
| **Home** | `broadcast-resource/README.md` in the shared contracts catalog |
| **Role here** | **producer** of the `.spres` document, its QR and the `SPCH1` quick link for a live broadcast: `src/FastMediaSorterCompanion/Core/BroadcastConfigBuilder.vb`, in the Share Manager (specification 196; plain HTTP through the worker's gateway, one resource per token). No reader here. Modern only |

## What this repository must do to stay conformant

- **The document.** `schemaVersion` 1, `kind` `broadcast`, `protocol` always `http`; the access paths ordered `lan`,
  `ipv6`, `portforward`, all under one `path`; `.fmscfg` is not touched and keeps its own schema.
- **A dead `portforward` path is left out (1.1 item A).** It is omitted only when the gateway confirmed it closed -
  `status.broadcastReachability` with `externalPortChecked = true` and `externalPortOpen = false` for the HTTP port,
  never the SFTP probe's verdict; a never-checked one stays. With no path left there is no document, QR or link -
  never an empty `accessPaths` - and the broadcasts window tells the person the broadcast has no address
  (`BroadcastConfigResult.NoAddress`).
- **Transport.** A `.spres` file is plain UTF-8 JSON without a BOM. A QR carries plain JSON when small and
  `SPRES1:` + base64(gzip(json)) above about 900 bytes, the same switch as `FMSCFG1:`.
- **The clipboard line is the lossy variant, on purpose.** `SPCH1 http://<best host>:<port>/b/<token>`: one
  address, no title, no expiry, no playlist flag, offered as a quick link and never as the primary export. The best
  host follows item A: the port-forward address only when that path is exported, otherwise the LAN address, and the
  IPv6 address only when there is no LAN address.
- **Evidence.** The producer's own bytes are pinned by `tests/Companion.Tests/BroadcastConfigBuilderTests.vb`.

## Where it stands

The registry row of this product and its dated exceptions say what is proven and what is open; this pointer never
repeats them. Specification 244 holds the clause-by-clause audit.
