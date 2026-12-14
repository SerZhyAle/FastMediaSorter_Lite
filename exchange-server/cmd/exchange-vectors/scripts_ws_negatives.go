package main

import (
	"bufio"
	"bytes"
	"encoding/binary"
	"fmt"
	"io"
	"strings"
	"time"

	"fms/exchange-server/internal/config"
	"fms/exchange-server/internal/password"
	"fms/exchange-server/internal/rendezvous"
	"fms/exchange-server/internal/testkit"
)

// The WebSocket binding refusal vectors and pure-function tables of DEVICE-EXCHANGE 1.11 item EC
// (ticket FMSWIN-0739, RECOMMENDATIONS-2026-10-29 item EC, WEB-BINDING.md). Printed by `-ws-negatives`
// as a separate artifact so no adopted frames-v2.json moves.

const wsNegativesContractVersion = "1.11"

type wsNegativesFile struct {
	Contract          string           `json:"contract"`
	ContractVersion   string           `json:"contractVersion"`
	Sections          string           `json:"sections"`
	Rung              int              `json:"rung"`
	Producer          string           `json:"producer"`
	Commit            string           `json:"commit"`
	Notes             []string         `json:"notes"`
	UpgradeTranscript *transcript      `json:"upgradeTranscript"`
	MessageTranscript *transcript      `json:"messageTranscript"`
	OriginTable       []originTableRow `json:"originTable"`
	StaticPathTable   []staticPathRow  `json:"staticPathTable"`
}

type originTableInput struct {
	Origin        string   `json:"origin"`
	Host          string   `json:"host"`
	ListedOrigins []string `json:"listedOrigins,omitempty"`
}

type originTableRow struct {
	Name            string           `json:"name"`
	Input           originTableInput `json:"input"`
	Verdict         string           `json:"verdict"`
	OperatorAllowed bool             `json:"operatorAllowed"`
}

type staticPathRow struct {
	Name    string `json:"name"`
	Input   string `json:"input"`
	Verdict string `json:"verdict"`
}

func wsNegativesNotes() []string {
	return []string{
		"Produced by the real exchange server over TLS on loopback and by its pure classification functions (config.Admin.ClassifyOrigin, rendezvous.StaticPathAllowed). Separate from frames-v2.json so adopted corpora never move (RECOMMENDATIONS-2026-10-29 item EC).",
		"Upgrade refusals use the existing `http` step shape: `400` for refused openings, `403` for a disallowed Origin, `101` for an allowlisted Origin, and `101` carrying no Sec-WebSocket-Extensions when permessage-deflate was offered.",
		"Message-level refusals use item EC's optional `ws` and `code` members in this artifact only: `ws` records RFC 6455 opcode, fin, masked, rsv and (for oversize cases) payloadBytes + fillHex in place of raw payload bytes; `closed` carries `code` (the close status code sent by the server, or `abort`). Happy-path transcripts in frames-v2.json carry neither.",
		"originTable and staticPathTable are pure-function `{input, verdict}` rows replayable without starting a server.",
	}
}

func generateWSNegativesTranscript(commit string) (data []byte, err error) {
	defer func() {
		if r := recover(); r != nil {
			if f, ok := r.(genFailure); ok {
				err = f
				return
			}
			panic(r)
		}
	}()
	closeErr = nil
	if commit == "" {
		commit = "not recorded"
	}
	up, msg := scenarioWSNegatives()
	doc := wsNegativesFile{
		Contract:          contractID,
		ContractVersion:   wsNegativesContractVersion,
		Sections:          "WEB-BINDING websocket-binding and page-served-by-the-server, RECOMMENDATIONS-2026-10-29 item EC",
		Rung:              2,
		Producer:          producerName,
		Commit:            commit,
		Notes:             wsNegativesNotes(),
		UpgradeTranscript: up,
		MessageTranscript: msg,
		OriginTable:       buildOriginTable(),
		StaticPathTable:   buildStaticPathTable(),
	}
	data, err = render(doc)
	if err == nil {
		err = closeErr
	}
	return data, err
}

