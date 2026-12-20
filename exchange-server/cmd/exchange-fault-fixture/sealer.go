package main

import (
	"crypto/aes"
	"crypto/cipher"
	"crypto/ecdh"
	"crypto/hmac"
	"crypto/rand"
	"crypto/sha256"
	"encoding/base64"
	"encoding/json"
	"errors"
	"fmt"
	"io"

	"fms/exchange-server/internal/wire"
)

const (
	hpkeInfo     = "fmsx-e2e-v1"
	hpkeModeAuth = 0x02
)

var (
	b64       = base64.RawURLEncoding
	kemSuite  = []byte{'K', 'E', 'M', 0x00, 0x10}
	hpkeSuite = []byte{'H', 'P', 'K', 'E', 0x00, 0x10, 0x00, 0x01, 0x00, 0x01}
)

// DeviceKey holds the fixture peer's P-256 identity for sealing and opening E2E boxes.
type DeviceKey struct {
	Priv *ecdh.PrivateKey
	KEM  string
}

// Recipient identifies a box recipient by deviceId and its uncompressed P-256 public point.
type Recipient struct {
	DeviceID string `json:"deviceId"`
	KEM      string `json:"kem"`
}

// GenerateDeviceKey creates a fresh P-256 keypair.
func GenerateDeviceKey() (*DeviceKey, error) {
	priv, err := ecdh.P256().GenerateKey(rand.Reader)
	if err != nil {
		return nil, err
	}
	return &DeviceKey{
		Priv: priv,
		KEM:  b64.EncodeToString(priv.PublicKey().Bytes()),
	}, nil
}

// WireKey returns the wire.E2EKey representation for enroll/register.
func (d *DeviceKey) WireKey() *wire.E2EKey {
	return &wire.E2EKey{V: wire.E2EKeyVersion, KEM: d.KEM}
}

type boxKey struct {
	To  string `json:"to"`
	Enc string `json:"enc"`
	WK  string `json:"wk"`
}

type boxDoc struct {
	V       int      `json:"v"`
	From    string   `json:"from"`
	FromKey string   `json:"fromKey"`
	N       string   `json:"n"`
	CT      string   `json:"ct"`
	Keys    []boxKey `json:"keys"`
}

func hkdfExtract(salt, ikm []byte) []byte {
	m := hmac.New(sha256.New, salt)
	m.Write(ikm)
	return m.Sum(nil)
}

func hkdfExpand(prk, info []byte, n int) []byte {
	var out, t []byte
	for i := byte(1); len(out) < n; i++ {
		m := hmac.New(sha256.New, prk)
		m.Write(t)
		m.Write(info)
		m.Write([]byte{i})
		t = m.Sum(nil)
		out = append(out, t...)
	}
	return out[:n]
}

func labeledExtract(suite, salt []byte, label string, ikm []byte) []byte {
	li := append(append(append([]byte("HPKE-v1"), suite...), label...), ikm...)
	return hkdfExtract(salt, li)
}

func labeledExpand(suite, prk []byte, label string, info []byte, n int) []byte {
	li := []byte{byte(n >> 8), byte(n)}
	li = append(append(append(append(li, "HPKE-v1"...), suite...), label...), info...)
	return hkdfExpand(prk, li, n)
}

func kemSecret(dh, kemContext []byte) []byte {
	prk := labeledExtract(kemSuite, nil, "eae_prk", dh)
	return labeledExpand(kemSuite, prk, "shared_secret", kemContext, 32)
}

func keySchedule(shared, info []byte) (key, nonce []byte) {
	pskIDHash := labeledExtract(hpkeSuite, nil, "psk_id_hash", nil)
	infoHash := labeledExtract(hpkeSuite, nil, "info_hash", info)
	ctx := append(append([]byte{hpkeModeAuth}, pskIDHash...), infoHash...)
	secret := labeledExtract(hpkeSuite, shared, "secret", nil)
	return labeledExpand(hpkeSuite, secret, "key", ctx, 16), labeledExpand(hpkeSuite, secret, "base_nonce", ctx, 12)
}

