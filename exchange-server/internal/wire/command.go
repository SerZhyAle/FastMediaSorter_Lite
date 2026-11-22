package wire

import (
	"encoding/json"
	"errors"
)

// This file is ticket FMSWIN-0373 (server half): the remote command carrier of DEVICE-EXCHANGE 1.18
// items GC to GF, which is the remote schedule of items FQ to FV with `schedule` read as `command`.
// The clear payload, the verbs, the consent and the log belong to REMOTE-CONTROL and are not here: the
// server never opens a box.

// FeatureCommand is the `welcome`/`enrolled` feature of DEVICE-EXCHANGE 1.18 item GC: listed only
// together with FeatureSealed.
const FeatureCommand = "command"

// CapabilityCommand is the capability declared at enroll by a device that takes commands. Only a device
// that holds `e2e-v1` may declare it; a controller declares `e2e-v1` and never this one.
const CapabilityCommand = "command-v1"

// The reasons of a `command-result` the server sends when it cannot deliver a request (item GC). They
// travel in clear in the result and are NOT `refused` reasons of 7.10 - the server never answers these
// frames with a bare `refused` - so they stay plain strings beside the closed Reason list, as the Cast*
// and Schedule* reasons do, and that list does not change.
const (
	// CommandReasonNotPermitted is a request of a `guest` account (item AO).
	CommandReasonNotPermitted = "not-permitted"
	// CommandReasonUnavailable is a target that is not a device of the account, or is offline - one
	// answer for both, so the frame does not tell whether an id exists.
	CommandReasonUnavailable = "unavailable"
	// CommandReasonUnsupported is a target device that does not declare `command-v1`.
	CommandReasonUnsupported = "unsupported"
)

const (
	TypeCommandRequest = "command-request"
	TypeCommandResult  = "command-result"
)

// CommandRequest is the controller-to-server request (and forwarded server-to-target). It carries
// toDeviceId, requestId and the sealed box; when forwarded the server adds fromDeviceId, which is routing
// only: the target takes the controller from the `from` of the box it opened (REMOTE-CONTROL rule 4).
type CommandRequest struct {
	Head
	FromDeviceID string          `json:"fromDeviceId,omitempty"`
	ToDeviceID   string          `json:"toDeviceId"`
	RequestID    string          `json:"requestId"`
	Box          json.RawMessage `json:"box"`
}

// TypeName is "command-request".
func (*CommandRequest) TypeName() string { return TypeCommandRequest }

func (m *CommandRequest) validate() error {
	if err := required("toDeviceId", m.ToDeviceID, maxTunnelID); err != nil {
		return err
	}
	if err := validateRequestID(m.RequestID); err != nil {
		return err
	}
	if len(m.Box) == 0 || m.Box[0] != '{' {
		return errors.New("box: must be a JSON object")
	}
	return nil
}

// CommandResult is the answer in two hops:
//   - target to server: toDeviceId (the controller), requestId, box.
//   - server to controller: fromDeviceId (the target), requestId, and exactly one of box and reason.
type CommandResult struct {
	Head
	FromDeviceID string          `json:"fromDeviceId,omitempty"`
	ToDeviceID   string          `json:"toDeviceId,omitempty"`
	RequestID    string          `json:"requestId"`
	Reason       string          `json:"reason,omitempty"`
	Box          json.RawMessage `json:"box,omitempty"`
}

// TypeName is "command-result".
func (*CommandResult) TypeName() string { return TypeCommandResult }

func (m *CommandResult) validate() error {
	if err := validateRequestID(m.RequestID); err != nil {
		return err
	}
	if (m.ToDeviceID == "") == (m.FromDeviceID == "") {
		return errors.New("exactly one of toDeviceId and fromDeviceId is required")
	}
	if m.ToDeviceID != "" {
		if err := required("toDeviceId", m.ToDeviceID, maxTunnelID); err != nil {
			return err
		}
	} else if err := required("fromDeviceId", m.FromDeviceID, maxTunnelID); err != nil {
		return err
	}
	if len(m.Box) == 0 {
		if m.ToDeviceID != "" {
			return errors.New("target result requires a box")
		}
		switch m.Reason {
		case CommandReasonNotPermitted, CommandReasonUnavailable, CommandReasonUnsupported:
			return nil
		default:
			return errors.New("relay result requires a known reason or a box")
		}
	}
	if m.Reason != "" {
		return errors.New("exactly one of box and reason is required")
	}
	if m.Box[0] != '{' {
		return errors.New("box: must be a JSON object")
	}
	return nil
}