func scenarioWSNegatives() (*transcript, *transcript) {
	adminPassword := "AdminSecretPass1"
	adminHash, err := password.HashWith(adminPassword, testkit.Cheap())
	if err != nil {
		failf("admin hash: %v", err)
	}
	adminCfg := config.Admin{
		On:                     true,
		PasswordRecord:         adminHash,
		AllowedAddresses:       []string{"127.0.0.1"},
		Origins:                []string{"https://app.example"},
		SessionLifetimeMinutes: 15,
		PasswordFloor:          10,
	}
	r := newRig("ws-negatives", rigOpts{
		admin:  &adminCfg,
		logins: []string{account},
	})
	defer mustClose(r)

	up := r.newTranscript("ws-upgrade-refusals",
		"WebSocket upgrade refusals and extension non-negotiation over TLS (WEB-BINDING websocket-binding, item EC).")

	checkUpgrade := func(id, purpose, reqStr string, wantStatus int, note string) *httpStep {
		c, err := testkit.DialTLS(r.env.Addr, r.env.Fingerprint)
		if err != nil {
			failf("%s: dial tls: %v", id, err)
		}
		defer c.Close()
		up.mu.Lock()
		up.Streams = append(up.Streams, streamInfo{ID: id, Transport: "tls", Purpose: purpose})
		up.mu.Unlock()
		if _, err := io.WriteString(c, reqStr); err != nil {
			failf("%s: write upgrade: %v", id, err)
		}
		var rawResp bytes.Buffer
		buf := make([]byte, 1024)
		_ = c.SetReadDeadline(time.Now().Add(5 * time.Second))
		for !strings.Contains(rawResp.String(), "\r\n\r\n") {
			n, err := c.Read(buf)
			if n > 0 {
				rawResp.Write(buf[:n])
			}
			if err != nil {
				break
			}
		}
		respBytes := rawResp.Bytes()
		headEnd := bytes.Index(respBytes, []byte("\r\n\r\n"))
		if headEnd < 0 {
			failf("%s: incomplete HTTP response: %q", id, respBytes)
		}
		hs := parseHTTPResponse(reqStr, respBytes[:headEnd+4])
		if hs.Status != wantStatus {
			failf("%s: status %d, want %d", id, hs.Status, wantStatus)
		}
		up.add(step{Stream: id, Direction: c2s + " / " + s2c, HTTP: hs, Note: note})
		return hs
	}

	wsReq := func(method, proto, version, origin, extra string) string {
		var b strings.Builder
		fmt.Fprintf(&b, "%s /v2/ws HTTP/1.1\r\nHost: %s\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\n", method, publicEndpoint)
		if version != "" {
			fmt.Fprintf(&b, "Sec-WebSocket-Version: %s\r\n", version)
		}
		if proto != "" {
			fmt.Fprintf(&b, "Sec-WebSocket-Protocol: %s\r\n", proto)
		}
		if origin != "" {
			fmt.Fprintf(&b, "Origin: %s\r\n", origin)
		}
		if extra != "" {
			b.WriteString(extra)
		}
		b.WriteString("\r\n")
		return b.String()
	}

	checkUpgrade("upgrade-post", "POST method on /v2/ws", wsReq("POST", "fms-exchange-v2", "13", "https://"+publicEndpoint, ""), 400, "non-GET method refused 400")
	checkUpgrade("upgrade-head", "HEAD method on /v2/ws", wsReq("HEAD", "fms-exchange-v2", "13", "https://"+publicEndpoint, ""), 400, "HEAD method refused 400")
	checkUpgrade("upgrade-put", "PUT method on /v2/ws", wsReq("PUT", "fms-exchange-v2", "13", "https://"+publicEndpoint, ""), 400, "PUT method refused 400")
	checkUpgrade("upgrade-missing-subprotocol", "GET without Sec-WebSocket-Protocol", wsReq("GET", "", "13", "https://"+publicEndpoint, ""), 400, "missing subprotocol token refused 400")
	checkUpgrade("upgrade-wrong-subprotocol", "GET with wrong subprotocol version", wsReq("GET", "fms-exchange-v1", "13", "https://"+publicEndpoint, ""), 400, "unknown subprotocol refused 400")
	checkUpgrade("upgrade-wrong-version", "GET with WebSocket version 12", wsReq("GET", "fms-exchange-v2", "12", "https://"+publicEndpoint, ""), 400, "unsupported WebSocket version refused 400")
	checkUpgrade("upgrade-disallowed-origin", "GET with Origin outside Host and allowlist", wsReq("GET", "fms-exchange-v2", "13", "https://evil.example", ""), 403, "disallowed Origin refused 403")
	checkUpgrade("upgrade-listed-origin", "GET with allowlisted consumer Origin", wsReq("GET", "fms-exchange-v2", "13", "https://app.example", ""), 101, "listed Origin accepted 101 for consumer opening")
	hsExt := checkUpgrade("upgrade-no-extension", "GET offering permessage-deflate", wsReq("GET", "fms-exchange-v2", "13", "https://"+publicEndpoint, "Sec-WebSocket-Extensions: permessage-deflate\r\n"), 101, "permessage-deflate is never negotiated: 101 carries no Sec-WebSocket-Extensions")
	if strings.Contains(strings.ToLower(hsExt.ResponseHead), "sec-websocket-extensions") {
		failf("upgrade-no-extension negotiated an extension: %s", hsExt.ResponseHead)
	}

	msg := r.newTranscript("ws-message-refusals",
		"WebSocket message-level framing refusals over TLS with close codes 1000, 1002, 1003 and 1009 (WEB-BINDING websocket-binding, item EC).")

	rawMask := [4]byte{0x12, 0x34, 0x56, 0x78}
	maskBytes := func(payload []byte) []byte {
		out := make([]byte, len(payload))
		for i, b := range payload {
			out[i] = b ^ rawMask[i%4]
		}
		return out
	}
	lenField := func(n int, masked bool) []byte {
		var maskBit byte
		if masked {
			maskBit = 0x80
		}
		switch {
		case n < 126:
			return []byte{maskBit | byte(n)}
		case n <= 65535:
			return []byte{maskBit | 126, byte(n >> 8), byte(n)}
		default:
			f := make([]byte, 9)
			f[0] = maskBit | 127
			binary.BigEndian.PutUint64(f[1:], uint64(n))
			return f
		}
	}
	buildWSFrame := func(b0 byte, payload []byte, masked bool) []byte {
		out := append([]byte{b0}, lenField(len(payload), masked)...)
		if masked {
			out = append(out, rawMask[:]...)
			out = append(out, maskBytes(payload)...)
		} else {
			out = append(out, payload...)
		}
		return out
	}

	runMsgCase := func(id, purpose string, rawFrame []byte, meta *wsStep, payloadHex string, wantCode uint16, note string) {
		c, err := testkit.DialTLS(r.env.Addr, r.env.Fingerprint)
		if err != nil {
			failf("%s: dial tls: %v", id, err)
		}
		defer c.Close()
		msg.mu.Lock()
		msg.Streams = append(msg.Streams, streamInfo{ID: id, Transport: "tls", Purpose: purpose})
		msg.mu.Unlock()

		reqStr := wsReq("GET", "fms-exchange-v2", "13", "https://"+publicEndpoint, "")
		if _, err := io.WriteString(c, reqStr); err != nil {
			failf("%s: write upgrade: %v", id, err)
		}
		br := bufio.NewReader(c.Conn)
		var headBuf bytes.Buffer
		for {
			line, err := br.ReadBytes('\n')
			if err != nil {
				failf("%s: read upgrade: %v", id, err)
			}
			headBuf.Write(line)
			if bytes.Equal(line, []byte("\r\n")) {
				break
			}
		}
		hs := parseHTTPResponse(reqStr, headBuf.Bytes())
		if hs.Status != 101 {
			failf("%s: upgrade status %d, want 101", id, hs.Status)
		}
		msg.add(step{Stream: id, Direction: c2s + " / " + s2c, HTTP: hs})

		msg.add(step{Stream: id, Direction: c2s, Hex: payloadHex, WS: meta, Note: note})
		if _, err := c.Conn.Write(rawFrame); err != nil {
			failf("%s: write ws frame: %v", id, err)
		}

		// Read server Close frame and verify its code, then echo Close so server finishes cleanly.
		_ = c.SetReadDeadline(time.Now().Add(5 * time.Second))
		hdr := make([]byte, 2)
		if _, err := io.ReadFull(br, hdr); err != nil {
			failf("%s: read server close header: %v", id, err)
		}
		if hdr[0]&0x0f != 0x08 {
			failf("%s: expected close opcode 8, got %d", id, hdr[0]&0x0f)
		}
		n := int(hdr[1] & 0x7f)
		body := make([]byte, n)
		if _, err := io.ReadFull(br, body); err != nil {
			failf("%s: read server close body: %v", id, err)
		}
		if len(body) < 2 {
			failf("%s: server close had no status code", id)
		}
		gotCode := binary.BigEndian.Uint16(body[:2])
		if gotCode != wantCode {
			failf("%s: server closed with %d, want %d", id, gotCode, wantCode)
		}
		// Reply with Close so the server's close-wait ends immediately.
		_, _ = c.Conn.Write(buildWSFrame(0x88, []byte{byte(gotCode >> 8), byte(gotCode)}, true))
		msg.add(step{Stream: id, Direction: s2c, Closed: true, Code: fmt.Sprintf("%d", gotCode)})
	}

	// 1. Unmasked binary frame -> 1002
	samplePayload := []byte{0, 0, 0, 2, '{', '}'}
	runMsgCase("ws-unmasked-binary", "client sends unmasked binary frame (RFC 6455 5.1)",
		buildWSFrame(0x82, samplePayload, false),
		&wsStep{Opcode: 2, Fin: true, Masked: false}, hexOf(samplePayload), 1002,
		"unmasked client binary frame closes with 1002")

	// 2. RSV1 set without negotiated extension -> 1002
	runMsgCase("ws-rsv1", "client sets RSV1 bit without negotiated extension",
		buildWSFrame(0xC2, samplePayload, true),
		&wsStep{Opcode: 2, Fin: true, Masked: true, RSV: 1}, hexOf(samplePayload), 1002,
		"RSV1 bit set without extension closes with 1002")

	// 3. Text message -> 1003
	textPayload := []byte("hello")
	runMsgCase("ws-text-frame", "client sends text opcode 1 on binary envelope stream",
		buildWSFrame(0x81, textPayload, true),
		&wsStep{Opcode: 1, Fin: true, Masked: true}, hexOf(textPayload), 1003,
		"text message closes with 1003")

	// 4. Zero envelope length word -> 1002
	zeroWord := []byte{0, 0, 0, 0}
	runMsgCase("ws-zero-length-word", "envelope binary message with zero length word",
		buildWSFrame(0x82, zeroWord, true),
		&wsStep{Opcode: 2, Fin: true, Masked: true}, hexOf(zeroWord), 1002,
		"zero-length envelope word closes with 1002")

	// 5. Length above 1048580 cap -> 1009 (records payloadBytes + fillHex instead of 1 MB of hex)
	const oversizeCap uint64 = 1048581
	overHdr := make([]byte, 1+9+4)
	overHdr[0] = 0x82
	overHdr[1] = 0x80 | 127
	binary.BigEndian.PutUint64(overHdr[2:10], oversizeCap)
	copy(overHdr[10:14], rawMask[:])
	runMsgCase("ws-oversize-1009", "binary message declaring 1048581 bytes (one above cap)",
		overHdr,
		&wsStep{Opcode: 2, Fin: true, Masked: true, PayloadBytes: oversizeCap, FillHex: "00"}, "", 1009,
		"message above 1048580-byte cap closes with 1009 before reading payload")

	// 6. Client Close(1000) -> server answers 1000
	close1000 := []byte{0x03, 0xe8}
	runMsgCase("ws-client-close-1000", "client initiates clean Close(1000)",
		buildWSFrame(0x88, close1000, true),
		&wsStep{Opcode: 8, Fin: true, Masked: true}, hexOf(close1000), 1000,
		"client Close(1000) is answered with Close(1000)")

	// 7. Client Close(1005) -> forbidden on wire -> 1002
	close1005 := []byte{0x03, 0xed}
	runMsgCase("ws-client-close-1005", "client sends forbidden wire Close code 1005",
		buildWSFrame(0x88, close1005, true),
		&wsStep{Opcode: 8, Fin: true, Masked: true}, hexOf(close1005), 1002,
		"Close(1005) is forbidden on the wire and answered with 1002")

	return up, msg
}

