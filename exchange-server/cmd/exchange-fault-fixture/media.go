package main

import (
	"bufio"
	"context"
	"errors"
	"fmt"
	"net"
	"net/http"
	"strings"
	"sync"
	"time"
)

// silentAACADTSFrame builds one valid 44.1 kHz mono AAC-LC ADTS frame carrying silence.
func silentAACADTSFrame() []byte {
	// Minimal silent AAC-LC raw_data_block (SCE + END).
	payload := []byte{0x21, 0x00, 0x49, 0x90, 0x02, 0x19, 0x00, 0x23, 0x80}
	frameLen := 7 + len(payload)
	const (
		profileMinusOne = 1 // AAC-LC
		freqIdx         = 4 // 44100 Hz
		chanCfg         = 1 // mono
	)
	hdr := []byte{
		0xFF,
		0xF1,
		byte((profileMinusOne << 6) | (freqIdx << 2) | (chanCfg >> 2)),
		byte(((chanCfg & 0x03) << 6) | ((frameLen >> 11) & 0x03)),
		byte((frameLen >> 3) & 0xFF),
		byte(((frameLen & 0x07) << 5) | 0x1F),
		0xFC,
	}
	return append(hdr, payload...)
}

// MediaServer serves lightweight HTTP ADTS AAC, trap HTTP routes, and an RTSP 503 responder
// for verifying broadcast descriptor order and transport inference.
type MediaServer struct {
	httpLn   net.Listener
	rtspLn   net.Listener
	httpSrv  *http.Server
	httpPort int
	rtspPort int
	onEvent  func(Event)

	mu     sync.Mutex
	closed bool
}

// StartMediaServer starts both HTTP and RTSP listeners on host (typically 0.0.0.0 or 127.0.0.1).
func StartMediaServer(host string, onEvent func(Event)) (*MediaServer, error) {
	if host == "" {
		host = "0.0.0.0"
	}
	httpLn, err := net.Listen("tcp", net.JoinHostPort(host, "0"))
	if err != nil {
		return nil, fmt.Errorf("media http listen: %w", err)
	}
	rtspLn, err := net.Listen("tcp", net.JoinHostPort(host, "0"))
	if err != nil {
		_ = httpLn.Close()
		return nil, fmt.Errorf("media rtsp listen: %w", err)
	}
	m := &MediaServer{
		httpLn:   httpLn,
		rtspLn:   rtspLn,
		httpPort: httpLn.Addr().(*net.TCPAddr).Port,
		rtspPort: rtspLn.Addr().(*net.TCPAddr).Port,
		onEvent:  onEvent,
	}

	mux := http.NewServeMux()
	mux.HandleFunc("/fixture.aac", m.handleAAC)
	mux.HandleFunc("/trap-https", m.handleTrap)
	mux.HandleFunc("/trap-sealed", m.handleTrap)
	mux.HandleFunc("/", m.handleTrap)

	m.httpSrv = &http.Server{
		Handler:           mux,
		ReadHeaderTimeout: 5 * time.Second,
	}
	go func() { _ = m.httpSrv.Serve(httpLn) }()
	go m.serveRTSP()
	return m, nil
}

func (m *MediaServer) HTTPPort() int { return m.httpPort }
func (m *MediaServer) RTSPPort() int { return m.rtspPort }

func (m *MediaServer) emit(ev Event) {
	if m.onEvent != nil {
		m.onEvent(ev)
	}
}

func (m *MediaServer) handleAAC(w http.ResponseWriter, r *http.Request) {
	m.emit(Event{
		Kind:   "media-http-hit",
		Method: r.Method,
		Path:   r.URL.Path,
	})
	w.Header().Set("Content-Type", "audio/aac")
	w.Header().Set("Cache-Control", "no-store")
	w.WriteHeader(http.StatusOK)
	if r.Method == http.MethodHead {
		return
	}
	flusher, _ := w.(http.Flusher)
	frame := silentAACADTSFrame()
	// Send an immediate burst so audio probes detect ADTS frames without waiting.
	for i := 0; i < 8; i++ {
		if _, err := w.Write(frame); err != nil {
			return
		}
	}
	if flusher != nil {
		flusher.Flush()
	}
	ticker := time.NewTicker(23 * time.Millisecond)
	defer ticker.Stop()
	for {
		select {
		case <-r.Context().Done():
			return
		case <-ticker.C:
			if _, err := w.Write(frame); err != nil {
				return
			}
			if flusher != nil {
				flusher.Flush()
			}
		}
	}
}

func (m *MediaServer) handleTrap(w http.ResponseWriter, r *http.Request) {
	m.emit(Event{
		Kind:   "media-trap-hit",
		Method: r.Method,
		Path:   r.URL.Path,
	})
	http.Error(w, "trap endpoint", http.StatusGone)
}

func (m *MediaServer) serveRTSP() {
	for {
		conn, err := m.rtspLn.Accept()
		if err != nil {
			m.mu.Lock()
			closed := m.closed
			m.mu.Unlock()
			if closed || errors.Is(err, net.ErrClosed) {
				return
			}
			continue
		}
		go m.handleRTSPConn(conn)
	}
}

func (m *MediaServer) handleRTSPConn(conn net.Conn) {
	defer func() { _ = conn.Close() }()
	_ = conn.SetDeadline(time.Now().Add(3 * time.Second))
	rd := bufio.NewReader(conn)
	reqLine, _ := rd.ReadString('\n')
	reqLine = strings.TrimSpace(reqLine)
	method := "RTSP"
	path := "/"
	if parts := strings.Fields(reqLine); len(parts) >= 2 {
		method = parts[0]
		path = parts[1]
	}
	cseq := "1"
	for {
		line, err := rd.ReadString('\n')
		line = strings.TrimSpace(line)
		if err != nil || line == "" {
			break
		}
		if k, v, ok := strings.Cut(line, ":"); ok && strings.EqualFold(strings.TrimSpace(k), "CSeq") {
			cseq = strings.TrimSpace(v)
		}
	}
	m.emit(Event{
		Kind:   "media-rtsp-hit",
		Method: method,
		Path:   path,
	})
	resp := fmt.Sprintf("RTSP/1.0 503 Service Unavailable\r\nCSeq: %s\r\nConnection: close\r\n\r\n", cseq)
	_, _ = conn.Write([]byte(resp))
}

// Close shuts down the HTTP and RTSP listeners.
func (m *MediaServer) Close() {
	m.mu.Lock()
	m.closed = true
	m.mu.Unlock()
	ctx, cancel := context.WithTimeout(context.Background(), 2*time.Second)
	defer cancel()
	if m.httpSrv != nil {
		_ = m.httpSrv.Shutdown(ctx)
	}
	if m.rtspLn != nil {
		_ = m.rtspLn.Close()
	}
}
