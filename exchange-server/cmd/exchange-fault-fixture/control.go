package main

import (
	"encoding/json"
	"errors"
	"net/http"
	"time"

	"fms/exchange-server/internal/wire"
)

func writeJSON(w http.ResponseWriter, status int, v any) {
	w.Header().Set("Content-Type", "application/json")
	w.Header().Set("Cache-Control", "no-store")
	w.WriteHeader(status)
	_ = json.NewEncoder(w).Encode(v)
}

func writeErr(w http.ResponseWriter, status int, msg string) {
	writeJSON(w, status, map[string]any{"ok": false, "error": msg})
}

func decodeBody(r *http.Request, dst any) error {
	if r.Body == nil || r.ContentLength == 0 {
		return nil
	}
	return json.NewDecoder(r.Body).Decode(dst)
}

// NewControlHandler builds the loopback HTTP JSON control plane for the fault fixture.
func NewControlHandler(f *Fixture, onShutdown func()) http.Handler {
	mux := http.NewServeMux()

	mux.HandleFunc("GET /health", func(w http.ResponseWriter, _ *http.Request) {
		writeJSON(w, http.StatusOK, map[string]any{"ok": true})
	})

	mux.HandleFunc("GET /info", func(w http.ResponseWriter, _ *http.Request) {
		writeJSON(w, http.StatusOK, f.Info())
	})

	mux.HandleFunc("GET /devices", func(w http.ResponseWriter, _ *http.Request) {
		writeJSON(w, http.StatusOK, map[string]any{"devices": f.Devices()})
	})

	mux.HandleFunc("GET /events", func(w http.ResponseWriter, _ *http.Request) {
		writeJSON(w, http.StatusOK, map[string]any{"events": f.Faults.Events()})
	})

	mux.HandleFunc("POST /events/clear", func(w http.ResponseWriter, _ *http.Request) {
		f.Faults.ClearEvents()
		writeJSON(w, http.StatusOK, map[string]any{"ok": true})
	})

	mux.HandleFunc("GET /faults", func(w http.ResponseWriter, _ *http.Request) {
		writeJSON(w, http.StatusOK, f.Faults.State())
	})

	mux.HandleFunc("POST /faults", func(w http.ResponseWriter, r *http.Request) {
		var st FaultState
		if err := decodeBody(r, &st); err != nil {
			writeErr(w, http.StatusBadRequest, err.Error())
			return
		}
		if err := f.Faults.SetState(st); err != nil {
			writeErr(w, http.StatusBadRequest, err.Error())
			return
		}
		writeJSON(w, http.StatusOK, f.Faults.State())
	})

	mux.HandleFunc("POST /faults/clear", func(w http.ResponseWriter, _ *http.Request) {
		f.Faults.ClearState()
		writeJSON(w, http.StatusOK, f.Faults.State())
	})

	mux.HandleFunc("GET /directory/push", func(w http.ResponseWriter, _ *http.Request) {
		writeJSON(w, http.StatusOK, f.Faults.DirectoryPushStats(f.Dir.Revision(f.login)))
	})

	mux.HandleFunc("GET /notes", func(w http.ResponseWriter, _ *http.Request) {
		rev, hor, recs := f.Notes.Snapshot(f.login)
		writeJSON(w, http.StatusOK, map[string]any{
			"notesRevision": rev,
			"notesHorizon":  hor,
			"records":       recs,
		})
	})

	mux.HandleFunc("POST /notes/seed", func(w http.ResponseWriter, r *http.Request) {
		var req struct {
			Notes      []SeedNoteSpec `json:"notes"`
			Count      int            `json:"count"`
			PadBytes   int            `json:"padBytes"`
			Title      string         `json:"title"`
			Recipients []Recipient    `json:"recipients"`
		}
		if err := decodeBody(r, &req); err != nil {
			writeErr(w, http.StatusBadRequest, err.Error())
			return
		}
		specs := req.Notes
		if len(specs) == 0 && req.Count > 0 {
			for i := 0; i < req.Count; i++ {
				title := req.Title
				if title == "" {
					title = "Fixture Note"
				}
				specs = append(specs, SeedNoteSpec{
					Title:    title,
					Text:     "Seeded note body ",
					PadBytes: req.PadBytes,
				})
			}
		}
		if len(specs) == 0 {
			writeErr(w, http.StatusBadRequest, "provide notes[] or count > 0")
			return
		}
		recipients := req.Recipients
		if len(recipients) == 0 {
			recipients = f.E2ERecipients()
		}
		stored, err := f.Peer.SeedNotes(recipients, specs)
		if err != nil {
			writeErr(w, http.StatusInternalServerError, err.Error())
			return
		}
		rev, hor, _ := f.Notes.State(f.login)
		writeJSON(w, http.StatusOK, map[string]any{
			"ok":            true,
			"notesRevision": rev,
			"notesHorizon":  hor,
			"stored":        stored,
		})
	})

	mux.HandleFunc("POST /notes/purge", func(w http.ResponseWriter, r *http.Request) {
		var req struct {
			NoteIDs      []string `json:"noteIds"`
			RaiseHorizon *bool    `json:"raiseHorizon"`
		}
		if err := decodeBody(r, &req); err != nil {
			writeErr(w, http.StatusBadRequest, err.Error())
			return
		}
		raise := true
		if req.RaiseHorizon != nil {
			raise = *req.RaiseHorizon
		}
		rev, hor, removed, err := f.Notes.PurgeRecords(f.login, req.NoteIDs, raise)
		if err != nil {
			writeErr(w, http.StatusInternalServerError, err.Error())
			return
		}
		writeJSON(w, http.StatusOK, map[string]any{
			"ok":            true,
			"removed":       removed,
			"notesRevision": rev,
			"notesHorizon":  hor,
		})
	})

	mux.HandleFunc("POST /notes/vanish", func(w http.ResponseWriter, r *http.Request) {
		var req struct {
			NoteID  string   `json:"noteId"`
			NoteIDs []string `json:"noteIds"`
		}
		if err := decodeBody(r, &req); err != nil {
			writeErr(w, http.StatusBadRequest, err.Error())
			return
		}
		ids := req.NoteIDs
		if req.NoteID != "" {
			ids = append(ids, req.NoteID)
		}
		if len(ids) == 0 {
			writeErr(w, http.StatusBadRequest, "noteId or noteIds is required")
			return
		}
		rev, hor, removed, err := f.Notes.PurgeRecords(f.login, ids, false)
		if err != nil {
			writeErr(w, http.StatusInternalServerError, err.Error())
			return
		}
		writeJSON(w, http.StatusOK, map[string]any{
			"ok":            true,
			"removed":       removed,
			"notesRevision": rev,
			"notesHorizon":  hor,
		})
	})

	mux.HandleFunc("GET /admin/limits", func(w http.ResponseWriter, _ *http.Request) {
		view, err := f.AdminClientLimitsGet()
		if err != nil {
			writeErr(w, http.StatusInternalServerError, err.Error())
			return
		}
		writeJSON(w, http.StatusOK, view)
	})

	mux.HandleFunc("POST /admin/limits", func(w http.ResponseWriter, r *http.Request) {
		var req struct {
			Reset                bool   `json:"reset"`
			DevicesPerAccount    *int   `json:"devicesPerAccount"`
			ResourcesPerAccount  *int   `json:"resourcesPerAccount"`
			BroadcastsPerAccount *int   `json:"broadcastsPerAccount"`
			BroadcastsPerDevice  *int   `json:"broadcastsPerDevice"`
			ClipboardMaxBytes    *int64 `json:"clipboardMaxBytes"`
			NotesPerAccount      *int   `json:"notesPerAccount"`
			NotesMaxBytes        *int64 `json:"notesMaxBytes"`
		}
		if err := decodeBody(r, &req); err != nil {
			writeErr(w, http.StatusBadRequest, err.Error())
			return
		}
		var lim *wire.AdminLimits
		if !req.Reset {
			lim = &wire.AdminLimits{
				DevicesPerAccount:    req.DevicesPerAccount,
				ResourcesPerAccount:  req.ResourcesPerAccount,
				BroadcastsPerAccount: req.BroadcastsPerAccount,
				BroadcastsPerDevice:  req.BroadcastsPerDevice,
				ClipboardMaxBytes:    req.ClipboardMaxBytes,
				NotesPerAccount:      req.NotesPerAccount,
				NotesMaxBytes:        req.NotesMaxBytes,
			}
		}
		view, err := f.AdminClientLimitsSet(lim)
		if err != nil {
			writeErr(w, http.StatusBadRequest, err.Error())
			return
		}
		writeJSON(w, http.StatusOK, view)
	})

	mux.HandleFunc("POST /command/send", func(w http.ResponseWriter, r *http.Request) {
		var req struct {
			ToDeviceID string          `json:"toDeviceId"`
			Mode       string          `json:"mode"` // "valid", "bad-seal", "bad-wk", "wrong-context", "corrupt-box", "pair"
			Verb       string          `json:"verb"`
			Args       json.RawMessage `json:"args"`
			RequestID  string          `json:"requestId"`
			TTLSeconds int             `json:"ttlSeconds"`
			TimeoutMs  int             `json:"timeoutMs"`
		}
		if err := decodeBody(r, &req); err != nil {
			writeErr(w, http.StatusBadRequest, err.Error())
			return
		}
		target, err := f.FindCommandTarget(req.ToDeviceID)
		if err != nil {
			writeErr(w, http.StatusBadRequest, err.Error())
			return
		}
		timeout := 10 * time.Second
		if req.TimeoutMs > 0 {
			timeout = time.Duration(req.TimeoutMs) * time.Millisecond
		}
		if req.Mode == "pair" {
			badRes, err := f.Peer.SendCommand(target, "bad-seal", req.Verb, req.Args, "", req.TTLSeconds, timeout)
			if err != nil {
				writeErr(w, http.StatusBadGateway, err.Error())
				return
			}
			validRes, err := f.Peer.SendCommand(target, "valid", req.Verb, req.Args, "", req.TTLSeconds, timeout)
			if err != nil {
				writeErr(w, http.StatusBadGateway, err.Error())
				return
			}
			writeJSON(w, http.StatusOK, map[string]any{
				"ok":      true,
				"badSeal": badRes,
				"valid":   validRes,
			})
			return
		}
		res, err := f.Peer.SendCommand(target, req.Mode, req.Verb, req.Args, req.RequestID, req.TTLSeconds, timeout)
		if err != nil {
			writeErr(w, http.StatusBadGateway, err.Error())
			return
		}
		writeJSON(w, http.StatusOK, res)
	})

	mux.HandleFunc("GET /files", func(w http.ResponseWriter, _ *http.Request) {
		writeJSON(w, http.StatusOK, map[string]any{"files": f.Peer.ReceivedFiles(), "dir": f.Peer.inboxDir})
	})

	mux.HandleFunc("POST /files/send", func(w http.ResponseWriter, r *http.Request) {
		var req struct {
			ToDeviceID   string `json:"toDeviceId"`
			ToDeviceName string `json:"toDeviceName"`
			Name         string `json:"name"`
			Text         string `json:"text"`
			Data         []byte `json:"data"` // base64; wins over text
		}
		if err := decodeBody(r, &req); err != nil {
			writeErr(w, http.StatusBadRequest, err.Error())
			return
		}
		target, err := f.FindFileTarget(req.ToDeviceID, req.ToDeviceName)
		if err != nil {
			writeErr(w, http.StatusBadRequest, err.Error())
			return
		}
		data := req.Data
		if data == nil {
			data = []byte(req.Text)
		}
		sent, err := f.Peer.SendFile(target, req.Name, data)
		var refusal *fileRefusal
		switch {
		case errors.As(err, &refusal):
			writeJSON(w, http.StatusConflict, map[string]any{"ok": false, "error": refusal.Error(), "reason": refusal.Reason})
		case err != nil:
			writeErr(w, http.StatusBadGateway, err.Error())
		default:
			writeJSON(w, http.StatusOK, sent)
		}
	})

	mux.HandleFunc("POST /broadcast/publish", func(w http.ResponseWriter, r *http.Request) {
		var req struct {
			Title     string            `json:"title"`
			Mode      string            `json:"mode"`
			Host      string            `json:"host"`
			Endpoints []json.RawMessage `json:"endpoints"`
		}
		if err := decodeBody(r, &req); err != nil {
			writeErr(w, http.StatusBadRequest, err.Error())
			return
		}
		endpoints := req.Endpoints
		if len(endpoints) == 0 {
			endpoints = f.DefaultMixedEndpoints(req.Host)
		}
		bid, err := f.Peer.PublishBroadcast(req.Title, req.Mode, endpoints)
		if err != nil {
			writeErr(w, http.StatusBadRequest, err.Error())
			return
		}
		writeJSON(w, http.StatusOK, map[string]any{
			"ok":          true,
			"broadcastId": bid,
			"endpoints":   endpoints,
		})
	})

	mux.HandleFunc("POST /broadcast/end", func(w http.ResponseWriter, r *http.Request) {
		var req struct {
			BroadcastID string `json:"broadcastId"`
		}
		if err := decodeBody(r, &req); err != nil {
			writeErr(w, http.StatusBadRequest, err.Error())
			return
		}
		if req.BroadcastID == "" {
			ended := f.Peer.EndAllBroadcasts()
			writeJSON(w, http.StatusOK, map[string]any{"ok": true, "ended": ended})
			return
		}
		if err := f.Peer.EndBroadcast(req.BroadcastID); err != nil {
			writeErr(w, http.StatusInternalServerError, err.Error())
			return
		}
		writeJSON(w, http.StatusOK, map[string]any{"ok": true, "ended": []string{req.BroadcastID}})
	})

	registerProducerRoutes(mux, f)

	mux.HandleFunc("POST /reset", func(w http.ResponseWriter, r *http.Request) {
		var req struct {
			RevokeDevices bool `json:"revokeDevices"`
		}
		if err := decodeBody(r, &req); err != nil {
			writeErr(w, http.StatusBadRequest, err.Error())
			return
		}
		if err := f.Reset(req.RevokeDevices); err != nil {
			writeErr(w, http.StatusInternalServerError, err.Error())
			return
		}
		writeJSON(w, http.StatusOK, map[string]any{"ok": true})
	})

	mux.HandleFunc("POST /shutdown", func(w http.ResponseWriter, _ *http.Request) {
		writeJSON(w, http.StatusOK, map[string]any{"ok": true})
		if onShutdown != nil {
			go onShutdown()
		}
	})

	return mux
}