func originRelationName(rel config.OriginRelation) string {
	switch rel {
	case config.OriginAbsent:
		return "absent"
	case config.OriginSameHost:
		return "same-host"
	case config.OriginListed:
		return "listed"
	default:
		return "rejected"
	}
}

func buildOriginTable() []originTableRow {
	listed := []string{"https://app.example", "https://remote.example:8443"}
	cases := []struct {
		name   string
		origin string
		host   string
	}{
		{"absent-native", "", "exchange.example.net:22022"},
		{"same-host-explicit-port", "https://exchange.example.net:22022", "exchange.example.net:22022"},
		{"same-host-default-443-on-origin", "https://exchange.example.net:443", "exchange.example.net"},
		{"same-host-default-443-on-host", "https://exchange.example.net", "exchange.example.net:443"},
		{"same-host-case-insensitive", "https://EXCHANGE.Example.Net:22022", "exchange.example.net:22022"},
		{"same-host-ipv6-compressed-vs-long", "https://[0:0:0:0:0:0:0:1]:22022", "[::1]:22022"},
		{"listed-origin-default-port", "https://app.example", "exchange.example.net:22022"},
		{"listed-origin-explicit-443", "https://app.example:443", "exchange.example.net:22022"},
		{"listed-origin-custom-port", "https://remote.example:8443", "exchange.example.net:22022"},
		{"rejected-other-host", "https://evil.example", "exchange.example.net:22022"},
		{"rejected-other-port", "https://exchange.example.net:22023", "exchange.example.net:22022"},
		{"rejected-null", "null", "exchange.example.net:22022"},
		{"rejected-http-scheme", "http://exchange.example.net:22022", "exchange.example.net:22022"},
		{"rejected-path", "https://exchange.example.net:22022/x", "exchange.example.net:22022"},
		{"rejected-trailing-slash", "https://exchange.example.net:22022/", "exchange.example.net:22022"},
		{"rejected-query", "https://exchange.example.net:22022?a=1", "exchange.example.net:22022"},
		{"rejected-fragment", "https://exchange.example.net:22022#admin", "exchange.example.net:22022"},
		{"rejected-userinfo", "https://user@exchange.example.net:22022", "exchange.example.net:22022"},
		{"rejected-trailing-dot-mismatch", "https://app.example.", "exchange.example.net:22022"},
		{"rejected-wildcard", "https://*.example.net", "exchange.example.net:22022"},
		{"rejected-port-zero", "https://exchange.example.net:0", "exchange.example.net:0"},
		{"rejected-port-overflow", "https://exchange.example.net:65536", "exchange.example.net:65536"},
		{"rejected-empty-host", "https://exchange.example.net:22022", ""},
	}
	adm := config.Admin{Origins: listed}
	rows := make([]originTableRow, 0, len(cases))
	for _, c := range cases {
		rel := adm.ClassifyOrigin(c.origin, c.host)
		rows = append(rows, originTableRow{
			Name:            c.name,
			Input:           originTableInput{Origin: c.origin, Host: c.host, ListedOrigins: listed},
			Verdict:         originRelationName(rel),
			OperatorAllowed: rel == config.OriginAbsent || rel == config.OriginSameHost,
		})
	}
	return rows
}