func newAEAD(key []byte) (cipher.AEAD, error) {
	b, err := aes.NewCipher(key)
	if err != nil {
		return nil, err
	}
	return cipher.NewGCM(b)
}

func authEncap(skE, skS *ecdh.PrivateKey, pkR *ecdh.PublicKey, aad, ck []byte) (enc, wk []byte, err error) {
	d1, err := skE.ECDH(pkR)
	if err != nil {
		return nil, nil, err
	}
	d2, err := skS.ECDH(pkR)
	if err != nil {
		return nil, nil, err
	}
	enc = skE.PublicKey().Bytes()
	kctx := append(append(append([]byte(nil), enc...), pkR.Bytes()...), skS.PublicKey().Bytes()...)
	key, nonce := keySchedule(kemSecret(append(d1, d2...), kctx), []byte(hpkeInfo))
	g, err := newAEAD(key)
	if err != nil {
		return nil, nil, err
	}
	return enc, g.Seal(nil, nonce, ck, aad), nil
}

func authDecap(enc []byte, skR *ecdh.PrivateKey, pkS *ecdh.PublicKey, aad, wk []byte) ([]byte, error) {
	pkE, err := ecdh.P256().NewPublicKey(enc)
	if err != nil {
		return nil, err
	}
	d1, err := skR.ECDH(pkE)
	if err != nil {
		return nil, err
	}
	d2, err := skR.ECDH(pkS)
	if err != nil {
		return nil, err
	}
	kctx := append(append(append([]byte(nil), enc...), skR.PublicKey().Bytes()...), pkS.Bytes()...)
	key, nonce := keySchedule(kemSecret(append(d1, d2...), kctx), []byte(hpkeInfo))
	g, err := newAEAD(key)
	if err != nil {
		return nil, err
	}
	return g.Open(nil, nonce, wk, aad)
}

// SealBox seals one JSON payload under DEVICE-EXCHANGE item DH for the named recipients.
func SealBox(fromID string, from *DeviceKey, to []Recipient, context string, payload []byte) (json.RawMessage, error) {
	box, _, err := sealBoxWithKey(fromID, from, to, context, payload)
	return box, err
}

// sealBoxWithKey is SealBox that also hands back the content key.
func sealBoxWithKey(fromID string, from *DeviceKey, to []Recipient, context string, payload []byte) (json.RawMessage, []byte, error) {
	if from == nil || from.Priv == nil {
		return nil, nil, errors.New("sealer: sender key is nil")
	}
	if len(payload) == 0 || payload[0] != '{' || !json.Valid(payload) {
		return nil, nil, errors.New("sealer: payload must be a JSON object")
	}
	if len(to) == 0 {
		return nil, nil, errors.New("sealer: at least one recipient is required")
	}
	ck := make([]byte, 32)
	n := make([]byte, 12)
	if _, err := io.ReadFull(rand.Reader, ck); err != nil {
		return nil, nil, err
	}
	if _, err := io.ReadFull(rand.Reader, n); err != nil {
		return nil, nil, err
	}
	contentAEAD, err := newAEAD(ck)
	if err != nil {
		return nil, nil, err
	}
	doc := boxDoc{
		V:       1,
		From:    fromID,
		FromKey: from.KEM,
		N:       b64.EncodeToString(n),
		CT:      b64.EncodeToString(contentAEAD.Seal(nil, n, payload, []byte(context))),
	}
	for _, r := range to {
		rawKey, err := b64.DecodeString(r.KEM)
		if err != nil {
			return nil, nil, fmt.Errorf("recipient %s key: %w", r.DeviceID, err)
		}
		pkR, err := ecdh.P256().NewPublicKey(rawKey)
		if err != nil {
			return nil, nil, fmt.Errorf("recipient %s public key: %w", r.DeviceID, err)
		}
		skE, err := ecdh.P256().GenerateKey(rand.Reader)
		if err != nil {
			return nil, nil, err
		}
		enc, wk, err := authEncap(skE, from.Priv, pkR, []byte(context), ck)
		if err != nil {
			return nil, nil, err
		}
		doc.Keys = append(doc.Keys, boxKey{
			To:  r.DeviceID,
			Enc: b64.EncodeToString(enc),
			WK:  b64.EncodeToString(wk),
		})
	}
	raw, err := json.Marshal(doc)
	if err != nil {
		return nil, nil, err
	}
	return json.RawMessage(raw), ck, nil
}

