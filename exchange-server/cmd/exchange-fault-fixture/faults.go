package main

import (
	"crypto/sha256"
	"encoding/binary"
	"encoding/hex"
	"encoding/json"
	"fmt"
	"sync"
	"time"

	"fms/exchange-server/internal/notes"
	"fms/exchange-server/internal/rendezvous"
	"fms/exchange-server/internal/wire"
)

const maxEvents = 512

// NotesListFaultConfig controls page splitting and failure injection for notes_list.
type NotesListFaultConfig struct {
	MaxPerPage int    `json:"maxPerPage"`
	Mode       string `json:"mode"`      // "", "disconnect", "stalled-empty", "stalled-repeat", "hang", "malformed", "refused"
	OnPage     int    `json:"onPage"`    // 1-based call count when Mode fires (<= 0 means 1)
	Remaining  int    `json:"remaining"` // <= 0 means unlimited while Mode is set; > 0 auto-clears after N triggers
	HangMs     int    `json:"hangMs"`    // duration for Mode == "hang" (default 15000)
}

// NotesPutFaultConfig controls failure injection for notes_put.
type NotesPutFaultConfig struct {
	Mode      string `json:"mode"`      // "", "capacity", "vanish", "conflict-malformed-current"
	NoteID    string `json:"noteId"`    // optional filter; empty matches any noteId
	Remaining int    `json:"remaining"` // <= 0 means unlimited while Mode is set; > 0 auto-clears after N triggers
}

// DirectoryPushFaultConfig controls failure injection for directory `changed` pushes (scenario F2-02).
type DirectoryPushFaultConfig struct {
	Mode      string `json:"mode"`      // "", "drop"
	DeviceID  string `json:"deviceId"`  // optional filter; empty drops one whole revision across all subscribers
	Remaining int    `json:"remaining"` // <= 0 means unlimited while Mode is set; > 0 auto-clears after N drops
}

// DirectoryPushSnapshot reports the latest directory push revisions sent and dropped by the fixture.
type DirectoryPushSnapshot struct {
	DirectoryRevision   int64            `json:"directoryRevision"`
	LastSentRevision    int64            `json:"lastSentRevision"`
	LastDroppedRevision int64            `json:"lastDroppedRevision"`
	LastSentByDevice    map[string]int64 `json:"lastSentByDevice"`
	LastDroppedByDevice map[string]int64 `json:"lastDroppedByDevice"`
}

// FaultState is the JSON representation of the controller's armed fault rules.
type FaultState struct {
	NotesList     NotesListFaultConfig     `json:"notesList"`
	NotesPut      NotesPutFaultConfig      `json:"notesPut"`
	DirectoryPush DirectoryPushFaultConfig `json:"directoryPush"`
}

// Event records one observed protocol or media hit on the fixture.
type Event struct {
	Seq          int64   `json:"seq"`
	Kind         string  `json:"kind"`
	At           string  `json:"at"`
	DeviceID     string  `json:"deviceId,omitempty"`
	NoteID       string  `json:"noteId,omitempty"`
	Revision     *int64  `json:"revision,omitempty"`
	Since        *int64  `json:"since,omitempty"`
	Full         *bool   `json:"full,omitempty"`
	More         *bool   `json:"more,omitempty"`
	PageRevs     []int64 `json:"pageRevs,omitempty"`
	BaseRevision *int64  `json:"baseRevision,omitempty"`
	Deleted      *bool   `json:"deleted,omitempty"`
	BoxBytes     int     `json:"boxBytes,omitempty"`
	BoxSHA256    string  `json:"boxSha256,omitempty"`
	Action       string  `json:"action,omitempty"`
	RequestID    string  `json:"requestId,omitempty"`
	Status       string  `json:"status,omitempty"`
	Path         string  `json:"path,omitempty"`
	Method       string  `json:"method,omitempty"`
}