func buildStaticPathTable() []staticPathRow {
	cases := []struct {
		name string
		path string
	}{
		{"root-index", "/"},
		{"plain-html", "/index.html"},
		{"nested-js", "/assets/app.js"},
		{"utf8-percent-once", "/%C3%A9.txt"},
		{"traversal-plain", "/../secret.txt"},
		{"traversal-encoded", "/%2e%2e/secret.txt"},
		{"dot-file", "/.env"},
		{"dot-dir", "/.git/config"},
		{"double-encoded", "/%252e%252e/index.html"},
		{"backslash", `/assets\app.js`},
		{"encoded-slash", "/assets%2fapp.js"},
		{"nul-byte", "/index%00.html"},
		{"trailing-dot", "/index.html."},
		{"trailing-space", "/index.html%20"},
		{"short-name-83", "/INDEX~1.HTM"},
		{"windows-device-con", "/CON.txt"},
		{"windows-device-nul", "/nul.html"},
		{"directory-slash", "/assets/"},
		{"protocol-prefix-v2", "/v2/ws"},
		{"protocol-prefix-upper", "/V2/status.json"},
		{"private-key-ext", "/server.key"},
		{"private-pem-ext", "/cert.pem"},
		{"private-pem-middle", "/key.pem.txt"},
		{"private-ssh-stem", "/id_ed25519"},
		{"unknown-extension", "/archive.zip"},
	}
	rows := make([]staticPathRow, 0, len(cases))
	for _, c := range cases {
		v := "refused"
		if rendezvous.StaticPathAllowed(c.path) {
			v = "accepted"
		}
		rows = append(rows, staticPathRow{Name: c.name, Input: c.path, Verdict: v})
	}
	return rows
}
