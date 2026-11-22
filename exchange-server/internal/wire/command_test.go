package wire

import (
	"encoding/json"
	"testing"
)

func TestCommandRequestCodecAndValidation(t *testing.T) {
	req := &CommandRequest{
		ToDeviceID: "dev-target-1",
		RequestID:  "req-12345",
		Box:        json.RawMessage(`{"v":1,"ct":"abc"}`),
	}
	data, err := Encode(req)
	if err != nil {
		t.Fatalf("encode: %v", err)
	}
	dec, err := Decode(data)
	if err != nil {
		t.Fatalf("decode: %v", err)
	}
	r, ok := dec.(*CommandRequest)
	if !ok {
		t.Fatalf("expected *CommandRequest, got %T", dec)
	}
	if r.ToDeviceID != req.ToDeviceID || r.RequestID != req.RequestID || string(r.Box) != string(req.Box) {
		t.Fatalf("mismatch: %+v vs %+v", r, req)
	}

	// Validation tests (enforced by Decode / validate)
	badReqID := &CommandRequest{
		ToDeviceID: "dev-target-1",
		RequestID:  "bad request id with spaces",
		Box:        json.RawMessage(`{"v":1}`),
	}
	if b, err := Encode(badReqID); err != nil {
		t.Fatalf("encode badReqID: %v", err)
	} else if _, err := Decode(b); err == nil {
		t.Error("expected decode error for bad requestId with spaces")
	}

	missingBox := &CommandRequest{
		ToDeviceID: "dev-target-1",
		RequestID:  "valid-req-id",
	}
	if b, err := Encode(missingBox); err != nil {
		t.Fatalf("encode missingBox: %v", err)
	} else if _, err := Decode(b); err == nil {
		t.Error("expected decode error for missing box")
	}
}

func TestCommandResultCodecAndValidation(t *testing.T) {
	resOk := &CommandResult{
		FromDeviceID: "dev-answering-1",
		RequestID:    "req-12345",
		Box:          json.RawMessage(`{"v":1,"ct":"xyz"}`),
	}
	data, err := Encode(resOk)
	if err != nil {
		t.Fatalf("encode: %v", err)
	}
	dec, err := Decode(data)
	if err != nil {
		t.Fatalf("decode: %v", err)
	}
	r, ok := dec.(*CommandResult)
	if !ok {
		t.Fatalf("expected *CommandResult, got %T", dec)
	}
	if r.FromDeviceID != resOk.FromDeviceID || r.RequestID != resOk.RequestID || string(r.Box) != string(resOk.Box) {
		t.Fatalf("mismatch: %+v vs %+v", r, resOk)
	}

	resErr := &CommandResult{
		FromDeviceID: "dev-answering-1",
		RequestID:    "req-12345",
		Reason:       CommandReasonUnavailable,
	}
	data2, err := Encode(resErr)
	if err != nil {
		t.Fatalf("encode: %v", err)
	}
	dec2, err := Decode(data2)
	if err != nil {
		t.Fatalf("decode: %v", err)
	}
	r2, ok := dec2.(*CommandResult)
	if !ok || r2.Reason != CommandReasonUnavailable {
		t.Fatalf("expected CommandReasonUnavailable, got %+v", dec2)
	}

	const requestID = "req-12345"
	const target = "dev-answering-1"
	const controller = "dev-controller-1"
	cases := map[string]CommandResult{
		"no address":         {RequestID: requestID, Box: resOk.Box},
		"two addresses":      {FromDeviceID: target, ToDeviceID: controller, RequestID: requestID, Box: resOk.Box},
		"no answer":          {FromDeviceID: target, RequestID: requestID},
		"two answers":        {FromDeviceID: target, RequestID: requestID, Box: resOk.Box, Reason: CommandReasonUnavailable},
		"unknown reason":     {FromDeviceID: target, RequestID: requestID, Reason: "unknown"},
		"clear target reply": {ToDeviceID: controller, RequestID: requestID, Reason: CommandReasonUnavailable},
	}
	for name, invalid := range cases {
		t.Run(name, func(t *testing.T) {
			b, err := Encode(&invalid)
			if err != nil {
				t.Fatalf("encode: %v", err)
			}
			if _, err := Decode(b); err == nil {
				t.Fatal("invalid command result was decoded")
			}
		})
	}
}