// FaultController implements rendezvous.FaultHooks and rendezvous.DirectoryPushFaultHooks,
// recording observable fixture events.
type FaultController struct {
	notes *notes.Store

	mu               sync.Mutex
	state            FaultState
	listCalls        int
	lastPage         []wire.NoteRecord
	droppingRev      int64
	lastSentRev      int64
	lastDroppedRev   int64
	lastSentByDev    map[string]int64
	lastDroppedByDev map[string]int64
	nextSeq          int64
	events           []Event
}

// NewFaultController creates a FaultController backed by noteStore.
func NewFaultController(noteStore *notes.Store) *FaultController {
	return &FaultController{
		notes:            noteStore,
		lastSentByDev:    map[string]int64{},
		lastDroppedByDev: map[string]int64{},
	}
}

// State returns a snapshot of the armed fault configuration.
func (c *FaultController) State() FaultState {
	c.mu.Lock()
	defer c.mu.Unlock()
	return c.state
}

// SetState updates the armed fault configuration and resets the per-listing call counter when Mode changes.
func (c *FaultController) SetState(st FaultState) error {
	switch st.NotesList.Mode {
	case "", "disconnect", "stalled-empty", "stalled-repeat", "hang", "malformed", "refused":
	default:
		return fmt.Errorf("unknown notesList fault mode %q", st.NotesList.Mode)
	}
	switch st.NotesPut.Mode {
	case "", "capacity", "vanish", "conflict-malformed-current":
	default:
		return fmt.Errorf("unknown notesPut fault mode %q", st.NotesPut.Mode)
	}
	switch st.DirectoryPush.Mode {
	case "", "drop":
	default:
		return fmt.Errorf("unknown directoryPush fault mode %q", st.DirectoryPush.Mode)
	}
	c.mu.Lock()
	defer c.mu.Unlock()
	c.state = st
	c.listCalls = 0
	c.lastPage = nil
	c.droppingRev = 0
	return nil
}

// ClearState resets all fault rules and runtime counters.
func (c *FaultController) ClearState() {
	c.mu.Lock()
	defer c.mu.Unlock()
	c.state = FaultState{}
	c.listCalls = 0
	c.lastPage = nil
	c.droppingRev = 0
}

// ResetPushStats clears the recorded last-sent and last-dropped directory push revisions.
func (c *FaultController) ResetPushStats() {
	c.mu.Lock()
	defer c.mu.Unlock()
	c.droppingRev = 0
	c.lastSentRev = 0
	c.lastDroppedRev = 0
	c.lastSentByDev = map[string]int64{}
	c.lastDroppedByDev = map[string]int64{}
}

// DirectoryPushStats returns a snapshot of the last sent and dropped directory push revisions.
func (c *FaultController) DirectoryPushStats(currentRev int64) DirectoryPushSnapshot {
	c.mu.Lock()
	defer c.mu.Unlock()
	sentByDev := make(map[string]int64, len(c.lastSentByDev))
	for k, v := range c.lastSentByDev {
		sentByDev[k] = v
	}
	droppedByDev := make(map[string]int64, len(c.lastDroppedByDev))
	for k, v := range c.lastDroppedByDev {
		droppedByDev[k] = v
	}
	return DirectoryPushSnapshot{
		DirectoryRevision:   currentRev,
		LastSentRevision:    c.lastSentRev,
		LastDroppedRevision: c.lastDroppedRev,
		LastSentByDevice:    sentByDev,
		LastDroppedByDevice: droppedByDev,
	}
}

