package rendezvous

import (
	"errors"

	"fms/exchange-server/internal/logx"
	"fms/exchange-server/internal/settings"
	"fms/exchange-server/internal/wire"
)

// This file is ticket L0296 and ticket FMSWIN-0519: the application settings standard of
// DEVICE-EXCHANGE 1.12 (items EN to EP) and 1.28 (section 52, items GY to HA).
// Both frames run on the control stream and are answered by exactly one frame. The checks run in the
// order of item EO / item HA - a guest, the appId, the formatVersion (including fms_web requiring 2
// and formatVersion 2 requiring settings-sealed), the payload and response frame fit, then (a get)
// whether a standard is stored - so two servers answer one request alike. A refusal changes nothing.
// formatVersion 2 standards are opaque: settingsPayload and box bytes are never logged or inspected.

// settingsAppIDCheck is the appId step: registered, and the one the device's product maps to (items EN, GY).
func settingsAppIDCheck(sess *Session, appID string) bool {
	want := wire.SettingsAppIDFor(sess.Product)
	return want != "" && appID == want
}

func settingsStoreWhy(err error) string { return notesStoreWhy(err) }

func (e *Engine) settingsFormatAllowed(appID string, formatVersion int) bool {
	switch formatVersion {
	case wire.SettingsFormatVersion:
		return appID != wire.SettingsAppIDFmsWeb
	case wire.SettingsFormatVersionSealed:
		return e.settingsSealedListed()
	default:
		return false
	}
}

func (e *Engine) handleSettingsSave(cs *ControlStream, sess *Session, m *wire.SettingsSaveStandard) bool {
	acct, dev := sess.Account, sess.DeviceID
	status := logx.AuditRefusal("incomplete")
	defer func() {
		ev := logx.AuditEvent{Op: "settings.save", Target: m.AppID, Remote: cs.st.raw.RemoteAddr().String(), Transport: cs.st.Transport(), Status: status, Details: "settings standard"}
		auditSession(&ev, sess)
		e.audit(ev)
	}()
	refuse := func(r wire.Reason) bool {
		status = logx.AuditRefusal(string(r))
		e.cfg.Log.Info("settings-save-refused", logx.Device(dev), logx.Login(acct), logx.Text("reason", string(r)))
		return cs.Send(wire.Refuse(r)) == nil
	}
	switch {
	case e.cfg.Accounts.IsGuest(acct):
		return refuse(wire.ReasonNotPermitted)
	case !settingsAppIDCheck(sess, m.AppID):
		return refuse(wire.ReasonAppIDMismatch)
	case !e.settingsFormatAllowed(m.AppID, *m.FormatVersion):
		return refuse(wire.ReasonVersionIncompatible)
	}
	maxBytes := wire.MaxSettingsPayload
	if *m.FormatVersion == wire.SettingsFormatVersionSealed {
		maxBytes = wire.MaxSettingsPayloadSealed
	}
	if !settings.CheckPayload(*m.FormatVersion, *m.SettingsPayload, maxBytes) ||
		!wire.SettingsPayloadFitsFrame(m.AppID, *m.FormatVersion, *m.SettingsPayload) {
		return refuse(wire.ReasonInvalidPayload)
	}
	st, err := e.cfg.Settings.Save(acct, m.AppID, *m.FormatVersion, *m.SettingsPayload)
	if err != nil {
		e.cfg.Log.Error("settings-save-failed", logx.Device(dev), logx.Login(acct), logx.Text("error", settingsStoreWhy(err)))
		return refuse(wire.ReasonUnavailable)
	}
	if !e.cfg.Accounts.Exists(acct) || e.cfg.Accounts.IsGuest(acct) {
		if _, eerr := e.cfg.Settings.Erase(acct); eerr != nil {
			e.cfg.Log.Error("settings-erase-failed", logx.Device(dev), logx.Login(acct))
		}
		return refuse(wire.ReasonNotPermitted)
	}
	status = logx.AuditStatusOK
	e.cfg.Log.State("settings-saved", logx.Device(dev), logx.Login(acct), logx.Text("appId", st.AppID),
		logx.Int("formatVersion", st.FormatVersion), logx.Int("version", int(st.Version)), logx.Int("bytes", len(st.Payload)))
	return cs.Send(&wire.SettingsSaved{AppID: st.AppID, Version: st.Version, UpdatedAt: st.UpdatedAt}) == nil
}

func (e *Engine) handleSettingsGet(cs *ControlStream, sess *Session, m *wire.SettingsGetStandard) bool {
	acct, dev := sess.Account, sess.DeviceID
	refuse := func(r wire.Reason) bool {
		e.cfg.Log.Info("settings-get-refused", logx.Device(dev), logx.Login(acct), logx.Text("reason", string(r)))
		return cs.Send(wire.Refuse(r)) == nil
	}
	switch {
	case e.cfg.Accounts.IsGuest(acct):
		return refuse(wire.ReasonNotPermitted)
	case !settingsAppIDCheck(sess, m.AppID):
		return refuse(wire.ReasonAppIDMismatch)
	}
	st, err := e.cfg.Settings.Get(acct, m.AppID)
	if errors.Is(err, settings.ErrNotFound) {
		return refuse(wire.ReasonNotFound)
	}
	if err != nil {
		return refuse(wire.ReasonUnavailable)
	}
	return cs.Send(&wire.SettingsStandardPayload{AppID: st.AppID, FormatVersion: st.FormatVersion,
		SettingsPayload: st.Payload, UpdatedAt: st.UpdatedAt}) == nil
}
