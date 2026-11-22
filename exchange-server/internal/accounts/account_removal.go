package accounts

import (
	"errors"
	"fmt"
	"maps"
	"slices"
	"sort"
)

// PendingRemovals returns the logins whose removals must resume before serving.
func (s *Store) PendingRemovals() []string {
	s.mu.RLock()
	defer s.mu.RUnlock()
	return slices.Sorted(maps.Keys(s.removing))
}

// BeginAccountRemoval suspends authentication and reserves the login through the last erasure write.
func (s *Store) BeginAccountRemoval(login string) error {
	login, ok := NormalizeLogin(login)
	if !ok {
		return ErrNoAccount
	}
	s.mu.Lock()
	defer s.mu.Unlock()
	return s.beginAccountRemovalLocked(login)
}

func (s *Store) beginAccountRemovalLocked(login string) error {
	if s.accounts[login] == nil {
		return ErrNoAccount
	}
	if s.removing[login] {
		return nil
	}
	s.removing[login] = true
	if err := s.saveAccountsLocked(); err != nil {
		delete(s.removing, login)
		return fmt.Errorf("record account removal: %w", err)
	}
	s.codes.forget(login)
	return nil
}

// RemoveAccount erases the credentials, devices, grants and used invitations. Live callers must
// erase their dependent stores first. The account and intent are removed together in the last write.
func (s *Store) RemoveAccount(login string) ([]Device, error) {
	login, ok := NormalizeLogin(login)
	if !ok {
		return nil, ErrNoAccount
	}
	s.mu.Lock()
	defer s.mu.Unlock()
	if err := s.beginAccountRemovalLocked(login); err != nil {
		return nil, err
	}

	var gone []Device
	var writeErrors []error
	devices := maps.Clone(s.devices)
	tombstones := maps.Clone(s.tombstones)
	for id, d := range s.devices {
		if d.Account == login {
			gone = append(gone, *d)
			delete(s.devices, id)
		}
	}
	for id, t := range s.tombstones {
		if t.Account == login {
			delete(s.tombstones, id)
		}
	}
	if err := s.saveDevicesLocked(); err != nil {
		s.devices, s.tombstones = devices, tombstones
		writeErrors = append(writeErrors, fmt.Errorf("erase account devices: %w", err))
	}

	grants := maps.Clone(s.grants)
	if s.removeGrantsLocked(login) {
		if err := s.saveGrantsLocked(); err != nil {
			s.grants = grants
			writeErrors = append(writeErrors, fmt.Errorf("erase account grants: %w", err))
		}
	}
	invitations := maps.Clone(s.invitations)
	if s.forgetInvitationsOfLocked(login) {
		if err := s.saveInvitationsLocked(); err != nil {
			s.invitations = invitations
			writeErrors = append(writeErrors, fmt.Errorf("erase account invitations: %w", err))
		}
	}
	if err := errors.Join(writeErrors...); err != nil {
		return nil, err
	}

	account := s.accounts[login]
	delete(s.accounts, login)
	delete(s.removing, login)
	if err := s.saveAccountsLocked(); err != nil {
		s.accounts[login] = account
		s.removing[login] = true
		return nil, fmt.Errorf("finish account removal: %w", err)
	}
	sort.Slice(gone, func(i, j int) bool { return gone[i].ID < gone[j].ID })
	return gone, nil
}