// BeforeDirectoryPush implements rendezvous.DirectoryPushFaultHooks.
func (c *FaultController) BeforeDirectoryPush(_ string, deviceID string, revision int64) bool {
	c.mu.Lock()
	defer c.mu.Unlock()

	if c.droppingRev != 0 && c.droppingRev != revision {
		c.droppingRev = 0
	}
	mode := c.state.DirectoryPush.Mode
	filterID := c.state.DirectoryPush.DeviceID
	drop := false
	if c.droppingRev == revision && (filterID == "" || filterID == deviceID) {
		drop = true
	} else if mode == "drop" && (filterID == "" || filterID == deviceID) {
		drop = true
		if filterID == "" {
			c.droppingRev = revision
		}
		if c.state.DirectoryPush.Remaining > 0 {
			c.state.DirectoryPush.Remaining--
			if c.state.DirectoryPush.Remaining == 0 {
				c.state.DirectoryPush.Mode = ""
				c.state.DirectoryPush.DeviceID = ""
			}
		}
	}

	rev := revision
	action := "normal"
	if drop {
		action = "drop"
		c.lastDroppedRev = revision
		c.lastDroppedByDev[deviceID] = revision
	} else {
		c.lastSentRev = revision
		c.lastSentByDev[deviceID] = revision
	}
	c.recordLocked(Event{
		Kind:     "directory-push",
		DeviceID: deviceID,
		Revision: &rev,
		Action:   action,
	})
	return !drop
}

// Record appends one event to the bounded ring buffer.
func (c *FaultController) Record(ev Event) {
	c.mu.Lock()
	defer c.mu.Unlock()
	c.recordLocked(ev)
}

func (c *FaultController) recordLocked(ev Event) {
	c.nextSeq++
	ev.Seq = c.nextSeq
	if ev.At == "" {
		ev.At = time.Now().UTC().Format(time.RFC3339Nano)
	}
	if len(c.events) >= maxEvents {
		copy(c.events, c.events[1:])
		c.events[len(c.events)-1] = ev
		return
	}
	c.events = append(c.events, ev)
}

// Events returns a copy of all recorded events.
func (c *FaultController) Events() []Event {
	c.mu.Lock()
	defer c.mu.Unlock()
	out := make([]Event, len(c.events))
	copy(out, c.events)
	return out
}

// ClearEvents clears the recorded event ring buffer.
func (c *FaultController) ClearEvents() {
	c.mu.Lock()
	defer c.mu.Unlock()
	c.events = nil
}

// NotesListPageCap implements rendezvous.FaultHooks.
func (c *FaultController) NotesListPageCap(string) int {
	c.mu.Lock()
	defer c.mu.Unlock()
	return c.state.NotesList.MaxPerPage
}

// BeforeNotesList implements rendezvous.FaultHooks.
func (c *FaultController) BeforeNotesList(cs *rendezvous.ControlStream, sess *rendezvous.Session, req *wire.NotesList, page []wire.NoteRecord, more, full bool, revision, horizon int64) (bool, bool) {
	revs := make([]int64, len(page))
	for i, r := range page {
		revs[i] = r.Revision
	}
	sinceVal := *req.Since
	fullReq := req.Full
	moreOut := more

	c.mu.Lock()
	mode := c.state.NotesList.Mode
	onPage := c.state.NotesList.OnPage
	if onPage <= 0 {
		onPage = 1
	}
	hangMs := c.state.NotesList.HangMs
	if hangMs <= 0 {
		hangMs = 15000
	}
	var action string
	var repeatPage []wire.NoteRecord
	if mode != "" {
		c.listCalls++
		if c.listCalls >= onPage {
			action = mode
			repeatPage = append([]wire.NoteRecord(nil), c.lastPage...)
			if len(repeatPage) == 0 {
				repeatPage = append([]wire.NoteRecord(nil), page...)
			}
			if c.state.NotesList.Remaining > 0 {
				c.state.NotesList.Remaining--
				if c.state.NotesList.Remaining == 0 {
					c.state.NotesList.Mode = ""
					c.listCalls = 0
				}
			}
		}
	}
	if action == "" {
		c.lastPage = append([]wire.NoteRecord(nil), page...)
	}
	ev := Event{
		Kind:     "notes-list",
		DeviceID: sess.DeviceID,
		Since:    &sinceVal,
		Full:     &fullReq,
		More:     &moreOut,
		PageRevs: revs,
		Action:   action,
	}
	if action == "" {
		ev.Action = "normal"
	}
	c.recordLocked(ev)
	c.mu.Unlock()

	switch action {
	case "":
		return false, true
	case "disconnect":
		cs.Close()
		return true, false
	case "stalled-empty":
		err := cs.Send(&wire.NotesChanges{
			NotesRevision: revision,
			NotesHorizon:  horizon,
			Records:       []wire.NoteRecord{},
			More:          true,
			Full:          full,
		})
		return true, err == nil
	case "stalled-repeat":
		err := cs.Send(&wire.NotesChanges{
			NotesRevision: revision,
			NotesHorizon:  horizon,
			Records:       repeatPage,
			More:          true,
			Full:          full,
		})
		return true, err == nil
	case "hang":
		timer := time.NewTimer(time.Duration(hangMs) * time.Millisecond)
		defer timer.Stop()
		select {
		case <-timer.C:
		case <-cs.Done():
		}
		cs.Close()
		return true, false
	case "malformed":
		body, _ := json.Marshal(map[string]any{
			"schemaVersion": wire.SchemaVersion,
			"type":          wire.TypeNotesChanges,
			"notesRevision": revision,
			"notesHorizon":  horizon,
			"records":       "malformed",
			"more":          false,
			"full":          true,
		})
		return true, cs.SendFrame(encodeRawFrame(body)) == nil
	case "refused":
		return true, cs.Send(wire.Refuse(wire.ReasonUnavailable)) == nil
	default:
		return false, true
	}
}

