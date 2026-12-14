package rendezvous

import "fms/exchange-server/internal/wire"

// FaultHooks is an opt-in seam for developer test harnesses (such as cmd/exchange-fault-fixture)
// to inspect or fault notes_list and notes_put handling on demand. Production servers leave
// EngineConfig.Faults nil (off by default).
type FaultHooks interface {
	// NotesListPageCap returns the maximum number of records per notes_changes frame (<= 0 uses frame bound).
	NotesListPageCap(account string) int
	// BeforeNotesList runs before notes_changes is sent. When handled is true, handleNotesList returns keepOpen
	// without sending the normal page.
	BeforeNotesList(cs *ControlStream, sess *Session, req *wire.NotesList, page []wire.NoteRecord, more, full bool, revision, horizon int64) (handled bool, keepOpen bool)
	// BeforeNotesPut runs after the guest check and before store mutation. When handled is true, handleNotesPut
	// returns keepOpen without mutating the store.
	BeforeNotesPut(cs *ControlStream, sess *Session, req *wire.NotesPut) (handled bool, keepOpen bool)
}

// DirectoryPushFaultHooks is an optional extension of FaultHooks for dropping or observing
// directory `changed` pushes on a disposable fault fixture (scenario F2-02). Production servers
// leave EngineConfig.Faults nil.
type DirectoryPushFaultHooks interface {
	// BeforeDirectoryPush runs under the directory lock before a `changed` frame is queued to
	// deviceID at revision. Returning false drops that push without unsubscribing the device.
	BeforeDirectoryPush(account, deviceID string, revision int64) (send bool)
}
