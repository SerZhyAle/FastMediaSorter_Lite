package notes_test

import (
	"encoding/json"
	"errors"
	"testing"

	"fms/exchange-server/internal/notes"
)

func TestPurgeRecordsRaiseHorizonAndSnapshot(t *testing.T) {
	dir := t.TempDir()
	s, err := notes.Open(dir, nil)
	if err != nil {
		t.Fatal(err)
	}
	box := json.RawMessage(`{"ct":"abc"}`)
	r1, err := s.Put("alice", "dev1", "00000000-0000-4000-8000-000000000001", 0, false, box, 100)
	if err != nil {
		t.Fatal(err)
	}
	r2, err := s.Put("alice", "dev1", "00000000-0000-4000-8000-000000000002", 0, false, box, 100)
	if err != nil {
		t.Fatal(err)
	}
	r3, err := s.Put("alice", "dev1", "00000000-0000-4000-8000-000000000003", 0, false, box, 100)
	if err != nil {
		t.Fatal(err)
	}

	rev, horizon, removed, err := s.PurgeRecords("alice", []string{r3.NoteID}, true)
	if err != nil {
		t.Fatal(err)
	}
	if removed != 1 || rev != 4 || horizon != 4 {
		t.Fatalf("PurgeRecords got rev=%d horizon=%d removed=%d, want 4/4/1", rev, horizon, removed)
	}

	reopened, err := notes.Open(dir, nil)
	if err != nil {
		t.Fatal(err)
	}
	gotRev, gotHorizon, recs := reopened.Snapshot("alice")
	if gotRev != 4 || gotHorizon != 4 || len(recs) != 2 {
		t.Fatalf("Snapshot got rev=%d horizon=%d len=%d, want 4/4/2", gotRev, gotHorizon, len(recs))
	}
	if recs[0].NoteID != r1.NoteID || recs[1].NoteID != r2.NoteID {
		t.Fatalf("unexpected records order: %+v", recs)
	}
}

func TestPurgeRecordsWithoutHorizonCausesConflictWithoutCurrent(t *testing.T) {
	dir := t.TempDir()
	s, err := notes.Open(dir, nil)
	if err != nil {
		t.Fatal(err)
	}
	box := json.RawMessage(`{"ct":"abc"}`)
	const id = "00000000-0000-4000-8000-000000000010"
	r1, err := s.Put("alice", "dev1", id, 0, false, box, 100)
	if err != nil {
		t.Fatal(err)
	}

	rev, horizon, removed, err := s.PurgeRecords("alice", []string{id}, false)
	if err != nil {
		t.Fatal(err)
	}
	if removed != 1 || rev != 1 || horizon != 0 {
		t.Fatalf("PurgeRecords got rev=%d horizon=%d removed=%d, want 1/0/1", rev, horizon, removed)
	}

	_, err = s.Put("alice", "dev1", id, r1.Revision, false, box, 100)
	var conflict *notes.ConflictError
	if !errors.As(err, &conflict) || conflict.Current != nil {
		t.Fatalf("expected ConflictError with nil Current, got %v", err)
	}
}