// BeforeNotesPut implements rendezvous.FaultHooks.
func (c *FaultController) BeforeNotesPut(cs *rendezvous.ControlStream, sess *rendezvous.Session, req *wire.NotesPut) (bool, bool) {
	var baseVal int64
	if req.BaseRevision != nil {
		baseVal = *req.BaseRevision
	}
	del := req.Deleted
	var sum string
	if len(req.Sealed) > 0 {
		h := sha256.Sum256(req.Sealed)
		sum = hex.EncodeToString(h[:])
	}

	c.mu.Lock()
	mode := c.state.NotesPut.Mode
	filterID := c.state.NotesPut.NoteID
	action := ""
	if mode != "" && (filterID == "" || filterID == req.NoteID) {
		if mode != "vanish" || baseVal > 0 {
			action = mode
			if c.state.NotesPut.Remaining > 0 {
				c.state.NotesPut.Remaining--
				if c.state.NotesPut.Remaining == 0 {
					c.state.NotesPut.Mode = ""
					c.state.NotesPut.NoteID = ""
				}
			}
		}
	}
	ev := Event{
		Kind:         "notes-put",
		DeviceID:     sess.DeviceID,
		NoteID:       req.NoteID,
		BaseRevision: &baseVal,
		Deleted:      &del,
		BoxBytes:     len(req.Sealed),
		BoxSHA256:    sum,
		Action:       action,
	}
	if ev.Action == "" {
		ev.Action = "normal"
	}
	c.recordLocked(ev)
	c.mu.Unlock()

	switch action {
	case "":
		return false, true
	case "capacity":
		return true, cs.Send(wire.Refuse(wire.ReasonCapacity)) == nil
	case "vanish":
		if c.notes != nil {
			_, _, _, _ = c.notes.PurgeRecords(sess.Account, []string{req.NoteID}, false)
		}
		// Let normal PutLimited execute and reply note-conflict without current.
		return false, true
	case "conflict-malformed-current":
		body, _ := json.Marshal(map[string]any{
			"schemaVersion": wire.SchemaVersion,
			"type":          wire.TypeRefused,
			"reason":        string(wire.ReasonNoteConflict),
			"current": map[string]any{
				"noteId": "not-a-valid-uuid",
			},
		})
		return true, cs.SendFrame(encodeRawFrame(body)) == nil
	default:
		return false, true
	}
}

func encodeRawFrame(body []byte) []byte {
	frame := make([]byte, 4+len(body))
	binary.BigEndian.PutUint32(frame, uint32(len(body)))
	copy(frame[4:], body)
	return frame
}
