# Pointer - `LIVE-BROADCAST`

| | |
| --- | --- |
| **Id** | `LIVE-BROADCAST` |
| **Version** | LIVE-BROADCAST 1.9. Registry row: `partial 1.9` (FMSWIN-0415, slice S7). FMSWIN-0423 implements the password choice and endpoint selection rules of items R, Z, W and AA. Directory removal under item U is tracked by FMSWIN-0329. Owner: FastMediaSorter Android |
| **Home** | `live-broadcast/README.md` in the shared contracts catalog, with `11_live_broadcast_contract.md` and the amendment files `13` to `16` that bind beside it |
| **Role here** | **consumer** in the modern viewer (`src/LiveBroadcast/`, `src/LiveBroadcast_Form.vb`, `src/Main_Form.LiveBroadcast.vb`; one stream at a time), **producer** in the Share Manager (`src/LiveBroadcast/Producer/`, `src/FastMediaSorterCompanion/Core/`), and the relay, directory and cast carriage in `exchange-server/` under `DEVICE-EXCHANGE`. Modern only: the net48 fallback has no live surface |

## What this repository must do to stay conformant

- **Consumer (README section 1).** Start at the live edge with a small buffer and never let the delay grow: after a
  stall or a reconnect rejoin at the live edge. Resilience is bounded reconnects, not a deep buffer; the buffer
  comes from the endpoint's `targetLatencyMs`. One connection per listener, no gain of its own for a quiet
  producer, `isLive` read from the descriptor, no probing.
- **A deliberate end is read (1.5 items T and U, ticket L0329).** The relay's `410` and a tunnel `connect` refused
  `ended` end the broadcast - no further automatic attempt, "Connect again" stays; a `404`, or every endpoint
  refusing the connection, is an end only as the one reconnect right after a clean end of the body. A reset, a stall, a
  timeout, tunnel `unavailable` and a `404` before anything played are not ends. One place decides:
  `LiveBroadcastRunner.IsDeliberateEnd`.
- **Endpoint defaults (1.7 items V and W, ticket L0329).** The buffer target is the endpoint's own
  `targetLatencyMs`, else the HTTP top-level value, else the transport default (`RELAY` and `TUNNEL` 2000 ms); an
  endpoint without `mode` takes the descriptor's. Owner of both: `LiveEndpointSelector` / `LivePlaybackOptions`.
- **Reading a descriptor.** By name, unknown members skipped, `sourceId` one opaque string, an endpoint transport
  it does not play skipped, and the host of a `TUNNEL.inner` never dialled. A higher schema is refused cleanly and
  never partly used, with the `format-unsupported` row of `DEVICE-EXCHANGE`, naming `LIVE-BROADCAST`: no "update
  the app" demand and no minimum program version (1.1).
- **Missing endpoint transport (items W and AA).** The viewer tries unlabelled HTTP endpoints without a seal.
  It keeps the producer's order for all supported endpoints, including explicitly labelled HTTP over HTTPS.
- **Protected and sealed (items M and Q).** `auth` is answered with Digest at the producer and Basic inside TLS at
  the relay, and a password is never put in a URL. A sealed endpoint is never played as clear bytes: an unknown
  `seal.v` is skipped, a sealed `RELAY` goes through the consumer's own loopback proxy and a sealed `TUNNEL`
  through a TLS client that accepts only the pinned leaf.
- **Producer (README section 2).** Never publish a loopback address (no reachable LAN address means no broadcast
  and no descriptor); never offer `icy-metaint`; one descriptor for the link, the file and the barcode. A
  descriptor handed outside the account that carries a `RELAY` or `TUNNEL` endpoint is protected (item M). The keys
  of a sealed endpoint go only into a descriptor the person hands; a directory record carries `seal: {v}` and no
  key, and a key is never logged.
- **Outward password (items R and Z).** The form starts with a generated password. The person can replace it or
  choose no password explicitly. Typed passwords accept 1 to 64 Unicode code points without control characters.
- **Several streams (1.2).** A receiver that offers several simultaneous streams keeps decode, cancellation and
  failure state per `broadcastId`, keeps an ended slot with an explicit reconnect or replace action, and never
  silently substitutes another broadcaster. A receiver that offers one stream stays conformant.
- **Evidence.** The handshake of section 6 is the conformance evidence of a kind, run against a live broadcast and
  recorded as a dated registry note; the contract ships no vector file.

## Where it stands

The registry row of this product and its dated exceptions say what is proven and what is open; this pointer never
repeats them. Specification 244 holds the clause-by-clause audit.
