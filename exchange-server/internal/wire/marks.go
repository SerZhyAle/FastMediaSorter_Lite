package wire

import (
	"encoding/json"
	"errors"
	"math"
)

// The stream-marks frames of STREAM-MARKS-SYNC section 8 (rules 30 to 37, ticket FMSWIN-1218): five frames on the
// control stream. The server never opens a box: `sealed` is checked only to be one JSON object.
const (
	TypeMarksList    = "marks_list"
	TypeMarksChanges = "marks_changes"
	TypeMarksPut     = "marks_put"
	TypeMarksStored  = "marks_stored"
	TypeMarksChanged = "marks_changed"

	// FeatureStreamMarks is listed in `welcome`/`enrolled` only together with FeatureSealed (rule 30).
	FeatureStreamMarks = "stream-marks"
	// RoleStreamMarks is the role of a device that takes part. Unlike the notes role it is a gate (rule 36).
	RoleStreamMarks = "stream-marks"

	// MaxMarksPart is the highest `part` (rule 34).
	MaxMarksPart = 15
)

// MarksRecord is one record of `marks_changes`.
type MarksRecord struct {
	DeviceID string          `json:"deviceId"`
	Part     int             `json:"part"`
	Revision int64           `json:"revision"`
	StoredAt string          `json:"storedAt"`
	Sealed   json.RawMessage `json:"sealed"`
}

// MarksList asks for the records above `since`; an absent member closes the stream.
type MarksList struct {
	Head
	Since *int64 `json:"since"`
}

// TypeName is "marks_list".
func (*MarksList) TypeName() string { return TypeMarksList }

// MarksChanges answers a `marks_list`. Now is the server's clock in Unix milliseconds.
type MarksChanges struct {
	Head
	MarksRevision int64         `json:"marksRevision"`
	Now           int64         `json:"now"`
	Records       []MarksRecord `json:"records"`
	More          bool          `json:"more"`
}

// TypeName is "marks_changes".
func (*MarksChanges) TypeName() string { return TypeMarksChanges }

// MarksPut replaces the sender's record of one part, or deletes it: exactly one of Sealed and Deleted.
type MarksPut struct {
	Head
	Part    *int            `json:"part"`
	Deleted bool            `json:"deleted,omitempty"`
	Sealed  json.RawMessage `json:"sealed,omitempty"`
}

// TypeName is "marks_put".
func (*MarksPut) TypeName() string { return TypeMarksPut }

// MarksStored answers an accepted put.
type MarksStored struct {
	Head
	Part     int    `json:"part"`
	Revision int64  `json:"revision"`
	StoredAt string `json:"storedAt"`
}

// TypeName is "marks_stored".
func (*MarksStored) TypeName() string { return TypeMarksStored }

// MarksChanged is pushed to the other connected devices that hold the role after a stored record.
type MarksChanged struct {
	Head
	MarksRevision int64 `json:"marksRevision"`
}

// TypeName is "marks_changed".
func (*MarksChanged) TypeName() string { return TypeMarksChanged }

// MarksFitsFrame reports whether rec, alone, still encodes within MaxFrameAuth as a `marks_changes`, the
// counters at their widest.
func MarksFitsFrame(rec MarksRecord) bool {
	body, err := Encode(&MarksChanges{MarksRevision: math.MaxInt64, Now: math.MaxInt64, Records: []MarksRecord{rec}})
	return err == nil && len(body) <= MaxFrameAuth
}

func checkMarksPart(part int) error {
	if part < 0 || part > MaxMarksPart {
		return errors.New("part is 0 to 15")
	}
	return nil
}

func (e *MarksList) validate() error {
	if e.Since == nil || *e.Since < 0 {
		return errors.New("since is required and at least 0")
	}
	return nil
}

func (e *MarksPut) validate() error {
	if e.Part == nil {
		return errors.New("part is required")
	}
	if err := checkMarksPart(*e.Part); err != nil {
		return err
	}
	if e.Deleted == (len(e.Sealed) != 0) {
		return errors.New("one of sealed and deleted")
	}
	if !e.Deleted {
		if err := CheckNoteBox(e.Sealed); err != nil {
			return errors.New("sealed is one JSON object")
		}
	}
	return nil
}

func (e *MarksChanges) validate() error {
	if e.MarksRevision < 0 || e.Now < 0 {
		return errors.New("marksRevision and now are at least 0")
	}
	var last int64
	for i := range e.Records {
		r := &e.Records[i]
		if err := required("deviceId", r.DeviceID, maxTunnelID); err != nil {
			return err
		}
		if err := checkMarksPart(r.Part); err != nil {
			return err
		}
		if r.Revision <= last {
			return errors.New("records are not ascending by revision")
		}
		last = r.Revision
		if _, err := ParseTime(r.StoredAt); err != nil {
			return errors.New("storedAt is not a time")
		}
		if err := CheckNoteBox(r.Sealed); err != nil {
			return errors.New("a record needs a box")
		}
	}
	return nil
}

func (e *MarksStored) validate() error {
	if err := checkMarksPart(e.Part); err != nil {
		return err
	}
	if e.Revision < 1 {
		return errors.New("revision is at least 1")
	}
	if _, err := ParseTime(e.StoredAt); err != nil {
		return errors.New("storedAt is not a time")
	}
	return nil
}

func (e *MarksChanged) validate() error {
	if e.MarksRevision < 1 {
		return errors.New("marksRevision is at least 1")
	}
	return nil
}