// OpenBox opens an item-DH box as meID/me trusting trustedFromKey under context.
func OpenBox(box json.RawMessage, meID string, me *ecdh.PrivateKey, trustedFromKey, context string) ([]byte, error) {
	payload, _, err := openBoxWithKey(box, meID, me, trustedFromKey, context)
	return payload, err
}

// openBoxWithKey is OpenBox that also hands back the content key.
func openBoxWithKey(box json.RawMessage, meID string, me *ecdh.PrivateKey, trustedFromKey, context string) ([]byte, []byte, error) {
	var doc boxDoc
	if err := json.Unmarshal(box, &doc); err != nil {
		return nil, nil, err
	}
	if doc.V != 1 {
		return nil, nil, errors.New("unknown box version")
	}
	if trustedFromKey != "" && doc.FromKey != trustedFromKey {
		return nil, nil, errors.New("untrusted fromKey")
	}
	var entry *boxKey
	for i := range doc.Keys {
		if doc.Keys[i].To == meID {
			entry = &doc.Keys[i]
			break
		}
	}
	if entry == nil {
		return nil, nil, errors.New("no key entry for recipient")
	}
	rawS, err := b64.DecodeString(doc.FromKey)
	if err != nil {
		return nil, nil, err
	}
	pkS, err := ecdh.P256().NewPublicKey(rawS)
	if err != nil {
		return nil, nil, err
	}
	enc, err := b64.DecodeString(entry.Enc)
	if err != nil {
		return nil, nil, err
	}
	wk, err := b64.DecodeString(entry.WK)
	if err != nil {
		return nil, nil, err
	}
	ck, err := authDecap(enc, me, pkS, []byte(context), wk)
	if err != nil {
		return nil, nil, fmt.Errorf("bad wrap tag: %w", err)
	}
	n, err := b64.DecodeString(doc.N)
	if err != nil {
		return nil, nil, err
	}
	ct, err := b64.DecodeString(doc.CT)
	if err != nil {
		return nil, nil, err
	}
	contentAEAD, err := newAEAD(ck)
	if err != nil {
		return nil, nil, err
	}
	payload, err := contentAEAD.Open(nil, n, ct, []byte(context))
	if err != nil {
		return nil, nil, fmt.Errorf("bad content tag: %w", err)
	}
	return payload, ck, nil
}

// TamperBoxCT flips the last byte of ct so AEAD verification fails while the outer envelope stays valid.
func TamperBoxCT(box json.RawMessage) (json.RawMessage, error) {
	var doc boxDoc
	if err := json.Unmarshal(box, &doc); err != nil {
		return nil, err
	}
	ct, err := b64.DecodeString(doc.CT)
	if err != nil || len(ct) == 0 {
		return nil, errors.New("box has empty ct")
	}
	ct[len(ct)-1] ^= 0xFF
	doc.CT = b64.EncodeToString(ct)
	raw, err := json.Marshal(doc)
	if err != nil {
		return nil, err
	}
	return json.RawMessage(raw), nil
}

// TamperBoxWK flips the last byte of keys[0].wk so HPKE key unwrapping fails.
func TamperBoxWK(box json.RawMessage) (json.RawMessage, error) {
	var doc boxDoc
	if err := json.Unmarshal(box, &doc); err != nil {
		return nil, err
	}
	if len(doc.Keys) == 0 {
		return nil, errors.New("box has no keys")
	}
	wk, err := b64.DecodeString(doc.Keys[0].WK)
	if err != nil || len(wk) == 0 {
		return nil, errors.New("box has empty wk")
	}
	wk[len(wk)-1] ^= 0xFF
	doc.Keys[0].WK = b64.EncodeToString(wk)
	raw, err := json.Marshal(doc)
	if err != nil {
		return nil, err
	}
	return json.RawMessage(raw), nil
}
